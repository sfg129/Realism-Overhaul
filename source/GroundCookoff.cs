using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Text.Json;
using UnityEngine;

namespace ERRFO;

// Explicit prefab identities. Resupply, alternative ammunition and captured
// weapons cannot grant or remove protection from a fuel-triggered cookoff.
internal static class ShermanFuelPolicy
{
    private static readonly HashSet<string> protectedModels = new(new[]
    {
        "M4A2 1944 Sherman", "M4A3 75 Sherman",
        "M4A3E2 Sherman", "M4A3E2 Sherman Winter",
        "M4A1 76w Sherman", "M4A2 76 (Sov) Sherman",
        "M4A2E8 (Sov) Sherman", "M4A2E8 Sherman", "M4A2E8 Sherman Winter",
        "M4A3 76 Sherman", "M4A3E2 76 Sherman"
    }.Select(GroundWeaponPolicy.Normalize), StringComparer.Ordinal);

    internal static bool Matches(string name) => protectedModels.Contains(GroundWeaponPolicy.Normalize(name));

    internal static bool Protected(Vehicle vehicle)
    {
        string id = vehicle.name_id;
        return Matches(string.IsNullOrEmpty(id) ? vehicle.gameObject.name : id);
    }
}

internal static class GroundCookoff
{
    private sealed record Rule(string Name, int Seat, string Axis, string Path, string Weapon);
    private sealed record Added(VehicleWithWheels Vehicle, GameObject Debris);
    private static readonly Dictionary<string, Rule> rules = new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr, Added> added = new();
    private static readonly HashSet<IntPtr> prepared = new(),boxed = new();
    internal static bool Ready { get; private set; }
    internal static void Initialize()
    {
        if (!Compatibility.HasHook(nameof(GroundCookoffFuelPatch))) throw new MissingMethodException("Fuel destruction hook unavailable");
        using var stream = typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GroundCookoffLayouts.json") ?? throw new FileNotFoundException("Cookoff layout catalog");
        foreach (var rule in JsonSerializer.Deserialize<Rule[]>(stream) ?? Array.Empty<Rule>()) rules[GroundWeaponPolicy.Normalize(rule.Name)] = rule;
        Ready = true;
        Compatibility.Report("GroundCookoff", "startup", "APPLIED", $"{rules.Count} exact missing-debris layouts;native detach/crew-damage sequence only;no extra occupant damage");
    }
    private static string PathFrom(Transform node, Transform root)
    {
        var names = new List<string>();
        for (var t = node; t != null && t.Pointer != root.Pointer; t = t.parent) names.Add(t.name);
        names.Reverse(); return string.Join("/", names);
    }
    internal static void Prepare(VehicleWithWheels vehicle)
    {
        if (!Ready || vehicle == null || NativeVehicleViews.Is<VehiclePlane>(vehicle) || !prepared.Add(vehicle.Pointer)) return;
        if (vehicle.loosePartsOnInternalExplosion?.Length > 0) return;
        string name = GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id) ? vehicle.gameObject.name : vehicle.name_id);
        if (!rules.TryGetValue(name, out var rule))
        { Compatibility.Report("GroundCookoff", name, "NATIVE_RETAINED", "no audited detachable node; native fuel destruction retained"); return; }
        try
        {
            if (vehicle.seats == null || rule.Seat < 0 || rule.Seat >= vehicle.seats.Length) throw new InvalidOperationException("Seat layout changed");
            var gun = vehicle.seats[rule.Seat]?.connectedTurret?.TryCast<TurretGun>();
            if (gun?.weapons == null || !gun.weapons.Any(w => w?.data?.name == rule.Weapon)) throw new InvalidOperationException("Main weapon layout changed");
            var axis = rule.Axis == "x" ? gun.xAxis : gun.yAxis;
            if (axis == null || axis.Pointer == vehicle.gameObject.Pointer || !axis.transform.IsChildOf(vehicle.transform)
                || PathFrom(axis.transform, vehicle.transform) != rule.Path) throw new InvalidOperationException("Detachable model path changed");
            if (axis.GetComponentsInChildren<WheelCollider>(true).Length != 0) throw new InvalidOperationException("Candidate contains chassis wheels");
            if (axis.GetComponentsInChildren<InternalVehiclePart>(true).Any(p => p.part is VehicleInternalPart.engine or VehicleInternalPart.fuelTank)) throw new InvalidOperationException("Candidate contains engine/fuel compartment");
            if (!Bounds(axis, out _)) throw new InvalidOperationException("No safe detached model bounds");
            vehicle.loosePartsOnInternalExplosion = new Il2CppReferenceArray<GameObject>(new[] { axis });
            added[vehicle.Pointer] = new Added(vehicle, axis);
            Compatibility.Report("GroundCookoff", name, "APPLIED", "native detachable=" + rule.Path + ";living armor/colliders retained");
        }
        catch (Exception error) { Compatibility.Report("GroundCookoff", name, "NATIVE_RETAINED", CompatibilityLedger.Describe(error) + ";native fuel destruction retained"); }
    }
    private static bool Bounds(GameObject obj, out Bounds result)
    {
        result = default; bool first = true;
        foreach (var renderer in obj.GetComponentsInChildren<Renderer>(true))
        {
            // Only solid model geometry contributes to the detached bounds.
            // Some builds strip TrailRenderer's native class; even TryCast to
            // that generated wrapper throws before testing the actual renderer.
            if (renderer == null || (renderer.TryCast<MeshRenderer>() == null && renderer.TryCast<SkinnedMeshRenderer>() == null)) continue;
            var b = renderer.bounds;
            if (!float.IsFinite(b.center.x) || !float.IsFinite(b.size.x) || b.size.sqrMagnitude < .0001f) continue;
            for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
            {
                Vector3 local = obj.transform.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(x, y, z)));
                if (first) { result = new Bounds(local, Vector3.zero); first = false; } else result.Encapsulate(local);
            }
        }
        var size = result.size;
        return !first && float.IsFinite(size.x) && float.IsFinite(size.y) && float.IsFinite(size.z)
            && size.x > .05f && size.y > .05f && size.z > .05f && size.x < 12 && size.y < 10 && size.z < 18;
    }
    internal static void BeforeFuelDestroyed(MovableVehicle vehicle)
    {
        if (!Ready || GroundMotion.Wheels(vehicle) is not { } wheels || NativeVehicleViews.Is<VehiclePlane>(wheels) || !vehicle.CanReceiveDamage) return;
        Prepare(wheels);
        if (added.TryGetValue(vehicle.Pointer, out var row) && boxed.Add(vehicle.Pointer))
        {
            try
            {
                if (row.Debris != null && Bounds(row.Debris, out var bounds))
                {
                    // Added only at destruction: no invisible hull/armor obstacle
                    // is introduced while the vehicle is still alive.
                    var body = new GameObject("ERRFO_DebrisCollision"); body.layer = 0;
                    body.transform.SetParent(row.Debris.transform, false);
                    var collider = body.AddComponent<BoxCollider>(); collider.center = bounds.center; collider.size = bounds.size; collider.isTrigger = false;
                }
            }
            catch (Exception error) { Compatibility.Error("GroundCookoff", "wreck-collider", error); }
        }
    }
    internal static void Forget(IntPtr pointer) { added.Remove(pointer); prepared.Remove(pointer); boxed.Remove(pointer); }
    internal static void Clear() { Ready = false; added.Clear(); prepared.Clear(); boxed.Clear(); rules.Clear(); }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.OnFuelTankDestroyed))]
