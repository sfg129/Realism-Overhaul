using BepInEx;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object=UnityEngine.Object;
namespace ERRFO;

// AI-only resource provenance. Does not clone bullets, gun data or rebalance
// a prefab. A private alias copy is only needed when a workshop ID reuses the
// exact same native GameObject; never mark that shared native prefab itself.
internal static class WorkshopAiIsolation
{
    internal const string Marker="__ERRFO_WORKSHOP_AI_SOURCE_72C81A";
    private const string NativeMarker="__ERRFO_NATIVE_AI_SOURCE_72C81A";
    internal static bool Enabled {get;private set;}
    [ThreadStatic] private static bool active;
    internal static bool Active=>Enabled&&active;
    internal static bool Current=>active;
    private static string nativeFolder="";
    private static readonly HashSet<string> bundles=new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string,(IntPtr Record,bool External,bool Physical)> sources=new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,byte> entities=new();
    private static readonly Dictionary<IntPtr,bool> owners=new();
    private static readonly Dictionary<IntPtr,(int Frame,bool External)> soldiers=new();
    private static readonly HashSet<IntPtr> externalData=new();
    private static readonly Dictionary<(IntPtr,string),GameObject> aliases=new();
    private static GameObject? aliasRoot;
    internal static void Configure(bool enabled)
    {
        Enabled=enabled;
        if(!Enabled)return;
        nativeFolder=Path.GetFullPath(Path.Combine(Paths.GameRootPath,"Easy Red 2_Data","StreamingAssets","CorvoBundles"));
        foreach(var file in Directory.EnumerateFiles(nativeFolder))if(!file.EndsWith(".manifest",StringComparison.OrdinalIgnoreCase))bundles.Add(Path.GetFileName(file));
    }
    internal static bool External(uint modId,string? bundle,string? folder,string vanilla,ISet<string> known)
    {
        if(modId!=0)return true;
        if(string.IsNullOrEmpty(folder))return false;
        string path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.IsPathRooted(folder)?folder:Path.Combine(vanilla,folder)));
        if(string.Equals(path,Path.TrimEndingDirectorySeparator(Path.GetFullPath(vanilla)),StringComparison.OrdinalIgnoreCase))return false;
        // An unfamiliar bundle/plugin asset alone is not workshop provenance.
        // Resource metadata handles workshop aliases outside the Steam folder.
        string normalized=path.Replace('\\','/');
        return normalized.Contains("/steamapps/workshop/content/",StringComparison.OrdinalIgnoreCase);
    }
    private static (bool External,bool Physical) Source(string id)
    {
        if(!MappedResources.prefs.TryGetValue(id,out var data)||data==null)return default;
        if(sources.TryGetValue(id,out var prior)&&prior.Record==data.Pointer)return (prior.External,prior.Physical);
        bool physical=External(0,data.assetBundleName,data.settedAssetBundleFolder,nativeFolder,bundles);
        bool result=physical||data.mod_id!=0;sources[id]=(data.Pointer,result,physical);return(result,physical);
    }
    internal static bool Resource(string? id)=>Enabled&&!string.IsNullOrEmpty(id)&&Source(id).External;
    internal static void Loaded(string? bundle,string? folder,Object? asset)
    {
        if(!Enabled||asset==null)return;
        bool external=External(0,bundle,folder,nativeFolder,bundles);
        if(external){externalData.Add(asset.Pointer);owners.Clear();}
        if(asset.TryCast<GameObject>() is {} go)Mark(go,external?Marker:NativeMarker);
    }

    internal static GameObject Prefab(string id,GameObject prefab)
    {
        if(!Enabled)return prefab;
        var source=Source(id);if(!source.External){Mark(prefab,NativeMarker);return prefab;}
        if(source.Physical){Mark(prefab);return prefab;}
        var key=(prefab.Pointer,id);if(aliases.TryGetValue(key,out var copy)&&copy!=null)return copy;
        if(aliases.Count>=512)throw new InvalidDataException("Workshop AI provenance alias limit exceeded");
        if(aliasRoot==null){aliasRoot=new GameObject("ERRFO workshop AI provenance"){hideFlags=HideFlags.HideAndDontSave};aliasRoot.SetActive(false);Object.DontDestroyOnLoad(aliasRoot);}
        copy=Object.Instantiate(prefab,aliasRoot.transform,false);copy.name=prefab.name;Mark(copy);aliases[key]=copy;return copy;
    }
    private static void Mark(GameObject go,string marker=Marker)
    {
        if(go.transform.Find(marker)==null){var child=new GameObject(marker){hideFlags=HideFlags.HideInHierarchy};child.transform.SetParent(go.transform,false);}
    }
    private static byte Tagged(Component component)
    {
        byte native=0;
        for(var node=component.transform;node!=null;node=node.parent)
        {if(node.Find(Marker)!=null)return 2;if(node.Find(NativeMarker)!=null)native=1;}
        return native;
    }
    // A managed wrapper supplied by a detour can have the declared CLR
    // type even when its IL2CPP instance is unrelated. Verify the native
    // class before any Unity comparison, field accessor or transform read.
    private static bool Live<T>(T? value) where T:Object
    {
        if(value is null)return false;
        var ptr=value.Pointer;
        var expected=Il2CppClassPointerStore<T>.NativeClassPtr;
        if(ptr==IntPtr.Zero||expected==IntPtr.Zero)return false;
        var actual=IL2CPP.il2cpp_object_get_class(ptr);
        return actual!=IntPtr.Zero&&(actual==expected||IL2CPP.il2cpp_class_is_assignable_from(expected,actual))
            &&(Object)value!=null;
    }
    internal static bool Exempt(Il2CppObjectBase? value)
    {
        if(!Enabled||value==null)return false;
        // The native AI's owning source matters, never its current enemy target.
        // Unusable receivers bypass only our AI policies for this call.
        // Use the assigned turret (including its parents and gun data),
        // never the AI wrapper's transform or a previous assignment.
        if(value is TurretAI turret)
        {
            if(!Live(turret))return true;
            var mount=turret.turret;
            return !Live(mount)||Exempt(mount);
        }
        if(value is AIPlane plane)return !Live(plane)||SourceComponent(plane)==2||Exempt(plane.veh);
        if(value is AIVehicle driver)return !Live(driver)||SourceComponent(driver)==2||Exempt(driver.veh);
        if(value is SoldierAI infantry)return !Live(infantry)||SourceComponent(infantry)==2||Exempt(infantry.character);
        if(value is Creature actor&&!Live(actor))return true;
        if(value is Creature creature&&value is not Soldier)
        {
            if(soldiers.TryGetValue(creature.Pointer,out var prior)&&prior.Frame==Time.frameCount)return prior.External;
            if(creature.TryCast<Soldier>() is {} actual)return Exempt(actual);
        }
        if(value is Soldier soldier)
        {
            int frame=Time.frameCount;
            if(soldiers.TryGetValue(soldier.Pointer,out var cached)&&cached.Frame==frame)return cached.External;
            bool result=SoldierSource(soldier);soldiers[soldier.Pointer]=(frame,result);return result;
        }
        if(value is VehicleDamagablePart part)return !Live(part)||Exempt(part.rootVeh);
        // Keep the native class/lifetime guard even on a cache hit.
        // TryCast creates a fresh IL2CPP wrapper for an already typed Component.
        if(value is Vehicle vehicle ? !Live(vehicle) : value is Component typed && !Live(typed))return true;
        var key=value.Pointer;
        if(key==IntPtr.Zero)return true;
        if(owners.TryGetValue(key,out bool ownerResult))return ownerResult;
        var component=value as Component;
        if(component is null)
        {
            component=value.TryCast<Component>();
            if(component is null)return false;
            if(!Live(component))return true;
        }
        ownerResult=ComponentSource(component);
        if(owners.Count>=65536)owners.Clear();
        owners[key]=ownerResult;
        return ownerResult;
    }
    private static bool SoldierSource(Soldier soldier)
    {
            if(SourceComponent(soldier)==2)return true;
            var vehicle=soldier.GetCurrentVehicle();if(vehicle!=null&&Exempt(vehicle))return true;
            for(int slot=0;slot<2;slot++){var gun=soldier.GetHeldGun(slot);if(gun!=null&&(SourceComponent(gun)==2||SourceComponent(gun)==0&&Resource(gun.item_id)))return true;}
            return false;
        }
    private static bool ComponentSource(Component component)
    {
        if((component as TurretGun ?? component.TryCast<TurretGun>()) is {} mount&&mount.weapons!=null&&mount.weapons.Any(w=>w?.data!=null&&externalData.Contains(w.data.Pointer)))return true;
        byte origin=SourceComponent(component);if(origin==2)return true;
        var vehicle=component as Vehicle ?? component.TryCast<Vehicle>();
        if(origin==1&&vehicle!=null)return false;
        var owner=vehicle??component.GetComponentInParent<Vehicle>();
        return owner!=null&&(owner.Pointer!=component.Pointer?Exempt(owner):Resource(owner.name_id)||Resource(CloneName(owner.gameObject.name)));
    }
    private static byte SourceComponent(Component component)
    {
        if(entities.TryGetValue(component.Pointer,out byte result))return result;
        result=Tagged(component);if(entities.Count>=65536)entities.Clear();entities[component.Pointer]=result;return result;
    }
    internal static string CloneName(string name)=>name.EndsWith("(Clone)",StringComparison.Ordinal)?name[..^7].TrimEnd():name;
    internal readonly record struct Context(bool Previous,bool Saved=false,TurretAI? Hull=null,AIPlane? Aircraft=null,
        GroundMotion.State? Repair=null,GroundRepairReturn.Request? Return=null,GroundCombatAccuracy.ShotScope Accuracy=default,bool Assigning=false);
    internal static Context Save()=>new(active);
    internal static Context Begin(Il2CppObjectBase? value)
    {
        return Enter(Exempt(value));
    }
    internal static Context Enter(bool external)
    {
        bool previous=active;active=external;
        if(!active)return new(previous);
        var saved=new Context(previous,true,HullMgTargets.Current,AircraftGroundAttack.IsolationCurrent,GroundRepairAI.AiContext,
            GroundRepairReturn.Current,GroundCombatAccuracy.Current,RoofGunnerAI.IsolationAssigning);
        HullMgTargets.Current=null;AircraftGroundAttack.IsolationCurrent=null;GroundRepairAI.AiContext=null;
        GroundRepairReturn.Current=null;GroundCombatAccuracy.Current=default;RoofGunnerAI.IsolationAssigning=false;
        return saved;
    }
    internal static void Restore(Context scope)
    {
        if(scope.Saved)
        {
            HullMgTargets.Current=scope.Hull;AircraftGroundAttack.IsolationCurrent=scope.Aircraft;GroundRepairAI.AiContext=scope.Repair;
            GroundRepairReturn.Current=scope.Return;GroundCombatAccuracy.Current=scope.Accuracy;RoofGunnerAI.IsolationAssigning=scope.Assigning;
        }
        active=scope.Previous;
    }
    internal static void Forget(Vehicle vehicle)
    {entities.Remove(vehicle.Pointer);owners.Remove(vehicle.Pointer);foreach(var c in vehicle.GetComponentsInChildren<Component>(true))if(c!=null){entities.Remove(c.Pointer);owners.Remove(c.Pointer);soldiers.Remove(c.Pointer);}}
    internal static void Forget(Soldier soldier){entities.Remove(soldier.Pointer);owners.Remove(soldier.Pointer);soldiers.Remove(soldier.Pointer);}
    internal static void Clear(){active=false;entities.Clear();owners.Clear();soldiers.Clear();sources.Clear();externalData.Clear();aliases.Clear();bundles.Clear();if(aliasRoot!=null)Object.Destroy(aliasRoot);aliasRoot=null;}
}
