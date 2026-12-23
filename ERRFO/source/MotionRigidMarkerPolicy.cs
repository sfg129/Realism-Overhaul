using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;
namespace ERRFO;

// The stock damage-part Awake adds this sound-material marker. Accept only
// the exact native class and an unchanged passive interface, never subclasses.
internal static class MotionRigidMarkerPolicy
{
    internal static readonly bool PassiveContract=CheckContract(typeof(FootStepSpecifier));
    internal static bool CheckContract(Type type)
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
    internal static bool Passive(MonoBehaviour script)
    {
        if(!PassiveContract||script==null||IL2CPP.il2cpp_object_get_class(script.Pointer)!=Il2CppClassPointerStore<FootStepSpecifier>.NativeClassPtr)return false;
return true;
    }
}
