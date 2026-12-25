using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal readonly record struct TraverseRate(float Yaw, float Pitch, bool Powered = false)
{
    // ManualRotate integrates pitch at half of its shared speed.
    internal float ManualPitch(float input) => Math.Clamp(input, -1f, 1f) * (2f * Pitch / Yaw);
}

// Reuse the native rotation motor, limits and audio. The speed getter drives
// yaw without the vanilla damage multiplier. Only narrow pitch (and repeat
// requests within the same simulation step) while the motor is running.
internal sealed class GroundTurretTraverse
{
    private static readonly Dictionary<IntPtr, GroundTurretTraverse> mounts = new();
    private static bool ready;
    private readonly IntPtr owner;
    private readonly TraverseRate normal;
    private readonly MovableVehicle? engine;
    private double sampledAt = double.NaN, lastTime = double.NaN;
    private TraverseRate sampled;
    private float yawLeft, pitchLeft;

    private GroundTurretTraverse(IntPtr owner, TraverseRate normal, MovableVehicle? engine)
    {
        this.owner = owner;
        this.normal = normal;
        this.engine = engine;
    }

    internal static void Initialize()
    {
        foreach (var hook in new[] { nameof(ShermanStabilizerStartPatch), nameof(ShermanStabilizerCleanupPatch),
            nameof(ShermanStabilizerRotationPatch), nameof(GroundTraverseSpeedPatch), nameof(GroundTraverseManualPatch) })
            if (!Compatibility.HasHook(hook)) throw new MissingMethodException(hook);
        ready = true;
    }

    internal static void Shutdown() { ready = false; mounts.Clear(); }
    internal static bool Has(IntPtr id) => mounts.ContainsKey(id);
    internal static void Forget(IntPtr vehicle)
    {
        foreach (var item in mounts)
            if (item.Value.owner == vehicle) mounts.Remove(item.Key);
    }

    internal static void Register(TurretGun gun)
    {
        if (!ready || gun == null) return;
        try
        {
            var vehicle = gun.rootVehicle ?? gun.GetRootVehicle();
            if (vehicle == null) return;
            var plane = NativeVehicleViews.As<VehiclePlane>(vehicle);
            if (plane != null || NativeVehicleViews.Is<Glider>(vehicle))
            {
                // Only independently crewed defensive mounts. Do not change a
                // pilot's fixed guns, stores or an unoccupied accessory pivot.
                if (plane?.GetPilotTurret()?.Pointer == gun.Pointer) return;
                foreach (var seat in vehicle.seats)
                {
                    if (seat == null || seat.isDriver || seat.connectedTurret?.Pointer != gun.Pointer) continue;
                    string aircraft = AircraftVolleyPolicy.CanonicalPlane(vehicle.gameObject.name);
                    if (aircraft.Length == 0) aircraft = AircraftVolleyPolicy.CanonicalPlane(vehicle.name_id);
                    // The enclosed G3M turret retains its native motor on both axes.
                    if (AircraftDefensiveArc.NativeMotor(aircraft, gun.gameObject.name)) return;
                    AircraftDefensiveArc.Install(aircraft, vehicle, gun);
                    gun.rotationSpeed = 90f;
                    mounts[gun.Pointer] = new(vehicle.Pointer, new(90f, 90f), null);
                    break;
                }
                return;
            }
            var root = vehicle.gameObject;
            string node = gun.gameObject.Pointer == root.Pointer ? "" : GroundWeaponPolicy.Normalize(gun.name);
            string unit = GroundWeaponPolicy.Normalize(root.name);
            var rate = GroundTraversePolicy.Lookup(unit, node);
            if (rate.Yaw == 0 && !string.IsNullOrEmpty(vehicle.name_id))
            {
                unit = GroundWeaponPolicy.Normalize(vehicle.name_id);
                rate = GroundTraversePolicy.Lookup(unit, node);
            }
            if (rate.Yaw == 0) return;
            // Keep native consumers in sync, but register both axes as well:
            // vanilla manual pitch would otherwise be half of the yaw rate.
            if (GroundTraversePolicy.IsRoofGun(unit, node))
                gun.rotationSpeed = rate.Yaw;
            var motor = rate.Powered ? vehicle.TryCast<MovableVehicle>() : null;
            if (rate.Powered && motor == null) return;
            mounts[gun.Pointer] = new(vehicle.Pointer, rate, motor);
        }
        catch (Exception e) { Compatibility.Error("GroundTurretTraverse", "registration", e); }
    }

