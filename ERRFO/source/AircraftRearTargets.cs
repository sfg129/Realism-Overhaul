using HarmonyLib;

namespace ERRFO;

internal static class AircraftRearTargets
{
    private static readonly Dictionary<IntPtr, bool> cache = new();
    internal static void Clear() => cache.Clear();
    internal static bool Applies(TurretAI ai)
    {
        if (ai == null) return false;
        var id = ai.Pointer;
        if (cache.TryGetValue(id, out bool cached)) return cached;
        var turret = ai.turret;
        var plane = turret?.GetRootVehicle() is {} owner ? NativeVehicleViews.As<VehiclePlane>(owner) : null;
        bool result = false;
        if (plane != null)
        {
            var seat = turret!.GetSeat();
            var driver = plane.GetDriverSeat();
            result = seat != null && (driver == null || seat.Pointer != driver.Pointer);
        }
        if (turret != null)
        {
            if (cache.Count >= 4096) cache.Clear();
            cache[id] = result;
        }
        return result;
    }
    internal static bool Allowed(Spottable? target) => target != null && target.IsAirVehicle();
    internal static void ClearGroundTarget(TurretAI ai)
    {
        if (NativeVehicleViews.Read(ai, out var raw))
        {
            if (raw != IntPtr.Zero && !NativeVehicleViews.IsAirSpottable(raw))
            { ai.CurrentVisibleTarget = null; ai.targetInWeaponRange = false; }
        }
        else if (ai.CurrentVisibleTarget is {} current && !Allowed(current))
        { ai.CurrentVisibleTarget = null; ai.targetInWeaponRange = false; }
        // A radio request must not bypass the visible-target restriction.
        ai.supportedSquad = null;
    }
}

// CanSee is called while scoring both infantry and non-air vehicles. Reject
// them before selection, so a nearer ground unit cannot hide an air candidate.
[HarmonyPatch(typeof(TurretAI), nameof(TurretAI.CanSee))]
internal static class AircraftRearVisibilityPatch
{
    private static bool Prefix(TurretAI __instance, Spottable __0, ref bool __result)
    {
        if (!AircraftRearTargets.Applies(__instance) || AircraftRearTargets.Allowed(__0)) return true;
        __result = false; return false;
    }
}

[HarmonyPatch(typeof(TurretAI), nameof(TurretAI.FindBestTarget))]
internal static class AircraftRearSelectionPatch
{
    private static void Prefix(TurretAI __instance, ref bool? __state)
    {
        if (!AircraftRearTargets.Applies(__instance)) return;
        __state = __instance.turret.isAA;
        // This native flag includes aircraft in the candidate search. It does
        // not alter ammunition, ballistics, player controls or the mount asset.
        __instance.turret.isAA = true;
        AircraftRearTargets.ClearGroundTarget(__instance);
    }
    private static void Finalizer(TurretAI __instance, bool? __state)
    {
        if (!__state.HasValue) return;
        __instance.turret.isAA = __state.Value;
        AircraftRearTargets.ClearGroundTarget(__instance);
    }
}

[HarmonyPatch(typeof(TurretAI), nameof(TurretAI.AutoPilot))]
internal static class AircraftRearAutopilotPatch
{
    private static void Prefix(TurretAI __instance)
    {
        // Also remove a stale ground target between native refresh intervals.
        if (AircraftRearTargets.Applies(__instance)) AircraftRearTargets.ClearGroundTarget(__instance);
    }
}
