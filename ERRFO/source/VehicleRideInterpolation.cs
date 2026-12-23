using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

internal static class VehicleRideInterpolation
{
    // These UnityPlayer icalls exist in the current game, but their managed
    // properties were stripped from its generated Rigidbody interop class.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetInterpolation(IntPtr body);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetInterpolation(IntPtr body, int mode);
    private static GetInterpolation? getMode;
    private static SetInterpolation? setMode;
    private static Vehicle? current;
    private static VehicleWithWheels? wheels;
    private static Rigidbody? body;
    private static int originalMode;
    private enum Phase { Running, Paused, Rebuilding }
    private static Phase phase;
    private static int appliedMode;
    private static int resumedSteps;
    private static float lastFixedTime;
    private static Vector3 pausePosition;
    private static bool disabled;
    internal static bool IsActive(ShermanStabilizer.Mount row) => current?.Pointer == row.Owner.Pointer;
    internal static bool IsActive(Vehicle vehicle) => current?.Pointer == vehicle.Pointer;
    internal static bool Excludes(Vehicle vehicle) => NativeVehicleViews.As<VehiclePlane>(vehicle) != null || vehicle.IsAirVehicle();

    internal static void Refresh()
    {
        if (disabled || !ShermanStabilizer.Ready) return;
        try
        {
            // Aircraft write their attitude directly in Update. Keep them out
            // of the interpolation lease in every seat and control mode.
            // Limit the lease to the currently occupied vehicle, so remote LOD
            // and network-controlled movement retain their original settings.
            var selected = PlayerController.currentController?.ControlledVehicle;
            if (selected != null && Excludes(selected)) { Release(); return; }
            if (selected != null && current != null && selected.Pointer == current.Pointer)
            {
                if (current.IsPhysicsEnabled && (wheels == null || !wheels.drivingSimple)
                    && body != null && !body.isKinematic)
                { UpdatePauseState(); return; }
                Release();
                return;
            }
            Release();
            if (selected == null || !selected.IsPhysicsEnabled) return;
            var wheeled = NativeVehicleViews.As<VehicleWithWheels>(selected);
            if (wheeled != null && wheeled.drivingSimple) return;
            var rb = selected.GetRigidbody();
            if (rb == null || rb.isKinematic) return;
            getMode ??= IL2CPP.ResolveICall<GetInterpolation>("UnityEngine.Rigidbody::get_interpolation");
            setMode ??= IL2CPP.ResolveICall<SetInterpolation>("UnityEngine.Rigidbody::set_interpolation");
            if (getMode == null || setMode == null) throw new MissingMethodException("Rigidbody interpolation icalls unavailable");
            originalMode = getMode(rb.Pointer);
            if (originalMode is < 0 or > 2) throw new InvalidOperationException("Unexpected Rigidbody interpolation mode");
            current = selected; wheels = wheeled; body = rb;
            // Record ownership before setting, so an exception also attempts
            // restoration. Never alter kinematic / LOD driving transforms.
            appliedMode = originalMode;
            phase = Phase.Running;
            resumedSteps = 0;
            if (Stopped()) Suspend();
            else ChangeMode(1); // RigidbodyInterpolation.Interpolate
            ShermanStabilizer.ResetDisplaySample(selected);
        }
        catch (Exception e)
        {
            Release(); disabled = true;
            Plugin.Logger.LogWarning("Vehicle ride interpolation disabled; stabilizer and other features retained: " + e);
        }
    }
    private static bool Stopped() => Time.timeScale <= 0f || Pause.IsTimePaused();