    private TraverseRate Current()
    {
        if (engine is null) return normal;
        // Share a single engine snapshot between both manual input axes and
        // ApplyRotation, including any repeated requests in this step.
        double now = Time.timeAsDouble;
        if (now == sampledAt) return sampled;
        var controls = GroundMotion.Find(engine)?.Engine;
        bool running = engine != null && engine.engineStarted && (short)engine.engineLife > 0
            && (controls == null || (controls.Requested && !controls.ForcedOff));
        sampled = running ? normal : new(6f, 4f);
        sampledAt = now;
        return sampled;
    }

    internal static bool TryRate(IntPtr id, out TraverseRate rate)
    {
        rate = default;
        if (!mounts.TryGetValue(id, out var drive)) return false;
        try { rate = drive.Current(); return true; }
        catch (Exception e) { Disable(id, e); return false; }
    }

    internal static Request Before(Turret gun)
    {
        if (!mounts.TryGetValue(gun.Pointer, out var drive)) return default;
        try { return drive.Limit(gun, drive.Current()); }
        catch (Exception e) { Disable(gun.Pointer, e); return default; }
    }

    private static void Disable(IntPtr id, Exception e)
    {
        mounts.Remove(id);
        Compatibility.Error("GroundTurretTraverse", "mount reverted to native motor", e);
    }

    internal readonly record struct Request(LookParameters? Target, float Yaw, float Pitch,
        float LimitedYaw, float LimitedPitch)
    {
        internal void Restore()
        {
            if (Target is null) return;
            // Respect intervening changes by other patches.
            if (Yaw != LimitedYaw && Target.leftRight == LimitedYaw) Target.leftRight = Yaw;
            if (Pitch != LimitedPitch && Target.upDown == LimitedPitch) Target.upDown = Pitch;
        }
    }

    private Request Limit(Turret gun, TraverseRate rate)
    {
        var current = gun.currentRotation;
        var target = gun.targetRotation;
        if (current == null || target == null || current.Pointer == target.Pointer) return default;
        double now = Time.timeAsDouble;
        bool first = now != lastTime;
        if (first)
        {
            // Multiple requests in the same simulation step share travel.
            // Time.timeAsDouble also advances for separate physics substeps.
            float dt = Math.Max(0f, Time.deltaTime);
            yawLeft = rate.Yaw * dt;
            pitchLeft = rate.Pitch * dt;
            lastTime = now;
        }
        float yaw = target.leftRight, pitch = target.upDown;
        float x = LimitAxis(current.leftRight, yaw, ref yawLeft);
        // On the first call native yaw already has this exact limit. Keep
        // the full angular error for its traverse sound threshold.
        if (first) x = yaw;
        float y = LimitAxis(current.upDown, pitch, ref pitchLeft);
        if (x == yaw && y == pitch) return default;
        if (x != yaw) target.leftRight = x;
        if (y != pitch) target.upDown = y;
        return new(target, yaw, pitch, x, y);
    }

    private static float LimitAxis(float current, float target, ref float remaining)
    {
        // FixOverRotation already rebased the native yaw pair before this call.
        float delta = target - current;
        float travel = Math.Min(Math.Abs(delta), remaining);
        remaining -= travel;
        return travel < Math.Abs(delta) ? current + MathF.CopySign(travel, delta) : target;
    }
}


[HarmonyPatch(typeof(Turret), nameof(Turret.GetTurretRotationSpeed))]
internal static class GroundTraverseSpeedPatch
{
    private static bool Prefix(Turret __instance, ref float __result)
    {
        if (!GroundTurretTraverse.TryRate(__instance.Pointer, out var rate)) return true;
        __result = rate.Yaw;
        return false;
    }
}

[HarmonyPatch(typeof(Turret), nameof(Turret.ManualRotate))]
internal static class GroundTraverseManualPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Turret __instance, ref float __1)
    {
        if (GroundTurretTraverse.TryRate(__instance.Pointer, out var rate))
            __1 = rate.ManualPitch(__1);
    }
}
