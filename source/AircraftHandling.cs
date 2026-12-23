using HarmonyLib;

namespace ERRFO;

internal static class AircraftHandling
{
    private static AircraftHandlingRule? Rule(VehiclePlane plane) => AircraftHandlingPolicy.Find(plane.name_id)
        ?? AircraftHandlingPolicy.Find(plane.gameObject.name);
    internal static void InitializeLife(VehiclePlane plane)
    {
        try
        {
            short original = Rule(plane)?.Life ?? plane.life;
            if (!AircraftProtection.TrackHealth(plane, original)) return;
            short life = (short)Math.Clamp((int)original, 1, short.MaxValue);
            short before = plane.life;
            // Serialized life and live ProtectedShort life_total are distinct.
            // Vehicle.Awake snapshots life_total into Maxlife, so initialize both
            // before the native snapshot; never re-heal in Start.
            plane.life = life;
            plane.life_total = life;
        }
        catch (Exception error)
        { Plugin.Logger.LogWarning("Aircraft initial life adjustment skipped: " + error.Message); }
    }
    internal static void Apply(VehiclePlane plane)
    {
        try
        {
            var rule = Rule(plane);
            if (rule is not { } row) return;
            float rotation = plane.rotationSpeed,speed = plane.maxKmhSpeed,thrust = plane.timeFromZeroToMaxThrust;
            if (row.Rotation is { } r) plane.rotationSpeed = r;
            if (row.Speed is { } s) plane.maxKmhSpeed = s;
            if (row.ThrustTime is { } t) plane.timeFromZeroToMaxThrust = t;
        }
        catch (Exception error)
        { Plugin.Logger.LogWarning("Aircraft handling adjustment skipped; other features retained: " + error.Message); }
    }
}

// Awake covers native AI setup; Start reapplies after the original startup path.
// No per-frame scanning, prefab mutation, or Rigidbody/interpolation changes.
[HarmonyPatch(typeof(VehiclePlane), nameof(VehiclePlane.Awake))]
internal static class AircraftHandlingAwake
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(VehiclePlane __instance) => AircraftHandling.InitializeLife(__instance);
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VehiclePlane __instance) { AircraftHandling.Apply(__instance); AircraftProtection.Register(__instance); }
}

[HarmonyPatch(typeof(VehiclePlane), nameof(VehiclePlane.Start))]
internal static class AircraftHandlingStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VehiclePlane __instance) => AircraftHandling.Apply(__instance);
}
