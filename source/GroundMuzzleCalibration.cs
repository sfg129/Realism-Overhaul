using HarmonyLib;
using System.Text.Json;
using UnityEngine;
namespace ERRFO;

// Offline-calibrated barrel mouths. Keep the original Transform identity so
// native and mixed-belt cached firing arrays all see the same corrected point.
internal static class GroundMuzzleCalibration
{
    private sealed class Guard
    {
        public string path { get; set; } = "";
        public string mesh { get; set; } = "";
        public int count { get; set; }
        public bool skinned { get; set; }
        public float[] relative { get; set; } = Array.Empty<float>();
    }
    private sealed class Row
    {
        public string root { get; set; } = "";
        public string path { get; set; } = "";
        public float[] position { get; set; } = Array.Empty<float>();
        public float[] rotation { get; set; } = Array.Empty<float>();
        public float[] scale { get; set; } = Array.Empty<float>();
        public float[] delta { get; set; } = Array.Empty<float>();
        public Guard[] guards { get; set; } = Array.Empty<Guard>();
    }
    private sealed record Saved(Transform Muzzle, Vector3 Original, Vector3 Corrected);
    private static readonly Dictionary<string, Row[]> rules = new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr, Saved[]> applied = new();
    internal static void Initialize()
    {
        using var input = typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GroundMuzzleCalibration.json")
            ?? throw new InvalidDataException("Missing muzzle calibration");
        var rows = JsonSerializer.Deserialize<Row[]>(input) ?? throw new InvalidDataException("Empty muzzle calibration");
        foreach (var row in rows)
        {
            if (string.IsNullOrEmpty(row.root) || string.IsNullOrEmpty(row.path) || row.position.Length != 3
                || row.rotation.Length != 4 || row.scale.Length != 3 || row.delta.Length != 3 || row.guards.Length == 0
                || row.position.Concat(row.rotation).Concat(row.scale).Concat(row.delta).Any(x => !float.IsFinite(x))
                || V(row.delta).sqrMagnitude > 1 || row.guards.Any(g => g.relative.Length != 16 || g.count <= 0
                    || g.relative.Any(x => !float.IsFinite(x))))
                throw new InvalidDataException("Invalid muzzle calibration: " + row.root);
        }
        foreach (var group in rows.GroupBy(r => GroundWeaponPolicy.Normalize(r.root)))
        {
            var batch = group.ToArray();
            if (batch.Select(r => r.path).Distinct(StringComparer.Ordinal).Count() != batch.Length)
                throw new InvalidDataException("Duplicate muzzle calibration: " + group.Key);
            rules.Add(group.Key, batch);
        }
    }
    private static Vector3 V(float[] a) => new(a[0], a[1], a[2]);
    // Test quaternion distance directly. A float dot rounded just below 1
    // can otherwise reject a matching pose on the .05 degree boundary.
    private static bool Matches(Quaternion actual, float[] q)
    {
        float sign = actual.x*q[0] + actual.y*q[1] + actual.z*q[2] + actual.w*q[3] < 0 ? -1 : 1;
        float x = actual.x - sign*q[0], y = actual.y - sign*q[1];
        float z = actual.z - sign*q[2], w = actual.w - sign*q[3];
        return x*x + y*y + z*z + w*w <= 1.904e-7f;
    }
    private static Matrix4x4 Relative(Transform muzzle, Transform other)
    {
        // Both nodes are below this vehicle. Compose in local space instead of
        // subtracting two large world translations at distant map positions.
        var a = new Dictionary<IntPtr, Matrix4x4>(); var matrix = Matrix4x4.identity;
        for (Transform? t = muzzle; t != null; t = t.parent)
        {
            a.Add(t.Pointer, matrix);
            matrix = MotionFrameMath.Multiply(Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale), matrix);
        }
        matrix = Matrix4x4.identity;
        for (Transform? t = other; t != null; t = t.parent)
        {
            if (a.TryGetValue(t.Pointer, out var toMuzzle)) return MotionFrameMath.Multiply(toMuzzle.inverse, matrix);
            matrix = MotionFrameMath.Multiply(Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale), matrix);
        }
        throw new InvalidDataException("Muzzle source is outside its vehicle");
    }
    internal static void Apply(Vehicle vehicle)
    {
        if (rules.Count == 0 || vehicle == null || applied.ContainsKey(vehicle.Pointer)) return;
        string name = GroundArmorGeometry.LayoutRoot(vehicle);
        if (!rules.TryGetValue(GroundWeaponPolicy.Normalize(name), out var rows)) return;
        var root = vehicle.transform; var staged = new List<Saved>(rows.Length);
        foreach (var row in rows)
        {
            var muzzle = root.Find(row.path) ?? throw new InvalidDataException("Muzzle path changed: " + row.path);
            var q = row.rotation;
            if ((muzzle.localPosition - V(row.position)).sqrMagnitude > .00000025f
                || (muzzle.localScale - V(row.scale)).sqrMagnitude > .00000025f
                || !Matches(muzzle.localRotation, q))
                throw new InvalidDataException("Native muzzle pose changed: " + row.path);
            foreach (var guard in row.guards)
            {
                var source = root.Find(guard.path) ?? throw new InvalidDataException("Muzzle model path changed: " + guard.path);
                var mesh = guard.skinned ? source.GetComponent<SkinnedMeshRenderer>()?.sharedMesh
                                         : source.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || mesh.name != guard.mesh || mesh.vertexCount != guard.count)
                    throw new InvalidDataException("Muzzle model changed: " + guard.path);
                var relative = Relative(muzzle, source);
                for (int c = 0; c < 4; c++) for (int r = 0; r < 4; r++)
                    if (!float.IsFinite(relative.get_Item(r,c)) || Math.Abs(relative.get_Item(r,c) - guard.relative[r + c * 4]) > .0005f)
                        throw new InvalidDataException("Muzzle/model relation changed: " + guard.path);
            }
            staged.Add(new(muzzle, muzzle.localPosition, muzzle.localPosition + V(row.delta)));
        }
        // All guards pass before any native transform is changed. No raycast,
        // shape changes, shooter immunity or per-frame maintenance is added.
        try
        {
            foreach (var row in staged) row.Muzzle.localPosition = row.Corrected;
            applied.Add(vehicle.Pointer, staged.ToArray());
        }
        catch { foreach (var row in staged) row.Muzzle.localPosition = row.Original; throw; }
        Compatibility.Report("GroundMuzzleCalibration", name, "APPLIED", "audited barrel mouths=" + staged.Count + "; native and cached firing references retained");
    }
    internal static void Forget(IntPtr owner)
    {
        if (!applied.Remove(owner, out var rows)) return;
        foreach (var row in rows)
            if (row.Muzzle != null && (row.Muzzle.localPosition - row.Corrected).sqrMagnitude < .00000001f)
                row.Muzzle.localPosition = row.Original;
    }
    internal static void Clear()
    { foreach (var owner in applied.Keys.ToArray()) Forget(owner); rules.Clear(); }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class GroundMuzzleStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    { try { GroundMuzzleCalibration.Apply(__instance); } catch (Exception e) { Compatibility.Error("GroundMuzzleCalibration", "spawn", e); } }
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class GroundMuzzleDestroy
{
    private static void Prefix(Vehicle __instance) => GroundMuzzleCalibration.Forget(__instance.Pointer);
}
