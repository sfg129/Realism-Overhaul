using HarmonyLib;

namespace ERRFO;

internal static class GroundHandling
{
    private sealed record Entry(VehicleWithWheels Vehicle, VehicleWithWheels.OnEnemyEncounter Original);
    private static readonly Dictionary<IntPtr, Entry> carriers = new();
    internal static bool Ready { get; private set; }
    internal static string Unit(Vehicle vehicle) => GroundWeaponPolicy.Normalize(
        string.IsNullOrEmpty(vehicle.name_id) ? vehicle.gameObject.name : vehicle.name_id);
    internal static void Initialize() => Ready = true;
    internal static void Classify(VehicleWithWheels vehicle)
    {
        if (!Ready || !GroundHandlingPolicy.CombatCarrier(Unit(vehicle))) return;
        if (!carriers.ContainsKey(vehicle.Pointer))
        {
            // Preserve unexpected future AI layouts, rather than overriding their roles.
            if (vehicle.aiType != VehicleWithWheels.WheeledVehicleAi.attackVehicle) return;
            carriers.Add(vehicle.Pointer, new(vehicle, vehicle.onEnemyEncounter));
            Compatibility.Report("CombatCarrier", vehicle.name_id, "APPLIED",
                "onEnemyEncounter=" + vehicle.onEnemyEncounter + "->nothing; native combat AI; manual dismount/escape retained");
        }
        vehicle.onEnemyEncounter = VehicleWithWheels.OnEnemyEncounter.nothing;
    }
    internal static void Started(Vehicle vehicle)
    {
        if (!Ready) return;
        var wheels = vehicle.TryCast<VehicleWithWheels>();
        if (wheels != null) Classify(wheels);
    }
    internal static void Forget(Vehicle vehicle)
    {
        carriers.Remove(vehicle.Pointer);
    }
    internal static void Clear()
    {
        Ready = false;
        foreach (var e in carriers.Values)
            try { if (e.Vehicle != null && e.Vehicle.onEnemyEncounter == VehicleWithWheels.OnEnemyEncounter.nothing)
                e.Vehicle.onEnemyEncounter = e.Original; }
            catch (Exception error) { Compatibility.Error("CombatCarrier", "restore", error); }
        carriers.Clear();
    }
}

[HarmonyPatch(typeof(VehicleWithWheels), nameof(VehicleWithWheels.Awake))]
internal static class GroundHandlingAwake
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VehicleWithWheels __instance)
    { try { GroundHandling.Classify(__instance); } catch (Exception e) { Compatibility.Error("CombatCarrier", "spawn", e); } }
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class GroundHandlingStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    { try { GroundHandling.Started(__instance); } catch (Exception e) { Compatibility.Error("GroundHandling", "spawn", e); } }
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class GroundHandlingDestroy
{
    private static void Prefix(Vehicle __instance) => GroundHandling.Forget(__instance);
}
