using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// Repair missing running-gear hit volumes from the vehicle's own physics wheels
// and posed track meshes. Nothing is estimated from a shared world coordinate.
internal static class GroundGearProxies
{
    private static readonly Dictionary<IntPtr, List<Mesh>> meshes = new();
    private static readonly HashSet<IntPtr> prepared = new();
    internal static void Prepare(VehicleWithWheels vehicle)
    {
        if (!prepared.Add(vehicle.Pointer) || vehicle.TryCast<VehicleTank>() != null) return;
        GroundTireRepairs.Prepare(vehicle);
        GroundTyreSurfaces.ApplyNative(vehicle);
        string chassis = GroundWeaponPolicy.Normalize(vehicle.name_id);
        // This repair is limited to the audited armored cars and US armored
        // half-tracks. Unarmored trucks/tractors keep their native hit volumes.
        if (chassis is not "BA11" and not "BA20" and not "M15A1CGMC" and not "MK28E1CGMC"
            and not "SDKFZ250" and not "SDKFZ251" and not "SDKFZ2511939"
            && !chassis.StartsWith("M3HALFTRACK", StringComparison.Ordinal)
            && !chassis.StartsWith("M3A1HALFTRACK", StringComparison.Ordinal)
            && !chassis.StartsWith("M3AMBULANCEHALFTRACK", StringComparison.Ordinal)
            && !chassis.StartsWith("M4A1HALFTRACK", StringComparison.Ordinal)) return;
        // Test build: do not add either fitted or legacy boxed track parts.
        // Keep half-track bogies out of the independent pneumatic-tire repair.
        bool halfTrack = chassis is not "BA11" and not "BA20";
        int tiresAdded = 0;
        var wheels = new List<WheelCollider>();
        if (vehicle.leftTrack != null) wheels.AddRange(vehicle.leftTrack.Where(w => w != null));
        if (vehicle.rightTrack != null) wheels.AddRange(vehicle.rightTrack.Where(w => w != null));
        var nativeTires = vehicle.GetComponentsInChildren<VehicleDamageableWheelPart>(true).ToArray();
        foreach (var wheel in wheels)
        {
            if (nativeTires.Any(p => p.connectedWheel?.Pointer == wheel.Pointer)) continue;
            var updater = wheel.GetComponent<WheelColliderUpdater>();
            // Half-track bogies must not acquire independent pneumatic tires.
            if (halfTrack && (updater == null || Math.Abs(updater.steer_angle) < .001f)) continue;
            GameObject? go = null; Mesh? mesh = null;
            try
            {
                float radius = wheel.radius;
                if (!float.IsFinite(radius) || radius < .1f || radius > 1.8f) throw new InvalidOperationException("Unexpected tire radius");
                Transform parent = updater?.connectedBone ?? wheel.transform;
                go = Child(parent, "ERRFO_TireDamage_" + wheel.name, vehicle.gameObject.layer);
                float width = Width(wheel, updater);
                mesh = GroundTyreSurfaces.ForProxy(vehicle,wheel)??Cylinder(go.transform, wheel, radius, width);
                IsolateNewQuery(go,vehicle);
                var collider = go.AddComponent<MeshCollider>(); collider.sharedMesh = mesh; collider.convex = true; collider.isTrigger = true;
                ArmorCollision.QueryOnly(collider);
                var part = go.AddComponent<VehicleDamageableWheelPart>(); Fields(part, vehicle, 1);
                part.connectedWheel = wheel; part.originalWheelRadius = radius; part.wheel_model_destroyed = false;
                go.SetActive(true);
                if (!Registered(vehicle, part)) part.Initialize();
                if (!Registered(vehicle, part)) vehicle.RegisterDamageablePart(part);
                if (!meshes.TryGetValue(vehicle.Pointer, out var owned)) meshes[vehicle.Pointer] = owned = new();
                owned.Add(mesh); mesh = null; tiresAdded++;
            }
            catch (Exception error) { RemoveFailed(vehicle, go); Compatibility.Error("GroundGearProxy", vehicle.name_id + "/tire", error); }
            finally { if (mesh != null&&!GroundTyreSurfaces.Shared(mesh)) UnityEngine.Object.Destroy(mesh); }
        }
        if (tiresAdded > 0) Compatibility.Report("GroundGearProxy", vehicle.name_id, "APPLIED", $"added tires={tiresAdded}/1mm;added tracks=0 (performance test);native feeds and hull armor retained");
    }
    internal static GameObject Child(Transform parent, string name, int layer)
    {
        var go = new GameObject(name); go.SetActive(false); go.layer = layer;
        go.transform.SetParent(parent, false); return go;
    }
    // Only for fresh, inactive, private leaves. A rotating mesh on a dynamic
    // compound body can rebuild the chassis mass frame even when contact
    // filters exclude all layers. Never move native parts or WheelColliders.
    internal static void IsolateNewQuery(GameObject leaf,Vehicle vehicle)
    {
        if(leaf.activeSelf||leaf.transform.childCount!=0||leaf.GetComponent<Collider>()!=null||
            leaf.GetComponent<Rigidbody>()!=null)return;
        var parent=leaf.transform.parent;
        if(parent==null||parent.GetComponentInParent<Rigidbody>() is not {} host||host==null||
            host.isKinematic||vehicle.GetRigidbody() is not {} chassis||chassis==null||host.Pointer!=chassis.Pointer)return;
        // The root stays attached to the exact visual bone. Its implicit
        // physics transform sync therefore follows suspension and steering.
        var body=leaf.AddComponent<Rigidbody>();
        body.isKinematic=true;body.useGravity=false;
        body.interpolation=RigidbodyInterpolation.None;
        body.detectCollisions=true;
    }
    internal static void Fields(VehicleDamagablePart part, Vehicle vehicle, float armor)
    {
        part.rootVeh = vehicle; part.armorThickness = part.TryCast<VehicleDamageableWheelPart>() is not null ? 1f : armor; part.considerAngledArmor = false; part.canRicochet = false;
        part.impactType = (ImpactType)4; part.damagePlayerOnCollision = false; part.damageHullOnGettingRammed = false;
    }
    internal static bool Registered(Vehicle vehicle, VehicleDamagablePart part)
    {
        if (vehicle.damageableParts != null) for (int i = 0; i < vehicle.damageableParts.Count; i++)
            if (vehicle.damageableParts[i]?.Pointer == part.Pointer) return true;
        return false;
    }
    private static float Width(WheelCollider wheel, WheelColliderUpdater? updater)
    {
        float min = float.PositiveInfinity,max = float.NegativeInfinity;
        if (updater?.wheelsTransform != null) foreach (var transform in updater.wheelsTransform)
            if (transform != null) foreach (var renderer in transform.GetComponentsInChildren<Renderer>(true))
            {
                var bounds = renderer.bounds;
                for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                {
                    var p = wheel.transform.InverseTransformPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z)));
                    min = Math.Min(min, p.x); max = Math.Max(max, p.x);
                }
            }
        return float.IsFinite(min) && float.IsFinite(max) ? Math.Clamp(max - min, .16f, 1.2f) : .35f;
    }
    private static Mesh Cylinder(Transform target, WheelCollider wheel, float radius, float width)
    {
        return Cylinder(target, wheel.transform.TransformPoint(wheel.center), wheel.transform.right, wheel.transform.up, wheel.transform.forward, radius, width);
    }
    internal static Mesh Cylinder(Transform target, Vector3 center, Vector3 right, Vector3 up, Vector3 forward, float radius, float width)
    {
        const int sides = 16; var vertices = new Vector3[sides * 2 + 2]; var triangles = new int[sides * 12];
        for (int end = 0; end < 2; end++)
        {
            Vector3 c = center + right * ((end == 0 ? -1 : 1) * width * .5f);
            vertices[sides * 2 + end] = target.InverseTransformPoint(c);
            for (int i = 0; i < sides; i++)
            {
                float angle = i * MathF.PI * 2 / sides;
                vertices[end * sides + i] = target.InverseTransformPoint(c + radius * (up * MathF.Cos(angle) + forward * MathF.Sin(angle)));
            }
        }
        int p = 0;
        void Tri(int a, int b, int c) { triangles[p++] = a; triangles[p++] = b; triangles[p++] = c; }
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            Tri(i, next, sides + i); Tri(next, sides + next, sides + i);
            Tri(sides * 2, next, i); Tri(sides * 2 + 1, sides + i, sides + next);
        }
        var mesh = new Mesh { name = "ERRFO_TireHitVolume" };
        mesh.vertices = new Il2CppStructArray<Vector3>(vertices); mesh.triangles = new Il2CppStructArray<int>(triangles);
        mesh.RecalculateBounds(); return mesh;
    }
    private static void RemoveFailed(Vehicle vehicle, GameObject? go)
    {
        if (go == null) return;
        go.SetActive(false);
        foreach (var part in go.GetComponents<VehicleDamagablePart>()) vehicle.damageableParts?.Remove(part);
        UnityEngine.Object.Destroy(go);
    }
    internal static void Forget(IntPtr pointer)
    {
        GroundTireRepairs.Forget(pointer);
        prepared.Remove(pointer);
        if (meshes.Remove(pointer, out var owned)) foreach (var mesh in owned) if (mesh != null&&!GroundTyreSurfaces.Shared(mesh)) UnityEngine.Object.Destroy(mesh);
    }
    internal static void Clear() { GroundTireRepairs.Clear(); foreach (var pointer in meshes.Keys.ToArray()) Forget(pointer); prepared.Clear(); }
}
