using System.Text.Json;
using UnityEngine;

namespace ERRFO;

// Fixed low-poly surfaces baked in development. Concave skirt rings must stay
// separate plates: convex cooking would bridge the open space above the turret.
internal static class FittedDebrisGeometry
{
    internal sealed class Guard
    {
        public string path{get;set;}="";public string name{get;set;}="";public int count{get;set;}
    }
    internal sealed class Native
    {
        public string path{get;set;}="";public string kind{get;set;}="";public string name{get;set;}="";
        public int count{get;set;}public float[] center{get;set;}=Array.Empty<float>();public float[] size{get;set;}=Array.Empty<float>();
        internal bool Matches(Collider collider)
        {
            if(kind=="mesh")return collider.TryCast<MeshCollider>()?.sharedMesh is {} m&&m.name==name&&m.vertexCount==count;
            return kind=="box"&&center.Length==3&&size.Length==3&&collider.TryCast<BoxCollider>() is {} b
                &&(b.center-new Vector3(center[0],center[1],center[2])).sqrMagnitude<1e-6f
                &&(b.size-new Vector3(size[0],size[1],size[2])).sqrMagnitude<1e-6f;
        }
    }
    internal sealed class Group
    {
        public string label{get;set;}="";public string path{get;set;}="";public string mesh{get;set;}="";
        public Guard guard{get;set;}=new();public Native[] replace{get;set;}=Array.Empty<Native>();
        public string[] skipMarkers{get;set;}=Array.Empty<string>();
    }
    private sealed class Piece {public float[][] v{get;set;}=Array.Empty<float[]>();public int[][] t{get;set;}=Array.Empty<int[]>();}
    private sealed class Data
    {
        public Dictionary<string,Group[]> models{get;set;}=new();public Dictionary<string,Piece> meshes{get;set;}=new();
    }
    private static Data? data;
    private static readonly Dictionary<string,Mesh> meshes=new(StringComparer.Ordinal);
    private static Data Load()
    {
        if(data!=null)return data;
        using var reader=RoofMeshCache.Open("ERRFO.FittedDebrisGeometry");
        return data=JsonSerializer.Deserialize<Data>(reader.BaseStream)??throw new InvalidDataException("Missing fitted debris layout");
    }
    internal static Group[] Groups(string root)=>Load().models.GetValueOrDefault(root)??Array.Empty<Group>();
    internal static Mesh Geometry(string key)
    {
        if(meshes.TryGetValue(key,out var cached)&&cached!=null)return cached;
        var p=Load().meshes[key];
        if(p.v.Length is <3 or >2200||p.t.Length is <2 or >4000)throw new InvalidDataException("Fitted debris mesh budget: "+key);
        var mesh=new Mesh{name="ERRFO fitted debris "+key,vertices=p.v.Select(v=>new Vector3(v[0],v[1],v[2])).ToArray(),triangles=p.t.SelectMany(t=>t).ToArray()};
        mesh.RecalculateBounds();RoofMeshCache.TriangleMesh(mesh);meshes[key]=mesh;return mesh;
    }
    internal static void Warm(string root){foreach(var row in Groups(root))Geometry(row.mesh);}
    internal static bool Compatible(Vehicle vehicle,Group group)
    {
        var guard=group.guard;var mesh=vehicle.transform.Find(guard.path)?.GetComponent<MeshFilter>()?.sharedMesh;
        if(mesh==null)return false;
        if(mesh.name==guard.name&&mesh.vertexCount==guard.count)return true;
        // The opening hatch legitimately replaces the render mesh after spawn.
        var variant=GermanRoofVariants.For(vehicle);
        return variant!=null&&variant.near.path==guard.path&&mesh.name==variant.resource+" open";
    }
}

internal sealed partial class VehicleDebrisSurfaces
{
    private readonly HashSet<string> fittedDebrisMarkers=new(StringComparer.Ordinal);
    private bool FittedDebrisMarker(Transform marker)
    {
        foreach(string prefix in fittedDebrisMarkers)
            if(marker.name.StartsWith(GroundArmorGeometry.Prefix+prefix,StringComparison.Ordinal)
                ||marker.name.StartsWith(GroundArmorGeometry.LayerPrefix+prefix,StringComparison.Ordinal))return true;
        return false;
    }
    private void FittedPanzerAndSkirts(Vehicle vehicle)
    {
        string id=GermanRoofVariants.For(vehicle)?.root??VehicleRoofDetails.Id(vehicle.transform);
        var groups=FittedDebrisGeometry.Groups(id);
        if(groups.Length==0)return;
        bool armorApplied=GroundArmorGeometry.HasApplied(vehicle);
        foreach(var group in groups)
        {
            // Older independent skirt layouts have no whole-hull preflight
            // marker. Their own visual guard is sufficient; never withdraw a
            // main turret/hull contact shell after a failed main armor repair.
            if(!armorApplied&&!group.label.StartsWith("separate skirt ",StringComparison.Ordinal))continue;
            if(!FittedDebrisGeometry.Compatible(vehicle,group))
            {Compatibility.Report("FittedDebris",id+"/"+group.label,"MODEL_CHANGED","original contacts retained");continue;}
            var frame=vehicle.transform.Find(group.path);
            if(frame==null)continue;
            var contacts=new List<Collider>();
            foreach(var guard in group.replace)
            {
                var source=vehicle.transform.Find(guard.path);if(source==null)continue;
                foreach(var collider in DebrisContactExclusions.Shapes<Collider>(source))
                    if(guard.Matches(collider)&&!contacts.Any(c=>c.Pointer==collider.Pointer))contacts.Add(collider);
            }
            // Build the exact replacement before excluding a preserved native
            // shape. Driving/crew/projectile filters on that shape stay intact.
            var obj=CreateSurface(frame,Vector3.zero,Quaternion.identity);obj.name="ERRFO fitted debris "+group.label;
            try
            {
                var collider=obj.AddComponent<MeshCollider>();collider.enabled=false;
                // Establish the separate kinematic actor before binding a
                // concave mesh; never attach it to the driving rigidbody.
                VehicleMotionFrames.AttachSupport(collider);
                RoofMeshCache.Bind(collider,FittedDebrisGeometry.Geometry(group.mesh));
                EnableSurface(collider);Supports.Add(collider);fittedMeshes++;
                foreach(var original in contacts)
                    if(!Replaced.Any(c=>c.Pointer==original.Pointer))Replaced.Add(original);
                foreach(string marker in group.skipMarkers)fittedDebrisMarkers.Add(marker);
                Plugin.Logger.LogInfo($"FITTED DEBRIS: vehicle={id}; part={group.label}; frame={group.path}; legacyContacts={contacts.Count}; triangleSurface=true; drivingUnchanged=true");
            }
            catch{DestroySupportObject(obj);throw;}
        }
        // These follow the actual opened/closed lid and cupola sources. The
        // broad native turret shell is excluded only for casings and links.
        if(armorApplied&&(id.StartsWith("Panzer iii",StringComparison.OrdinalIgnoreCase)||id.StartsWith("Panzer iv",StringComparison.OrdinalIgnoreCase)))
            foreach(var marker in vehicle.transform.GetComponentsInChildren<Transform>(true))
                if(marker.name.StartsWith(GroundArmorGeometry.Prefix,StringComparison.Ordinal)
                    &&marker.name.Contains("cupola",StringComparison.OrdinalIgnoreCase))AddArmorSupport(marker);
    }
}