internal static class GroundCookoffFuelPatch
{
    // DamageFuelTank and SetDamageFor already disabled the vehicle and started
    // the fuel VFX. An empty list bypasses only the native LoosePartsFX branch
    // (including its crew damage), leaving SetTracksMeshDestroyed intact.
    // Run before RoofM2FuelDestroyed so it also sees no impending detachment.
    [HarmonyPriority(Priority.First)]
    private static void Prefix(MovableVehicle __instance, out Il2CppReferenceArray<GameObject>? __state)
    {
        __state = null;
        try
        {
            if (ShermanFuelPolicy.Protected(__instance))
            {
                var parts = __instance.loosePartsOnInternalExplosion;
                if (parts is { Length: > 0 })
                {
                    __state = parts;
                    __instance.loosePartsOnInternalExplosion = new Il2CppReferenceArray<GameObject>(0);
                }
                return;
            }
            GroundCookoff.BeforeFuelDestroyed(__instance);
        }
        catch (Exception error) { Compatibility.Error("GroundCookoff", "prepare-explosion", error); }
    }

    private static void Finalizer(MovableVehicle __instance, Il2CppReferenceArray<GameObject>? __state)
    {
        if (__state != null && __instance != null)
            __instance.loosePartsOnInternalExplosion = __state;
    }
}