    private static bool ChangeMode(int mode)
    {
        if (body == null || getMode == null || setMode == null) return false;
        // A later owner's setting must not be undone on a pause transition.
        if (getMode(body.Pointer) != appliedMode) { Release(); return false; }
        if (appliedMode != mode)
        {
            // Save the intended setting first so failure cleanup can restore it.
            appliedMode = mode;
            setMode(body.Pointer, mode);
        }
        return true;
    }
    private static void Suspend()
    {
        if (current == null || !ChangeMode(0)) return;
        phase = Phase.Paused; resumedSteps = 0;
        pausePosition = current.transform.position;
        ShermanStabilizer.ResetDisplaySample(current);
    }
    private static void BeginResume()
    {
        if (current == null) return;
        var p = current.transform.position;
        float x = p.x - pausePosition.x,y = p.y - pausePosition.y,z = p.z - pausePosition.z;
        phase = Phase.Rebuilding; resumedSteps = 0; lastFixedTime = float.NaN;
        ShermanStabilizer.ResetDisplaySample(current);
    }
    private static void UpdatePauseState()
    {
        if (Stopped())
        {
            if (phase != Phase.Paused) Suspend();
            return;
        }
        if (phase == Phase.Paused) BeginResume();
        // Update/camera run after this frame's native physics steps. Do not
        // reuse the two pre-pause poses when restoring interpolation.
        if (phase == Phase.Rebuilding && resumedSteps >= 2 && ChangeMode(1))
        {
            phase = Phase.Running;
            ShermanStabilizer.ResetDisplaySample(current!);
        }
    }
    internal static void PhysicsStepById(IntPtr id)
    {
        if (current is null || current.Pointer != id) return;
        PhysicsStep(current);
    }
    internal static void PhysicsStep(Vehicle vehicle)
    {
        if (current?.Pointer != vehicle.Pointer) return;
        try
        {
            if (Stopped()) return;
            if (phase == Phase.Paused) BeginResume();
            if (phase != Phase.Rebuilding || lastFixedTime == Time.fixedTime) return;
            lastFixedTime = Time.fixedTime;
            if (resumedSteps < 2) resumedSteps++;
        }
        catch (Exception e)
        {
            Release(); disabled = true;
            Plugin.Logger.LogWarning("Vehicle pause interpolation disabled; other features retained: " + e);
        }
    }
    private static void Release()
    {
        var old = current; var rb = body; int mode = originalMode,lastApplied = appliedMode;
        current = null; wheels = null; body = null;
        phase = Phase.Running; resumedSteps = 0;
        if (old == null) return;
        try
        {
            // Do not overwrite a later mode selected by another plugin.
            if (mode != lastApplied && rb != null && getMode != null && setMode != null && getMode(rb.Pointer) == lastApplied)
                setMode(rb.Pointer, mode);
            if (old != null) ShermanStabilizer.ResetDisplaySample(old);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("Vehicle ride restore: " + e.Message); }
    }
    internal static void Forget(IntPtr owner)
    { if (current?.Pointer == owner) Release(); }
    internal static void Shutdown() => Release();
}

[HarmonyPatch(typeof(VehicleSimpleDrive), nameof(VehicleSimpleDrive.OnEnterSimple))]
internal static class VehicleRideSimpleDrivePatch
{
    private static void Prefix(VehicleSimpleDrive __instance)
    {
        try
        {
            var owner = __instance.veh;
            if (owner != null) VehicleRideInterpolation.Forget(owner.Pointer);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("Vehicle ride LOD restore: " + e.Message); }
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnPhysicsChanged))]
internal static class VehicleRidePhysicsPatch
{
    private static void Prefix(Vehicle __instance) => VehicleRideInterpolation.Forget(__instance.Pointer);
}

// SetTimeSpeed also changes Physics.simulationMode. The postfix runs in the
// same call, before Unity's next interpolation pass, and observes the actual
// result (multiplayer pause menus leave time running).
[HarmonyPatch(typeof(ResourcesManager), nameof(ResourcesManager.SetTimeSpeed))]
internal static class VehicleRideTimeSpeedPatch
{
    private static void Postfix() => VehicleRideInterpolation.Refresh();
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.FixedUpdate))]
internal static class VehicleRideFixedStepPatch
{
    private static void Postfix(Vehicle __instance) => VehicleRideInterpolation.PhysicsStep(__instance);
}
