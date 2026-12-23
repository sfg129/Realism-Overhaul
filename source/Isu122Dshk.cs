using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class Isu122Dshk
{
    internal const string Key = "ERRFO_ISU122_DSHK",Base = "ISU-122";
    internal const string Donor = "ISU-122S DSHK",Display = "ISU-122 DShK";
    internal static bool Requested;
    private static PropData? entry;
    private static readonly HashSet<IntPtr> converted = new();
    private static readonly HashSet<IntPtr> rejected = new();
    private const string Axis = "MainTurret/AxisY";
    private const string Mantlet = "ER2_ISU_152+122_Mantlet";
    private static readonly string[] MeshPaths = {
        Axis+"/AxisX/Barrell", Axis+"/AxisX/Gun", Axis+"/AxisX/Barrell/ER2_ISU_122_Barrel_LOD",
        Mantlet, Mantlet+"/ER2_ISU_152+122_Mantlet_LOD", Mantlet+"_cover"
    };

    internal static void Register()
    {
        if (MappedResources.prefs.ContainsKey(Key) || !MappedResources.prefs.ContainsKey(Base)
            || !MappedResources.prefs.TryGetValue(Donor, out var p)) return;
        entry = new PropData(p.prefab_name,p.name,p.propType,p.dlc,p.settedAssetBundleName,p.settedAssetBundleFolder,p.mod_id);
        entry.translation_id=p.translation_id; entry.category=p.category; entry.spawn_distance=p.spawn_distance;
        entry.shiftAdjust=p.shiftAdjust; entry.deprecated=p.deprecated;
        MappedResources.prefs[Key]=entry;
    }
    internal static bool IsEntry(PropData prop) => entry?.Pointer == prop.Pointer;
    internal static bool IsKey(string key) => entry!=null && key==Key;
    internal static bool IsConverted(Vehicle vehicle) => converted.Contains(vehicle.Pointer);
    internal static void Forget(IntPtr id) { converted.Remove(id); rejected.Remove(id); }
    internal static void Clear()
    {
        if(entry!=null && MappedResources.prefs.TryGetValue(Key,out var p) && p.Pointer==entry.Pointer) MappedResources.prefs.Remove(Key);
        LateSovietMounts.Clear();
        entry=null; converted.Clear(); rejected.Clear(); Requested=false;
    }

    // Change the scene instance only. Keep the native DShK hull with its open hatch,
    // rig, seat and paint. The two stock main guns use the same serialized weapon;
    // the A-19S projectile and supply rules are selected separately in GroundWeaponData.
    internal static void Capture(Vehicle vehicle)
    {
        if (converted.Contains(vehicle.Pointer) || rejected.Contains(vehicle.Pointer)) return;
        try
        {
            if (!vehicle.gameObject.scene.IsValid() || GroundWeaponPolicy.Normalize(vehicle.gameObject.name)!="ISU122SDSHK") return;
            var prefab=ItemsDatabase.GetPropPrefabCached(Base);
            if(prefab==null) prefab=ItemsDatabase.GetAssetBundle("er2vehicles",null!)?.LoadAsset("assets/er2 assets/prefabs/vehicles/tanks/isu-122.prefab")?.TryCast<GameObject>();
            if(prefab==null) throw new InvalidDataException("ISU-122 gun donor missing");
            var src=prefab.transform; var dst=vehicle.transform;
            T Part<T>(Transform root,string path) where T:Component
            {
                var node=root.Find(path);
                var part=node==null?null:node.GetComponent<T>();
                if(part==null)throw new InvalidDataException(path+" lacks "+typeof(T).Name);
                return part;
            }
            var replacements=MeshPaths.Select(path=>(Filter:Part<MeshFilter>(dst,path),Mesh:Part<MeshFilter>(src,path).sharedMesh)).ToArray();
            var collider=Part<MeshCollider>(dst,Mantlet);
            var collisionMesh=Part<MeshCollider>(src,Mantlet).sharedMesh;
            var from=Part<TurretLinkedComponent>(src,Mantlet+"_cover");
            var to=Part<TurretLinkedComponent>(dst,Mantlet+"_cover");
            var pivot=dst.Find(Axis); var sourcePivot=src.Find(Axis);
            if(replacements.Any(pair=>pair.Mesh==null) || collisionMesh==null || pivot==null || sourcePivot==null)
                throw new InvalidDataException("ISU-122 cannon layout changed");
            foreach(var pair in replacements)pair.Filter.sharedMesh=pair.Mesh;
            collider.sharedMesh=collisionMesh;
            pivot.localPosition=sourcePivot.localPosition;
            to.transform.localPosition=from.transform.localPosition;
            to.localPositionA=from.localPositionA; to.localPositionB=from.localPositionB;
            converted.Add(vehicle.Pointer);
            Compatibility.Report("ISU122DShK",Display,"APPLIED","A-19S gun, mantlet and collision; native DShK mount");
        }
        catch(Exception e) { rejected.Add(vehicle.Pointer); Compatibility.Error("ISU122DShK","spawn",e); }
    }
    internal static void Complete(Vehicle v)
    {
        Capture(v);
        if(IsConverted(v) && v.transform.Find("MainTurret")?.GetComponent<TurretGun>() is TurretGun gun)
        {
            try{GroundWeaponData.PrepareGun(gun);}
            catch(Exception error){Compatibility.Error("ISU122DShK","A-19S supply",error);}
        }
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class Isu122CampaignReady
{
    private static void Postfix(Vehicle __instance)
    {if(Isu122Dshk.IsConverted(__instance))Isu122Dshk.Complete(__instance);}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class Isu122TrainingAwake
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(Vehicle __instance) { if(Isu122Dshk.Requested || LateSovietMounts.Marked(__instance))Isu122Dshk.Capture(__instance); }
}

[HarmonyPatch(typeof(InGameVehicleSelector),nameof(InGameVehicleSelector.RequestVehicleSpawn))]
internal static class Isu122TrainingSpawn
{
    private static void Prefix(ref string __0,out bool __state)
    {
        __state=Isu122Dshk.Requested;
        Isu122Dshk.Requested=Isu122Dshk.IsKey(__0);
        if(Isu122Dshk.Requested)__0=Isu122Dshk.Donor;
    }
    private static void Postfix(InGameVehicleSelector __instance)
    {
        if(!Isu122Dshk.Requested || __instance.spawnedVehicle?.GetComponent<Vehicle>() is not Vehicle v) return;
        Isu122Dshk.Complete(v);
    }
    private static void Finalizer(bool __state)=>Isu122Dshk.Requested=__state;
}
