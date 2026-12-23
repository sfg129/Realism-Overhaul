using HarmonyLib;
using Il2CppInterop.Runtime;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ERRFO;

// Fixed, development-generated suspension settings. No render mesh scanning,
// runtime fitting, extra contacts, frame loop or camera/stabilizer changes.
internal static class GroundRideBalance
{
    internal sealed record Support(string Path, float X, float Y, float Z, float Spring,
        float Damper, float Target, float Travel, float NextSpring, float NextDamper);
    internal sealed record Profile(string Unit, string Group, string Status, float Mass,
        float Before, float After, Support[] Wheels);
    [StructLayout(LayoutKind.Sequential)]
    internal struct JointSpring { public float Spring,Damper,Target; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GetSpring(IntPtr wheel, out JointSpring value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetSpring(IntPtr wheel, ref JointSpring value);
    private sealed record Saved(WheelCollider Wheel, JointSpring Original, JointSpring Applied);
    private static readonly Dictionary<IntPtr, Saved[]> entries = new();
    private static GetSpring? get;
    private static SetSpring? set;
    private static bool ready,unavailable;
    internal static void Initialize()
    {
        if (!Compatibility.HasHook(nameof(GroundRideBalanceStart)) || !Compatibility.HasHook(nameof(GroundRideBalanceDestroy)))
            throw new InvalidOperationException("Ground ride spawn/destroy hooks unavailable; native suspension retained");
        // Build the fixed catalog at plugin load, before a battle starts.
        int count = GroundRideProfileData.Profiles.Count;
        ready = true;
        Compatibility.Report("GroundRideBalance", "catalog", "READY", "profiles=" + count
            + ";tuned=" + GroundRideProfileData.Profiles.Values.Count(p => p.Status == "adjust")
            + ";native Stuart/Sherman/KV1 references;no per-frame simulation");
    }

    internal static void Apply(Vehicle vehicle)
    {
        if (!ready || unavailable || entries.ContainsKey(vehicle.Pointer)) return;
        string unit = GroundHandling.Unit(vehicle);
        if (!GroundRideProfileData.Profiles.TryGetValue(unit, out var profile)
            && !GroundRideProfileData.Profiles.TryGetValue(GroundWeaponPolicy.Normalize(vehicle.gameObject.name), out profile)) return;
        if (vehicle.TryCast<VehicleWithWheels>() == null || vehicle.TryCast<LandingCraft>() != null || vehicle.IsAirVehicle()) return;
        if (profile.Status != "adjust")
        {
            Compatibility.Report("GroundRideBalance", profile.Unit, "NATIVE_RETAINED", profile.Status + "; reference/near-reference suspension retained");
            return;
        }
        Saved[]? saved = null;
        int written = 0;
        try
        {
            var body = vehicle.GetRigidbody();
            if (body == null || !float.IsFinite(body.mass) || Math.Abs(body.mass - profile.Mass) > 1f)
                throw new InvalidDataException("Physical mass changed; native suspension retained");
            var all = vehicle.GetComponentsInChildren<WheelCollider>(true);
            if (all.Length != profile.Wheels.Length || all.Length is < 4 or > 24)
                throw new InvalidDataException("Suspension component count changed; native retained");
            get ??= IL2CPP.ResolveICall<GetSpring>("UnityEngine.WheelCollider::get_suspensionSpring_Injected");
            set ??= IL2CPP.ResolveICall<SetSpring>("UnityEngine.WheelCollider::set_suspensionSpring_Injected");
            if (get == null || set == null) { unavailable = true; throw new MissingMethodException("WheelCollider spring icalls unavailable"); }
            var used = new HashSet<IntPtr>(); saved = new Saved[all.Length];
            for (int i = 0; i < saved.Length; i++)
            {
                var spec = profile.Wheels[i];
                var node = Resolve(vehicle.transform, spec.Path);
                var wheel = node?.GetComponent<WheelCollider>();
                if (wheel == null || !used.Add(wheel.Pointer)) throw new InvalidDataException("Suspension path missing or repeated: " + spec.Path);
                var position = vehicle.transform.InverseTransformPoint(wheel.transform.position);
                if (Math.Abs(position.x - spec.X) > .025f || Math.Abs(position.y - spec.Y) > .025f
                    || Math.Abs(position.z - spec.Z) > .025f || Math.Abs(wheel.suspensionDistance - spec.Travel) > .001f)
                    throw new InvalidDataException("Suspension geometry changed: " + spec.Path);
                get(wheel.Pointer, out var original);
                if (!Same(original, new() { Spring = spec.Spring, Damper = spec.Damper, Target = spec.Target }))
                    throw new InvalidDataException("Native suspension parameters changed: " + spec.Path);
                var next = new JointSpring { Spring = spec.NextSpring, Damper = spec.NextDamper, Target = original.Target };
                if (!float.IsFinite(next.Spring) || !float.IsFinite(next.Damper) || next.Spring is < 3500 or > 180000 || next.Damper is < 500 or > 14000)
                    throw new InvalidDataException("Suspension setting outside audited range");
                saved[i] = new(wheel, original, next);
            }
            // No setting is written until every native support passes its guard.
            foreach (var item in saved)
            {
                var value = item.Applied; written++;
                set(item.Wheel.Pointer, ref value); get(item.Wheel.Pointer, out var actual);
                if (!Same(actual, value)) throw new InvalidOperationException("Suspension write/readback mismatch");
            }
            entries.Add(vehicle.Pointer, saved);
            Compatibility.Report("GroundRideBalance", profile.Unit, "APPLIED", FormattableString.Invariant(
                $"group={profile.Group};supports={saved.Length};estimatedResponse={profile.Before:F3}->{profile.After:F3};one-time;native mass/travel/COM/inertia retained"));
        }
        catch (Exception error)
        {
            if (saved != null && set != null)
                for (int i = 0; i < written; i++)
                    try { var value = saved[i].Original; set(saved[i].Wheel.Pointer, ref value); }
                    catch (Exception rollback) { Compatibility.Error("GroundRideBalance", "rollback", rollback); }
            Compatibility.Error("GroundRideBalance", profile.Unit, error);
        }
    }
    private static Transform? Resolve(Transform root, string path)
    {
        var current = root;
        foreach (string segment in path.Split('/'))
        {
            if (segment.Length == 0) continue;
            int hash = segment.LastIndexOf('#');
            if (hash < 0) { current = current.Find(segment); if (current == null) return null; continue; }
            if (!int.TryParse(segment.AsSpan(hash + 1), out int ordinal) || ordinal < 0) return null;
            string name = segment[..hash]; Transform? found = null;
            for (int i = 0; i < current.childCount; i++)
            { var child = current.GetChild(i); if (child.name == name && ordinal-- == 0) { found = child; break; } }
            if (found == null) return null;
            current = found;
        }
        return current;
    }
    private static bool Same(JointSpring a, JointSpring b) => Math.Abs(a.Spring - b.Spring) < 1f
        && Math.Abs(a.Damper - b.Damper) < 1f && Math.Abs(a.Target - b.Target) < .001f;
    internal static void Forget(Vehicle vehicle) => entries.Remove(vehicle.Pointer);
    internal static void Clear()
    {
        ready = false;
        if (get != null && set != null)
            foreach (var item in entries.Values.SelectMany(x => x))
                try
                {
                    if (item.Wheel == null) continue;
                    get(item.Wheel.Pointer, out var current);
                    if (!Same(current, item.Applied)) continue;
                    var value = item.Original; set(item.Wheel.Pointer, ref value);
                }
                catch (Exception e) { Compatibility.Error("GroundRideBalance", "restore", e); }
        entries.Clear(); get = null; set = null; unavailable = false;
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class GroundRideBalanceStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance) => GroundRideBalance.Apply(__instance);
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class GroundRideBalanceDestroy
{
    private static void Prefix(Vehicle __instance) => GroundRideBalance.Forget(__instance);
}
