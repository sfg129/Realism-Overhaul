using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class GroundCombinedPolicy
{
    internal const string RawSound = "GroundCombinedNative";
    internal static bool Scout(string vehicle) => GroundWeaponPolicy.Normalize(vehicle) is "SDKFZ222" or "SDKFZ222CHN" or "SDKFZ250";
    internal static bool Matches(string vehicle, IReadOnlyList<string> weapons)
        => weapons.Count == 2 && GroundWeaponPolicy.Normalize(vehicle) == "CRUSADERMK2AA"
            && weapons[0] == "TWD_Hispano20mm" && weapons[1] == "TWD_cal303_belt";
    internal static bool SeparateOnly(string vehicle, IReadOnlyList<string> weapons)
        => weapons.Count == 2 && Scout(vehicle)
            && weapons[0] == "TWD_Flak38AA_mag20" && weapons[1] is "TWD_mg34_mag" or "TWD_mg34_belt";
    internal static bool NativeSound(string vehicle,string weapon) => GroundWeaponPolicy.Normalize(vehicle) == "SDKFZ250"
        && weapon is "TWD_Flak38AA_mag20" or "TWD_mg34_mag" or "TWD_mg34_belt";
    internal static AircraftAudioSpec Sound(string weapon,int rpm) => new(weapon,1,1,1,Math.Max(1,rpm),true,RawSound);
}

// Use the game's selector, firing, reload and ammunition accounting. No extra
// shot dispatcher or frame polling is needed to enable the native All Weapons row.
internal static class GroundCombinedFire
{
    private static bool aiFailed;
    internal static bool AiControls(TurretGun gun,Soldier? firingUser=null)
    {
        if(gun==null||!gun.HasCombinedFireSlot())return false;
        var user=firingUser??gun.GetSittedUnit();
        if(user==null||user.IsPlayer())return false;
        var v=gun.rootVehicle??gun.GetRootVehicle();
        if(v==null||v.IsAirVehicle())return false;
        if(GroundMotion.FindVehicle(v)==null&&v.TryCast<VehicleWithWheels>()==null&&v.TryCast<MovableVehicle>()!=null
            && GroundWeaponPolicy.Normalize(v.name_id??"") is not ("LVT2" or "LVT4"))return false;
        var pc=PlayerController.currentController;
        if(pc?.ControlledVehicle?.Pointer==v.Pointer)
        {
            int selected=pc.selectedVehicleTurret;
            if(pc.ControlledCharacter?.GetCurrentVehicleSeat()?.connectedTurret?.Pointer==gun.Pointer
                ||selected>=0&&selected<v.seats.Length&&v.seats[selected]?.connectedTurret?.Pointer==gun.Pointer)return false;
        }
        return true;
    }
    internal static void AiFire(TurretGun gun, Soldier? firingUser = null)
    {
        if(aiFailed||gun==null)return;
        try
        {
            if(gun.combinedFireActive||!gun.HasCombinedFireSlot())return;
            if(!AiControls(gun,firingUser))return;
            var weapons=gun.weapons;var combined=gun.combinedFireWeapons;
            if(weapons==null||combined==null||combined.Length<2)return;
            int first=-1;bool distinct=false;
            for(int i=0;i<combined.Length;i++)
            {
                int index=combined[i];
                if(index>=weapons.Length||weapons[index]==null)return;
                if(first<0)first=index;else distinct|=index!=first;
            }
            if(distinct)gun.combinedFireActive=true;
        }
        catch(Exception e){aiFailed=true;Compatibility.Error("GroundCombinedFire","AI combined fire;native retained",e);}
    }
    internal static bool GroupCanContinue(TurretGun gun)
    {
        if(!AiControls(gun))return false;
        var v=gun.rootVehicle??gun.GetRootVehicle();
        if(v==null||!v.OwnDriverOrVehicle()&&v.GetSyncher()?.OwnSyncher!=true)return false;
        var slots=gun.combinedFireWeapons;var weapons=gun.weapons;
        if(slots==null||weapons==null||slots.Length<2)return false;
        // Validate every slot before changing readiness. Cadence is deliberately
        // absent: a loaded gun between shots still keeps the group trigger alive.
        int first=-1;bool distinct=false,ready=false;
        for(int i=0;i<slots.Length;i++)
        {
            int index=slots[i];
            if(index>=weapons.Length)return false;
            var weapon=weapons[index];if(weapon==null)return false;
            if(first<0)first=index;else distinct|=first!=index;
            ready|=weapon.loadedAmmoCount>0&&!weapon.IsReloading();
        }
        if(!distinct||!ready)return false;
        gun.combinedFireActive=true;
        return true;
    }
    internal static void Prepare(TurretGun gun)
    {
        var v=gun.rootVehicle??gun.GetRootVehicle();
        if(v==null||gun.weapons?.Length!=2)return;
        string name=string.IsNullOrEmpty(v.name_id)?v.gameObject.name:v.name_id;
        var names=gun.weapons.Select(w=>w?.data?.name??"").ToArray();
        if(GroundCombinedPolicy.SeparateOnly(name,names))
        {
            // The combined row is outside wpCount. Leave both individual selections intact.
            if(gun.combinedFireActive)gun.combinedFireActive=false;
            if(gun.combinedFireWeapons is { Length: > 0 })
                gun.combinedFireWeapons=new Il2CppStructArray<byte>(0);
            return;
        }
        if(!GroundCombinedPolicy.Matches(name,names))return;
        if(gun.combinedFireWeapons?.Length==2 && gun.combinedFireWeapons[0]==0 && gun.combinedFireWeapons[1]==1)return;
        gun.combinedFireWeapons=new Il2CppStructArray<byte>(new byte[]{0,1});
        GroundWeaponData.RefreshAmmoSlots(gun);
        Compatibility.Report("GroundCombinedFire",name,"APPLIED","native All Weapons selector; cannon and coaxial MG; independent sound groups");
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.IsReloading))]
internal static class GroundCombinedAiReloading
{
    private static bool failed;
    private static void Postfix(TurretGun __instance,ref bool __result)
    {
        if(!__result||failed)return;
        try{if(GroundCombinedFire.GroupCanContinue(__instance))__result=false;}
        catch(Exception e){failed=true;Compatibility.Error("GroundCombinedFire","AI group reload readiness; native retained",e);}
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.SetGunTriggerPressed))]
internal static class GroundCombinedAiTrigger
{
    // SelectBestAmmo clears combinedFireActive. Restore it before native trigger
    // readiness/reload checks, which otherwise inspect only the selected weapon
    // and may never reach HoldFire. Native firing still owns cadence and ammo.
    internal static void Prefix(TurretGun __instance,bool __0,Soldier __1)
    {
        if(__0&&__1!=null)GroundCombinedFire.AiFire(__instance,__1);
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.HoldFire))]
internal static class GroundCombinedAiFire
{
    // Native StartFire calls HoldFire, including autonomous and held bursts.
    // Let native combined firing account for each weapon's ammo/cadence/reload.
    private static void Prefix(TurretGun __instance)=>GroundCombinedFire.AiFire(__instance);
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class GroundCombinedStart
{
    private static void Postfix(TurretGun __instance)
    {try{GroundCombinedFire.Prepare(__instance);}catch(Exception e){Compatibility.Error("GroundCombinedFire","Start",e);}}
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.AcquireAmmo))]
internal static class GroundCombinedAcquire
{
    private static void Postfix(TurretGun __instance)
    {try{GroundCombinedFire.Prepare(__instance);}catch(Exception e){Compatibility.Error("GroundCombinedFire","AcquireAmmo",e);}}
}
