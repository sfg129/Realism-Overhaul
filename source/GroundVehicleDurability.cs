using HarmonyLib;

namespace ERRFO;

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Awake))]
internal static class GroundVehicleDurability
{
    private static readonly HashSet<string> reported = new(StringComparer.Ordinal);

    [HarmonyPriority(Priority.Last)]
    internal static void Prefix(Vehicle __instance)
    {
        try
        {
            // Vehicle.Awake itself sets name_id from the clone name. At this point
            // name_id can still be empty or belong to another pre-instantiation alias.
            // VehiclePlane has a separate Awake path with its own part-health cache.
            string name = GroundWeaponPolicy.Normalize(__instance.gameObject.name);
            if (name is "LVT2MGS" or "LVT4MGS" && __instance.TryCast<VehicleTank>() != null)
                name += "DRIVABLE";
            short? target = GroundVehicleRevisionPolicy.HullLife(name);
            if (target is not { } life || __instance.TryCast<VehiclePlane>() != null) return;
            short before = __instance.life;
            // Native Awake snapshots live life_total into Maxlife; initialize both once,
            // before that snapshot and before MovableVehicle initializes internal pools.
            __instance.life = life;
            __instance.life_total = life;
            if (reported.Add(name)) Compatibility.Report("GroundVehicleDurability", name, "APPLIED", $"hull={before}->{life};Awake only");
        }
        catch (Exception error) { Compatibility.Error("GroundVehicleDurability", "initial-life", error); }
    }
}
