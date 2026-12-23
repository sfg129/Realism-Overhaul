using System.Reflection;
using System.Runtime.CompilerServices;
namespace ERRFO;

// Compile selected managed bodies after patch installation, during the
// existing budgeted load jobs. Audited CLR-only collection initialization is
// separately named and measured; no Unity/native body is executed for warming.
internal static class RuntimeColdPreparation
{
    private static readonly HashSet<RuntimeMethodHandle> done=new();
    private static readonly HashSet<string> warmed=new(StringComparer.Ordinal);
    
    private static IEnumerable<MethodBase> Methods()
    {
        foreach(var type in Roots().SelectMany(Descendants))
        {
            foreach(var m in type.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly))yield return m;
            foreach(var m in type.GetConstructors(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance))yield return m;
        }
        foreach(var method in ClosedInteropMethods())yield return method;
    }
    private static IEnumerable<Type> Descendants(Type root)
    {yield return root;foreach(var nested in root.GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic))foreach(var type in Descendants(nested))yield return type;}
    private static IEnumerable<Type> Roots()
    {
        return new[]{typeof(InfantryMachineGunners),typeof(RearDeckGun),typeof(TankDestroyerM2),typeof(DestroyerGunReach),
            typeof(RearDeckGeometry),typeof(RearDeckMotion),typeof(VehicleDebrisSurfaces),typeof(DebrisComponentSelection),
            typeof(MountedMachineGunCases),typeof(RoofGunSurfaces),typeof(AircraftProtection),typeof(AircraftAudio),typeof(NativeNameReads),typeof(LocalizationIndex),typeof(GroundAmmoOrder),typeof(ShermanRoofEquipment),
            typeof(GroundDriver),typeof(GroundArmorGeometry),typeof(GroundArmorQueryBatch),typeof(RoofGunArmor),typeof(GermanCupolaCollision),typeof(NativeCVMG),typeof(RoofTargetTypes),typeof(DragFlightPath),typeof(RebuiltBallistics),typeof(RebuiltBallisticMounts),typeof(VolumeDeflection),typeof(SteelVolumeMath)};
    }
    private static IEnumerable<MethodBase> ClosedInteropMethods()
    {
        Type? pool=typeof(Il2CppInterop.Runtime.IL2CPP).Assembly.GetType("Il2CppInterop.Runtime.Runtime.Il2CppObjectPool");
        foreach(var owner in new[]{typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase),pool})
        {
            if(owner==null)continue;
            foreach(var method in owner.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance))
            {
                if(!method.IsGenericMethodDefinition||method.GetGenericArguments().Length!=1||method.Name is not ("TryCast" or "Cast" or "Get"))continue;
                foreach(var type in new[]{typeof(Soldier),typeof(Vehicle),typeof(UnityEngine.Component),typeof(VehiclePlane),typeof(TurretGun),typeof(CustomSquad)})
                {
                    MethodInfo? closed=null;try{closed=method.MakeGenericMethod(type);}catch{/* changed constraints stay on first-use fallback */}
                    if(closed!=null)yield return closed;
                }
            }
        }
    }
    internal static IEnumerable<(string Key,Action Work)> Jobs()
    {
        yield return ("managed-collections|infantry-roster",()=>WarmManaged("infantry-roster",InfantryMachineGunners.WarmManagedCollections));
        foreach(var method in Methods())
        {
            if(method.ContainsGenericParameters||method.IsAbstract||method.GetMethodBody()==null||done.Contains(method.MethodHandle))continue;
            var target=method;yield return ("managed-jit|"+method.DeclaringType!.FullName+"|"+method.MetadataToken,()=>Prepare(target));
        }
    }
    private static void Prepare(MethodBase method)
    {
        if(!done.Add(method.MethodHandle))return;
        try{RuntimeHelpers.PrepareMethod(method.MethodHandle);}
        catch{/* unknown/generic runtime thunk retains actual first-use compilation */}
    }
    private static void WarmManaged(string key,Action action)
    {
        if(!warmed.Add(key))return;
        try{action();}catch{/* A failed warmup keeps the existing first-use fallback. */}
    }
}
