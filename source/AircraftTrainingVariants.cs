using HarmonyLib;

namespace ERRFO;

// Only selector metadata is added. Native prefab IDs, assets, category/DLC
// filtering remain the donor's. AircraftTrainingOrder inserts variants beside
// their original model before the menu opens. Selection is frozen per actor.
internal static class AircraftTrainingVariants
{
    private static readonly Dictionary<string,PropData> entries=new();
    internal static void Initialize()
    {
        foreach(string profile in AircraftVariantNames.Training)
        {
            string key=Key(profile),donor=AircraftVariantNames.Donor(profile);
            if(entries.ContainsKey(key)||MappedResources.prefs.ContainsKey(key)||!MappedResources.prefs.TryGetValue(donor,out var source))continue;
            var prop=new PropData(source.prefab_name,source.name,source.propType,source.dlc,source.settedAssetBundleName,source.settedAssetBundleFolder,source.mod_id);
            prop.translation_id=source.translation_id;prop.category=source.category;prop.spawn_distance=source.spawn_distance;
            prop.shiftAdjust=source.shiftAdjust;prop.deprecated=source.deprecated;
            entries.Add(key,prop);MappedResources.prefs[key]=prop;
        }
    }
    internal static string Key(string profile)=>"ERRFO_AIR_"+profile;
    internal static string? Profile(PropData prop)
    {
        foreach(var entry in entries)if(entry.Value.Pointer==prop.Pointer)return entry.Key.Substring("ERRFO_AIR_".Length);
        return null;
    }
    internal static string? Profile(string key)=>entries.ContainsKey(key)?key.Substring("ERRFO_AIR_".Length):null;
    internal static bool HasAllI16=>new[]{"I16 1937","I16 1939","I16 1942"}.All(p=>entries.ContainsKey(Key(p)));
    internal static void Clear()
    {
        foreach(var entry in entries)if(MappedResources.prefs.TryGetValue(entry.Key,out var current)&&current.Pointer==entry.Value.Pointer)MappedResources.prefs.Remove(entry.Key);
        entries.Clear();
    }
}

[HarmonyPatch]
internal static class AircraftVariantPropName
{
    // The beta exposes the selector's localized name as GetName. Stable uses A.
    internal static System.Reflection.MethodInfo ResolveName()
    {
        foreach(var name in new[]{"GetName","A"})
            if(AccessTools.DeclaredMethod(typeof(PropData),name,Type.EmptyTypes) is {IsStatic:false} m &&
               m.ReturnType==typeof(string))return m;
        throw new MissingMethodException(nameof(PropData),"GetName / A");
    }

    private static System.Reflection.MethodBase TargetMethod()=>AircraftVariantPropName.ResolveName();
    private static void Postfix(PropData __instance,ref string __result)
    {if(GermanRoofVariants.Entry(__instance) is {} german){__result=GermanRoofVariants.Display(german,__result);return;}
     if(Isu122Dshk.IsEntry(__instance)){__result=Isu122Dshk.Display;return;}
     if((DshkVehicleNames.ForId(__instance.prefab_name)??DshkVehicleNames.ForId(__instance.name)??DshkVehicleNames.ForId(__result)) is string soviet)
     {__result=soviet;return;}
     if(__result!=null&&CampaignAircraft.DisplayProp(__instance,__result) is string name)__result=name;}
}

[HarmonyPatch(typeof(InGameVehicleSelector),nameof(InGameVehicleSelector.AcquireVehicle))]
internal static class AircraftVariantTrainingList
{
    private static void Prefix(){GermanRoofVariants.Register();Isu122Dshk.Register();AircraftTrainingVariants.Initialize();CampaignAircraft.TrainingListDepth++;}
    private static void Finalizer(){CampaignAircraft.TrainingListDepth=Math.Max(0,CampaignAircraft.TrainingListDepth-1);}
}

[HarmonyPatch(typeof(InGameVehicleSelector),nameof(InGameVehicleSelector.IsExcluded))]
internal static class AircraftVariantTrainingHide
{
    private static void Postfix(string __0,ref bool __result)
    {if(CampaignAircraft.TrainingListDepth>0&&__0=="I16"&&AircraftTrainingVariants.HasAllI16)__result=true;}
}

[HarmonyPatch(typeof(InGameVehicleSelector),nameof(InGameVehicleSelector.RequestVehicleSpawn))]
internal static class AircraftVariantTrainingSpawn
{
    private static void Prefix(ref string __0,out string? __state)
    {
        __state=CampaignAircraft.SpawnProfile;
        string? profile=AircraftTrainingVariants.Profile(__0);
        CampaignAircraft.SpawnProfile=profile??(__0 switch {
            "ZeroDrivable"=>AircraftVariantNames.OriginalZero,
            AircraftVariantNames.MustangHvar=>AircraftVariantNames.MustangHvar,
            _=>null
        });
        if(profile!=null)__0=AircraftVariantNames.Donor(profile);
    }
    private static void Postfix(InGameVehicleSelector __instance)
    {
        var vehicle=__instance.spawnedVehicle?.GetComponent<Vehicle>();
        if(vehicle!=null)CampaignAircraft.Capture(vehicle);
    }
    private static void Finalizer(string? __state)=>CampaignAircraft.SpawnProfile=__state;
}

[HarmonyPatch(typeof(ItemsDatabase),nameof(ItemsDatabase.GetPropPrefabCached))]
internal static class AircraftVariantPreviewPrefab
{
    private static void Prefix(ref string __0,out bool __state)
    {__state=Isu122Dshk.IsKey(__0);
     if(__state)__0=Isu122Dshk.Donor;
     else if(GermanRoofVariants.Key(__0) is {} german)__0=german.root;
     else if(AircraftTrainingVariants.Profile(__0) is string profile)__0=AircraftVariantNames.Donor(profile);}
    private static void Postfix(bool __state,ref UnityEngine.GameObject __result)
    {if(__state && __result!=null)__result=LateSovietMounts.MarkedPrefab(__result);}
}
