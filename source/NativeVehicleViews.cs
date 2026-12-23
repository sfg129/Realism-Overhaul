using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppObjectPool = Il2CppInterop.Runtime.Runtime.Il2CppObjectPool;

namespace ERRFO;

internal static unsafe class NativeVehicleViews
{
    // Use the same typed pool as interop callbacks. Never request a derived
    // wrapper from the pool without checking the actual IL2CPP class first.
    private static bool poolUnavailable;
    // Predicate only: do not materialize a derived wrapper to throw it away.
    internal static bool Is<T>(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase source)
        where T:Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
    {
        try
        {
            var id=source.Pointer;
            var expected=Il2CppClassPointerStore<T>.NativeClassPtr;
            if(id==IntPtr.Zero)return false;
            if(expected==IntPtr.Zero)return source.TryCast<T>()!=null;
            var actual=IL2CPP.il2cpp_object_get_class(id);
            return actual!=IntPtr.Zero && (actual==expected || IL2CPP.il2cpp_class_is_assignable_from(expected,actual));
        }
        finally { GC.KeepAlive(source); }
    }
    internal static T? As<T>(Vehicle source) where T:Vehicle
    {
        if(source is T known)return known;
        if(!poolUnavailable)
        {
            try
            {
                var id=source.Pointer;
                var expected=Il2CppClassPointerStore<T>.NativeClassPtr;
                if(id!=IntPtr.Zero&&expected!=IntPtr.Zero)
                {
                    var actual=IL2CPP.il2cpp_object_get_class(id);
                    if(actual!=IntPtr.Zero)
                    {
                        if(!IL2CPP.il2cpp_class_is_assignable_from(expected,actual))return null;
                        return Il2CppObjectPool.Get<T>(id);
                    }
                }
            }
            catch(Exception e)
            {
                poolUnavailable=true;
                Compatibility.Report(nameof(NativeVehicleViews),"typed view","FALLBACK",e.GetType().Name);
            }
            finally{GC.KeepAlive(source);}
        }
        return source.TryCast<T>();
    }

    // A Spottable and a Soldier/Vehicle are unrelated managed wrapper types
    // sharing one native ID and one weak interop pool slot. For vehicle-only
    // consumers keep the current native getter, but avoid displacing the
    // concrete wrapper with an interface wrapper on each observation.
    private const string Name="get_CurrentVisibleTarget";
    private static Func<IntPtr>? getter;
    private static IntPtr validated,vehicleClass,planeClass,soldierClass;
    internal static void Initialize()
    {
        getter=null;
        try
        {
            var method=typeof(TurretAI).GetMethod(Name,BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly);
            var field=typeof(TurretAI).GetField("NativeMethodInfoPtr_"+Name+"_Public_get_Spottable_0",
                BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly);
            if(method?.ReturnType!=typeof(Spottable)||method.IsVirtual||method.GetParameters().Length!=0||field?.FieldType!=typeof(IntPtr))
                throw new MissingMethodException(Name);
            var read=Expression.Lambda<Func<IntPtr>>(Expression.Field(null,field)).Compile();
            vehicleClass=Il2CppClassPointerStore<Vehicle>.NativeClassPtr;
            planeClass=Il2CppClassPointerStore<VehiclePlane>.NativeClassPtr;
            soldierClass=Il2CppClassPointerStore<Soldier>.NativeClassPtr;
            var entry=read();
            var owner=Il2CppClassPointerStore<TurretAI>.NativeClassPtr;
            var result=Il2CppClassPointerStore<Spottable>.NativeClassPtr;
            uint flags=0;
            if(entry==IntPtr.Zero||vehicleClass==IntPtr.Zero||owner==IntPtr.Zero||result==IntPtr.Zero||
               IL2CPP.il2cpp_method_get_class(entry)!=owner||IL2CPP.il2cpp_method_get_param_count(entry)!=0||
               (IL2CPP.il2cpp_method_get_flags(entry,ref flags)&0x50)!=0||
               Marshal.PtrToStringUTF8(IL2CPP.il2cpp_method_get_name(entry))!=Name)
                throw new InvalidDataException("Target getter changed");
            var type=IL2CPP.il2cpp_method_get_return_type(entry);
            if(type==IntPtr.Zero||IL2CPP.il2cpp_class_from_type(type)!=result)
                throw new InvalidDataException("Target result changed");
            validated=entry;
            getter=read;
            Compatibility.Report(nameof(NativeVehicleViews),Name,"READY","current getter; concrete vehicle view only");
        }
        catch(Exception e){Fallback(e);}
    }

    private static void Fallback(Exception e)
    {
        getter=null;
        Compatibility.Report(nameof(NativeVehicleViews),Name,"FALLBACK",e.GetType().Name);
    }

    internal static bool Read(TurretAI ai,out IntPtr raw)
    {
        raw=IntPtr.Zero;
        if(getter is not {} read)return false;
        if(read()!=validated){Fallback(new MissingMethodException(Name));return false;}
        // Match the generated instance getter. Surface its exception without
        // invoking the getter a second time or converting it into a miss.
        IntPtr error=IntPtr.Zero;
        raw=IL2CPP.il2cpp_runtime_invoke(validated,ai.Pointer,null,ref error);
        Il2CppException.RaiseExceptionIfNecessary(error);
        GC.KeepAlive(ai);
        return true;
    }

    internal static bool Matches(TurretAI? ai,Vehicle expected)
    {
        if(ai is null)return false;
        var id=expected.Pointer;
        return Read(ai,out var raw)?raw==id:ai.CurrentVisibleTarget?.Pointer==id;
    }

    internal static Vehicle? Current(TurretAI? ai,Vehicle? previous)
    {
        if(ai is null)return null;
        if(!Read(ai,out var raw))return GroundCombatAI.VehicleView(ai.CurrentVisibleTarget,previous);
        if(raw==IntPtr.Zero)return null;
        if(previous is not null&&previous.Pointer==raw&&previous!=null)return previous;
        if(!IL2CPP.il2cpp_class_is_assignable_from(vehicleClass,IL2CPP.il2cpp_object_get_class(raw)))return null;
        return Il2CppObjectPool.Get<Vehicle>(raw);
    }

    internal static bool IsAirSpottable(IntPtr raw)
    {
        if(raw==IntPtr.Zero)return false;
        var actual=IL2CPP.il2cpp_object_get_class(raw);
        if(actual==IntPtr.Zero)return false;
        var sc=soldierClass!=IntPtr.Zero?soldierClass:Il2CppClassPointerStore<Soldier>.NativeClassPtr;
        if(sc!=IntPtr.Zero&&(actual==sc||IL2CPP.il2cpp_class_is_assignable_from(sc,actual)))return false;
        var pc=planeClass!=IntPtr.Zero?planeClass:Il2CppClassPointerStore<VehiclePlane>.NativeClassPtr;
        if(pc!=IntPtr.Zero&&(actual==pc||IL2CPP.il2cpp_class_is_assignable_from(pc,actual)))return true;
        var vc=vehicleClass!=IntPtr.Zero?vehicleClass:Il2CppClassPointerStore<Vehicle>.NativeClassPtr;
        if(vc!=IntPtr.Zero&&IL2CPP.il2cpp_class_is_assignable_from(vc,actual))return false;
        return new Spottable(raw).IsAirVehicle();
    }
}
