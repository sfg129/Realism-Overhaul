using HarmonyLib;
using Il2CppInterop.Runtime;

namespace ERRFO;

internal static class ArmorThickness
{
    internal static string Name(Vehicle vehicle) => !string.IsNullOrEmpty(vehicle.name_id)
        ? ArmorThicknessPolicy.Normalize(vehicle.name_id)
        : ArmorThicknessPolicy.Normalize(vehicle.gameObject.name);
    internal static bool Apply(string name, VehicleDamagablePart part)
    {
        float before = part.armorThickness;
        bool tire = part.TryCast<VehicleDamageableWheelPart>() is not null;
        float after = tire ? 1f : ArmorThicknessPolicy.Resolve(name, before);
        if (after == before) return false;
        part.armorThickness = after;
        return true;
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Awake))]
internal static class ArmorVehicleAwakePatch
{
    private static void Postfix(Vehicle __instance)
    {
        try
        {
            string name = ArmorThickness.Name(__instance);
            bool target = ArmorThicknessPolicy.IsTarget(name);
            // Also cover inactive children whose own Awake has not run yet.
            foreach (var part in __instance.GetComponentsInChildren<VehicleDamagablePart>(true))
                if (part is not null && (target || part.TryCast<VehicleDamageableWheelPart>() is not null)) ArmorThickness.Apply(name, part);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Armor initialization fallback: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.RegisterDamageablePart))]
internal static class ArmorRegistrationPatch
{
    private static void Prefix(Vehicle __instance, VehicleDamagablePart __0)
    {
        try
        {
            // Base part Awake registers all subclasses. Cover either Awake ordering,
            // and additional parts instantiated after the root vehicle initialized.
            // Unity's overloaded != null rejects isolated IL2CPP MonoBehaviour fixtures
            // because they deliberately have no native scene object. Only a missing
            // managed wrapper should prevent reading this component's serialized fields.
            if (__0 is not null) ArmorThickness.Apply(ArmorThickness.Name(__instance), __0);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Armor registration fallback: {e.Message}"); }
    }
}


