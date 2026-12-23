using HarmonyLib;
using UnityEngine;
using AiAccuracyMode=SoldierAI.AiAccuracyMode;

namespace ERRFO;

// A per-vehicle cache also records non-roof guns. No name normalization or
// component enumeration is repeated by the per-shot/per-AI-call hooks.
internal static class RoofFireControl
{
    private sealed class Scope
    {
        internal readonly Dictionary<IntPtr,bool> Guns=new();
        internal readonly Dictionary<IntPtr,(IntPtr Class,TurretGun? Gun)> Typed=new();
        internal readonly string Name;
        internal readonly bool Plane;
        internal Scope(Vehicle vehicle){Plane=vehicle.TryCast<VehiclePlane>()!=null;Name=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id)?vehicle.gameObject.name:vehicle.name_id);}
    }
    private static readonly Dictionary<IntPtr,Scope> scopes=new();
    private static bool failed,enabled;
    internal static void Initialize()
    {
        foreach(string hook in new[]{nameof(RoofFirePilot),nameof(RoofFireWindow),nameof(RoofFireCleanup),nameof(GroundCombatShotPatch),nameof(GroundCombatAccuracyPatch)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("Roof fire dependency unavailable: "+hook);
        failed=false;enabled=true;
        Compatibility.Report("RoofFireControl","startup","APPLIED","day fire1.2-1.8/pause0.4-1.2;night fire1.4-2/pause0.6-1.4;AI base x(0.6/1.35) for roof HMGs and Stuart roof M1919;movement/suppression retained");
    }
    internal static void Shutdown(){enabled=false;scopes.Clear();}
    internal static void Forget(Vehicle vehicle){if(vehicle!=null)scopes.Remove(vehicle.Pointer);}
    internal static bool Owns(Turret? turret)
    {
        if(!enabled||failed||turret==null)return false;
        // These are registered only after each custom mount was installed.
        if(RoofGunnerAI.For(turret) is { NativeSeat:null })return true;
        var vehicle=turret.rootVehicle;if(vehicle==null)return false;
        if(!scopes.TryGetValue(vehicle.Pointer,out var scope))
            scopes[vehicle.Pointer]=scope=new(vehicle);
        if(scope.Plane)return false;
        if(scope.Guns.TryGetValue(turret.Pointer,out bool value))return value;
        value=GroundRoofGunnerPose.IsOpenMount(scope.Name,GroundWeaponPolicy.Normalize(turret.name));
        scope.Guns[turret.Pointer]=value;return value;
    }
    // Use the actual round in combined mounts, not their selected UI weapon.
    // The Stuart's roof M1919 explicitly uses the same firing profile as roof HMGs.
    internal static bool UsesModifiedAccuracy(TurretGun? gun,TurretWeapon? weapon)
    {
        if(gun==null)return false;
        if(RearDeckGun.For(gun)?.Stuart==true)return true;
        var round=(weapon??gun.selectedWeapon)?.BulletData;
        return round!=null&&round.caliber>=10&&round.caliber<20&&Owns(gun);
    }
    internal readonly record struct WindowState(bool Scoped,float Deadline);
    internal static WindowState Before(TurretAI ai)
    {
        try
        {
            var turret=ai.turret;
            if(!Owns(turret)||turret==null)return default;
            var vehicle=turret.rootVehicle;if(vehicle==null)return default;
            if(!scopes.TryGetValue(vehicle.Pointer,out var scope))scopes[vehicle.Pointer]=scope=new(vehicle);
            var nativeClass=Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(turret.Pointer);
            if(!scope.Typed.TryGetValue(turret.Pointer,out var typed)||typed.Class!=nativeClass)
            {if(scope.Typed.Count>=128)scope.Typed.Clear();typed=(nativeClass,turret.TryCast<TurretGun>());scope.Typed[turret.Pointer]=typed;}
            var gun=typed.Gun;if(gun==null)return default;
            bool scoped=RearDeckGun.For(gun)?.Stuart==true||gun.selectedWeapon?.BulletData?.caliber>=10;
            return scoped?new(true,ai.nextFireCheckTime):default;
        }
        catch(Exception e){Fail(e);return default;}
    }
    internal static void After(TurretAI ai,WindowState previous)
    {
        if(!enabled||failed||!previous.Scoped||!float.IsFinite(previous.Deadline))return;
        try
        {
            // AutoPilot inlines IsFireTime. Observe a newly created native
            // window instead of hooking only IsFireTime or forcing the trigger.
            // Both native paths start the next window on an aligned target.
            float now=Time.time;
            if(ai.nextFireCheckTime==previous.Deadline||ai.nextFireCheckTime<=now||ai.nextFireStopTime<=now)return;
            var period=RoofFirePolicy.Sample(ai.turret.GetNightVision(),UnityEngine.Random.value,UnityEngine.Random.value);
            ai.nextFireStopTime=now+period.Fire;
            ai.nextFireCheckTime=ai.nextFireStopTime+period.Pause;
        }
        catch(Exception e){Fail(e);}
    }
    internal static void Accuracy(Soldier user,AiAccuracyMode mode,ref float result)
    {
        if(!enabled||failed||mode!=AiAccuracyMode.mg||user==null||user.IsPlayer()||!float.IsFinite(result))return;
        try
        {
            if(!UsesModifiedAccuracy(GroundCombatAccuracy.Current.Gun,GroundCombatAccuracy.Current.Weapon))return;
            var difficulty=MatchData.Difficulty;if(difficulty==null)return;
            float setting=difficulty.aiAccuracyMultiplierStatic;
            if(float.IsFinite(setting))result=RoofFirePolicy.Accuracy(result,setting);
        }
        catch(Exception e){Fail(e);}
    }
    private static void Fail(Exception e){if(failed)return;failed=true;scopes.Clear();Compatibility.Error("RoofFireControl","native fire timing/accuracy retained",e);}
}

[HarmonyPatch(typeof(TurretAI),nameof(TurretAI.AutoPilot))]
internal static class RoofFirePilot
{
    private static void Prefix(TurretAI __instance,out RoofFireControl.WindowState __state)=>__state=RoofFireControl.Before(__instance);
    private static void Postfix(TurretAI __instance,RoofFireControl.WindowState __state)=>RoofFireControl.After(__instance,__state);
}
[HarmonyPatch(typeof(TurretAI),nameof(TurretAI.IsFireTime))]
internal static class RoofFireWindow
{
    private static void Prefix(TurretAI __instance,out RoofFireControl.WindowState __state)=>__state=RoofFireControl.Before(__instance);
    private static void Postfix(TurretAI __instance,RoofFireControl.WindowState __state)=>RoofFireControl.After(__instance,__state);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class RoofFireCleanup
{private static void Prefix(Vehicle __instance)=>RoofFireControl.Forget(__instance);}
