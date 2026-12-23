using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// Battle selection is cached once; shared spawn/save IDs and prefabs stay intact.
internal static class CampaignAircraft
{
    private static IntPtr battlePointer;
    private static int year;
    private static bool bastogne;
    // Keep the existing D-5 mix and native D-20 prefab. A training choice takes
    // precedence over the mission default and never changes the shared aircraft.
    internal static string MustangLoadout(Vehicle vehicle)
    {
        Capture(vehicle);
        if(selected.TryGetValue(vehicle.Pointer,out var chosen)
            && chosen is AircraftVariantNames.MustangM8 or AircraftVariantNames.MustangHvar)return chosen;
        EnsureBattle();
        return bastogne?AircraftVariantNames.MustangM8:AircraftVariantNames.MustangHvar;
    }
    internal static string? SpawnProfile;
    internal static int TrainingListDepth;
    private static readonly Dictionary<IntPtr,string> selected = new();
    internal static void Capture(Vehicle vehicle)
    {
        if(SpawnProfile is not string profile || selected.ContainsKey(vehicle.Pointer))return;
        if(!vehicle.gameObject.scene.IsValid())return; // Never attach a selection to the shared donor prefab.
        string id=AircraftVolleyPolicy.CanonicalPlane(NativeNameReads.VehicleId(vehicle)??"");
        if(id.Length==0)id=AircraftVolleyPolicy.CanonicalPlane(NativeNameReads.Name(vehicle.gameObject));
        if(AircraftVariantNames.Donor(profile)==id)selected.Add(vehicle.Pointer,profile);
    }
    internal static string ProfileName(Vehicle vehicle)
    {
        Capture(vehicle);
        if(selected.TryGetValue(vehicle.Pointer,out var profile))return profile;
        if(states.TryGetValue(vehicle.Pointer,out var state))return state.Variant;
        var id=NativeNameReads.VehicleId(vehicle);return string.IsNullOrEmpty(id)?NativeNameReads.Name(vehicle.gameObject):id;
    }
    private sealed record State(VehiclePlane Plane, Il2CppReferenceArray<BombBay> Bombs, string Variant);
    private static readonly Dictionary<IntPtr,State> states=new();
    internal static void Initialize()
    {
        AircraftVolleyPolicy.ResolvePlane=Resolve;
        AircraftTrainingVariants.Initialize();
    }
    internal static string Resolve(string plane) => plane==AircraftVariantNames.OriginalZero?"ZeroDrivable":AircraftVariantPolicy.Select(plane,year);

    internal static void SetBattle(IBattle? battle)
    {
        var pointer=battle?.Pointer??IntPtr.Zero;
        if(pointer==battlePointer)return;
        year=0;bastogne=false;battlePointer=IntPtr.Zero;
        try
        {
            var data=battle?.GetBattleData();
            year=data?.year??0;
            bastogne=data?.battle_id?.StartsWith("bulge_",StringComparison.OrdinalIgnoreCase)==true;
            if(data!=null)battlePointer=pointer;
        }
        catch(Exception e){Compatibility.Error("CampaignAircraft","battle date",e);}
    }
    internal static void EnsureBattle()=>SetBattle(MatchData.data?.loadedBattle);
    internal static TurretWeapon CannonTemplate()
    {
        var prefab=ItemsDatabase.GetPropPrefabCached("ZeroDrivableCannons");
        return prefab?.GetComponentsInChildren<TurretGun>(true).Where(g=>g.weapons!=null)
            .SelectMany(g=>g.weapons).FirstOrDefault(w=>w?.data?.name=="TWD_type97_at_mag7")
            ?? throw new CompatibilityMismatchException("A6M2 Type99 donor unavailable");
    }
    internal static void Commit(Vehicle vehicle,string variant)
    {
        var plane=vehicle.TryCast<VehiclePlane>();if(plane==null||states.ContainsKey(vehicle.Pointer))return;
        states.Add(vehicle.Pointer,new(plane,plane.bombBay,variant));
        if(variant is "I16 1937" or "I16 1939")
        {
            plane.EmptyBombBay();
            plane.bombBay=new Il2CppReferenceArray<BombBay>(0);
        }
        Compatibility.Report("CampaignAircraft",NativeNameReads.VehicleId(vehicle),"APPLIED",$"year={year}; profile={variant}; independent spawned weapon layout");
    }
    internal static bool RemovedRocket(Vehicle vehicle)=>states.TryGetValue(vehicle.Pointer,out var s)&&s.Variant=="I16 1937";
    internal static string? Display(Vehicle vehicle,string original)
    {
        string profile=ProfileName(vehicle);
        string canonical=AircraftVolleyPolicy.CanonicalPlane(profile);
        if(canonical.Length==0 && SpawnMenuVariants.Menu!=null && vehicle.TryCast<VehiclePlane>()!=null)
            canonical=AircraftVolleyPolicy.CanonicalPlane(NativeNameReads.Name(vehicle.gameObject));
        if(!AircraftVariantNames.Relevant(canonical))return null;
        if(canonical==AircraftVariantNames.MustangHvar)return AircraftVariantNames.Display(MustangLoadout(vehicle),original);
        EnsureBattle();
        return AircraftVariantNames.Display(profile==AircraftVariantNames.OriginalZero?profile:Resolve(canonical),original);
    }
    internal static string? DisplayProp(PropData prop,string original)
    {
        if(AircraftTrainingVariants.Profile(prop) is string profile)return AircraftVariantNames.Display(profile,original);
        string id=AircraftVolleyPolicy.CanonicalPlane(prop.prefab_name??"");
        if(!AircraftVariantNames.Relevant(id))return null;
        EnsureBattle();
        if(id==AircraftVariantNames.MustangHvar)
            return AircraftVariantNames.Display(TrainingListDepth==0&&bastogne?AircraftVariantNames.MustangM8:id,original);
        return AircraftVariantNames.Display(TrainingListDepth>0&&id=="ZeroDrivable"?AircraftVariantNames.OriginalZero:Resolve(id),original);
    }
    internal static void Restore(Vehicle vehicle)
    {selected.Remove(vehicle.Pointer);if(states.Remove(vehicle.Pointer,out var s)&&s.Plane!=null)s.Plane.bombBay=s.Bombs;}
    internal static void Clear()
    {
        P51CampaignMix.Clear();
        foreach(var s in states.Values.ToArray())if(s.Plane!=null)s.Plane.bombBay=s.Bombs;
        GermanRoofVariants.Clear();Isu122Dshk.Clear();AircraftTrainingVariants.Clear();selected.Clear();SpawnProfile=null;TrainingListDepth=0;states.Clear();battlePointer=IntPtr.Zero;year=0;bastogne=false;AircraftVolleyPolicy.ResolvePlane=p=>p;
    }
}

[HarmonyPatch(typeof(Vehicle),"get_name")]
internal static class CampaignAircraftDisplay
{
    private static void Postfix(Vehicle __instance,ref string __result)
    {if(DshkVehicleNames.For(__instance) is string soviet)__result=soviet;
     else if(__result!=null&&CampaignAircraft.Display(__instance,__result) is string name)__result=name;}
}
