using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;
namespace ERRFO;

// VehicleDamagablePart.Awake adds this stock material tag. It has one sound
// enum and no instance/lifecycle work. Keep the original tag and collider;
// only its presence is exempted from the cold motion-batch safety audit.
internal static class ArmorBatchMarkerPolicy
{
    internal static readonly bool PassiveContract=CheckPassiveContract(typeof(FootStepSpecifier));
    internal static bool CheckPassiveContract(Type type)
    {
        if(type.BaseType!=typeof(MonoBehaviour))return false;
        var property=type.GetProperty("overrideStepSound",BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly);
        if(property?.PropertyType!=typeof(FootstepType)||!property.CanRead||!property.CanWrite)return false;
        bool add=false;
        foreach(var method in type.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly))
        {
            if(method.Name is "get_overrideStepSound" or "set_overrideStepSound")continue;
            var args=method.GetParameters();
            if(method.Name=="AddTo"&&method.IsStatic&&method.ReturnType==typeof(void)&&args.Length==2
                &&args[0].ParameterType==typeof(GameObject)&&args[1].ParameterType==typeof(ImpactType)){add=true;continue;}
            return false;
        }
        return add;
    }
    internal static bool Allowed(MonoBehaviour script)
    {
        if(script==null)return false;
        if(script.TryCast<VehicleDamagablePart>()!=null)return true;
        // Exact native class, never an arbitrary subclass with extra logic.
        if(!PassiveContract||IL2CPP.il2cpp_object_get_class(script.Pointer)!=Il2CppClassPointerStore<FootStepSpecifier>.NativeClassPtr)return false;
return true;
    }
    internal static string Name(MonoBehaviour script)
    {
        if(script==null)return "missing script";
        var type=IL2CPP.il2cpp_object_get_class(script.Pointer);
        return (Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_namespace(type))??"")+"."+
            (Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_name(type))??"unknown");
    }
}
