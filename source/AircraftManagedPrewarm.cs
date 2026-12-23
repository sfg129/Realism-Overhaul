using System.Diagnostics;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ERRFO;

internal static class AircraftManagedPrewarm
{
    internal static void Initialize()
    {
        var methods=new (Type Type,string Name)[]
        {
            (typeof(AircraftHandling),"Rule"),
            (typeof(AircraftHandling),nameof(AircraftHandling.InitializeLife)),
            (typeof(AircraftProtection),nameof(AircraftProtection.Register)),
            (typeof(AircraftProtectionRules),nameof(AircraftProtectionRules.NativeCanopy)),
            (typeof(AircraftProtection),nameof(AircraftProtection.Impact)),
            (typeof(AircraftProtectionMath),nameof(AircraftProtectionMath.Capsule)),
            (typeof(P51Volley),"RegisterGun"),
            (typeof(P51Ammo),nameof(P51Ammo.CleanupInventory)),
            (typeof(AircraftAmmoBelt),nameof(AircraftAmmoBelt.Prepare))
        };
        foreach(var (type,name) in methods)
        {
            try
            {
                var method=AccessTools.DeclaredMethod(type,name)??throw new MissingMethodException(type.Name,name);
                // Prepare the managed entry point. No constructor or gameplay method is called.
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            catch(Exception error){Compatibility.Error("AircraftManagedPrewarm",type.Name+"."+name,error);}
        }
    }

    
}
