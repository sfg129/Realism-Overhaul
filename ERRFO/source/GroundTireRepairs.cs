using System.Text.Json;
using UnityEngine;

namespace ERRFO;

// Visual wheel stations and physical suspension supports are not interchangeable.
// Several six-wheel models have four supports; keep those physics arrays intact.
internal static class GroundTireRepairs
{
    internal sealed record Slot(string Model, string Wheel, float[] Center, float[] RootCenter,
        float Radius, float Width, float Armor, int Side);
    internal sealed record Layout(string Name, int PhysicsCount, string[] OldParts, Slot[] Slots);
    private sealed class Lease
    {
        internal readonly VehicleWithWheels Vehicle;
        internal readonly List<(VehicleDamageableWheelPart Part, Slot Slot, Mesh Mesh)> Added = new();
        internal readonly List<(Collider Collider, bool Enabled)> Disabled = new();
        internal readonly List<GameObject> ContactHulls = new();
        internal readonly List<VehicleDamageableWheelPart> Old = new();
        internal Lease(VehicleWithWheels vehicle) { Vehicle=vehicle; }
    }
    private static readonly Dictionary<string,Layout> layouts = new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,Lease> leases = new();
    private static readonly Dictionary<IntPtr,Slot> slots = new();
    private static readonly HashSet<IntPtr> ignored = new();
    private static bool loaded;
    internal static bool Ignored(VehicleDamagablePart part) => ignored.Contains(part.Pointer);
    internal static Slot? GetSlot(VehicleDamagablePart part) => slots.TryGetValue(part.Pointer,out var slot)?slot:null;
    private static Vector3 V(float[] value) => new(value[0],value[1],value[2]);
    internal static void Prepare(VehicleWithWheels vehicle)
    {
        Lease? lease=null;
        try
        {
            if(!loaded)
            {
                using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GroundTireLayouts.json")
                    ?? throw new FileNotFoundException("Audited wheel geometry catalog");
                foreach(var row in JsonSerializer.Deserialize<Layout[]>(stream)??Array.Empty<Layout>())
                    layouts[GroundWeaponPolicy.Normalize(row.Name)]=row;
                loaded=true;
            }
            string name=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id)?vehicle.gameObject.name:vehicle.name_id);
            if(leases.ContainsKey(vehicle.Pointer)||!layouts.TryGetValue(name,out var layout))return;
            var wheels=new List<WheelCollider>();
            if(vehicle.leftTrack!=null)wheels.AddRange(vehicle.leftTrack.Where(w=>w!=null));
            if(vehicle.rightTrack!=null)wheels.AddRange(vehicle.rightTrack.Where(w=>w!=null));
            var old=vehicle.GetComponentsInChildren<VehicleDamageableWheelPart>(true).ToArray();
            if(wheels.Select(w=>w.Pointer).Distinct().Count()!=layout.PhysicsCount||old.Length!=layout.OldParts.Length)
                throw new InvalidOperationException("Wheel/part count changed; native geometry retained");
            var prepared=new List<(Slot Slot,Transform Model,WheelCollider Wheel)>();
            var expected=new HashSet<IntPtr>();
            foreach(string path in layout.OldParts)
            {
                var part=vehicle.transform.Find(path)?.GetComponent<VehicleDamageableWheelPart>();
                if(part==null)throw new InvalidOperationException("Missing native tire: "+path);
                expected.Add(part.Pointer);
            }
            if(old.Any(p=>!expected.Contains(p.Pointer)))throw new InvalidOperationException("Unexpected native tire mapping");
            foreach(var slot in layout.Slots)
            {
                var model=vehicle.transform.Find(slot.Model);
                var wheel=vehicle.transform.Find(slot.Wheel)?.GetComponent<WheelCollider>();
                if(model==null||wheel==null||!wheels.Any(w=>w.Pointer==wheel.Pointer))
                    throw new InvalidOperationException("Missing wheel/model: "+slot.Model+" / "+slot.Wheel);
                // Fail locally if a game update moved the mesh relative to the chassis.
                var center=vehicle.transform.InverseTransformPoint(model.TransformPoint(V(slot.Center)));
                if((center-V(slot.RootCenter)).sqrMagnitude>.04f||!float.IsFinite(slot.Radius)
                    ||slot.Radius<.1f||slot.Radius>1.8f||slot.Width<.08f||slot.Width>1.3f)
                    throw new InvalidOperationException("Wheel geometry changed: "+slot.Model);
                prepared.Add((slot,model,wheel));
            }
            lease=new(vehicle);
            foreach(var row in prepared)
            {
                var go=GroundGearProxies.Child(row.Model,"ERRFO_IndependentTire_"+lease.Added.Count,vehicle.gameObject.layer);
                Mesh? mesh=null;
                try
                {
                    mesh=GroundTyreSurfaces.ForSlot(vehicle,row.Slot)??GroundGearProxies.Cylinder(go.transform,row.Model.TransformPoint(V(row.Slot.Center)),
                        vehicle.transform.right,vehicle.transform.up,vehicle.transform.forward,row.Slot.Radius,row.Slot.Width);
                    GroundGearProxies.IsolateNewQuery(go,vehicle);
                    var hit=go.AddComponent<MeshCollider>();hit.sharedMesh=mesh;hit.convex=true;hit.isTrigger=true;
                    ArmorCollision.QueryOnly(hit);
                    var part=go.AddComponent<VehicleDamageableWheelPart>();GroundGearProxies.Fields(part,vehicle,row.Slot.Armor);
                    part.connectedWheel=row.Wheel;part.originalWheelRadius=row.Wheel.radius;part.wheel_model_destroyed=false;
                    slots.Add(part.Pointer,row.Slot);lease.Added.Add((part,row.Slot,mesh));mesh=null;
                }
                catch {if(mesh!=null&&!GroundTyreSurfaces.Shared(mesh))UnityEngine.Object.Destroy(mesh);UnityEngine.Object.Destroy(go);throw;}
            }
            // All geometry is ready before retiring the merged or wrongly linked hit parts.
            foreach(var part in old)
            {
                lease.Old.Add(part);ignored.Add(part.Pointer);
                foreach(var hit in part.GetComponentsInChildren<Collider>(true))
                {
                    if(hit.TryCast<WheelCollider>()!=null)continue;
                    VehicleDamagablePart? owner=null;
                    for(var node=hit.transform;node!=null;node=node.parent)
                        if((owner=node.GetComponent<VehicleDamagablePart>())!=null)break;
                    if(owner?.Pointer!=part.Pointer)continue;
                    if(hit.enabled&&!hit.isTrigger&&!ArmorCollision.IsQueryOnly(hit))
                        lease.ContactHulls.Add(ArmorCollision.CopyContact(hit));
                    lease.Disabled.Add((hit,hit.enabled));hit.enabled=false;
                }
                vehicle.damageableParts?.Remove(part);
            }
            leases.Add(vehicle.Pointer,lease);
            foreach(var row in lease.Added)
            {
                row.Part.gameObject.SetActive(true);
                if(!GroundGearProxies.Registered(vehicle,row.Part))row.Part.Initialize();
                if(!GroundGearProxies.Registered(vehicle,row.Part))vehicle.RegisterDamageablePart(row.Part);
            }
            Compatibility.Report("GroundTireCoverage",vehicle.name_id,"APPLIED",
                $"nativeParts={old.Length};independentTires={lease.Added.Count};physicsSupports={layout.PhysicsCount};model-derived geometry;physics arrays retained");
        }
        catch(Exception error)
        {
            if(lease!=null){leases.Remove(vehicle.Pointer);Release(lease,true);}
            Compatibility.Error("GroundTireCoverage",vehicle.name_id+"/native-retained",error);
        }
    }
    // Native flat-wheel coroutine changes a suspension support's radius. Two
    // logical tires sharing it must not race independent flatten/repair coroutines.
    internal static bool HandleVisual(VehicleDamagablePart part,bool broken)
    {
        if(ignored.Contains(part.Pointer))return true;
        if(!slots.ContainsKey(part.Pointer)||part.TryCast<VehicleDamageableWheelPart>() is not {} tire)return false;
        var vehicle=tire.rootVeh;
        if(vehicle==null||!leases.TryGetValue(vehicle.Pointer,out var lease))return false;
        var same=lease.Added.Where(r=>r.Part.connectedWheel?.Pointer==tire.connectedWheel?.Pointer).ToArray();
        if(same.Length<2)return false;
        tire.wheel_model_destroyed=broken;
        int flat=same.Count(r=>r.Part.wheel_model_destroyed);
        // Native fully flat radius is 63%; use the shared support's mean state.
        if(tire.connectedWheel!=null)tire.connectedWheel.radius=tire.originalWheelRadius*(1-.37f*flat/same.Length);
        return true;
    }
    private static void Release(Lease lease,bool restore)
    {
        foreach(var row in lease.Added)
        {
            slots.Remove(row.Part!.Pointer);
            if(row.Part!=null)
            {
                if(row.Part.connectedWheel!=null)row.Part.connectedWheel.radius=row.Part.originalWheelRadius;
                row.Part.gameObject.SetActive(false);if(lease.Vehicle!=null)lease.Vehicle.damageableParts?.Remove(row.Part);
                UnityEngine.Object.Destroy(row.Part.gameObject);
            }
            if(row.Mesh!=null&&!GroundTyreSurfaces.Shared(row.Mesh))UnityEngine.Object.Destroy(row.Mesh);
        }
        foreach(var hull in lease.ContactHulls)
            if(hull!=null){hull.SetActive(false);UnityEngine.Object.Destroy(hull);}
        foreach(var row in lease.Disabled)if(restore&&row.Collider!=null)row.Collider.enabled=row.Enabled;
        foreach(var part in lease.Old)
        {
            ignored.Remove(part.Pointer);
            if(restore&&part!=null&&lease.Vehicle!=null&&!GroundGearProxies.Registered(lease.Vehicle,part))lease.Vehicle.RegisterDamageablePart(part);
        }
    }
    internal static void Forget(IntPtr pointer) {if(leases.Remove(pointer,out var lease))Release(lease,false);}
    internal static void Clear() {foreach(var lease in leases.Values.ToArray())Release(lease,true);leases.Clear();}
}
