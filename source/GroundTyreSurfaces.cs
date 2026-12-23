using System.Text.Json;
using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Cold, model-fitted tyre hit skins. Suspension WheelColliders and their
// native mass/contact simulation are deliberately not rebuilt here.
internal static class GroundTyreSurfaces
{
    private sealed class Guard {public string path{get;set;}="";public string mesh{get;set;}="";public int vertices{get;set;}}
    private sealed class Part
    {
        public string model{get;set;}="";public string owner{get;set;}="";public string wheel{get;set;}="";
        public string mode{get;set;}="";public string mesh{get;set;}="";public float[] center{get;set;}=Array.Empty<float>();
        public Guard[] guards{get;set;}=Array.Empty<Guard>();
    }
    private sealed class Layout {public string root{get;set;}="";public Part[] parts{get;set;}=Array.Empty<Part>();}
    private sealed class Shape {public float[][] v{get;set;}=Array.Empty<float[]>();public int[][] t{get;set;}=Array.Empty<int[]>();}
    private sealed class Data {public Layout[] models{get;set;}=Array.Empty<Layout>();public Dictionary<string,Shape> meshes{get;set;}=new();}
    private static Data? data;
    private static readonly HashSet<string> readRoots=new(StringComparer.Ordinal);
    private static Dictionary<string,Layout>? layouts;
    private static readonly Dictionary<string,Mesh> meshes=new();
    private static readonly HashSet<IntPtr> shared=new();
    private static readonly HashSet<string> warmed=new();
    private sealed record Lease(Collider[] Retired,MeshCollider[] Queries);
    private static readonly Dictionary<IntPtr,Lease> leases=new();
    private static Layout? Find(string root)
    {
        string key=GroundWeaponPolicy.Normalize(root);data??=new();layouts??=new(StringComparer.Ordinal);
        if(!readRoots.Contains(key))
        {
            var staged=new List<(Data Data,bool Extra)>();
            foreach(var source in new[]{"TyreSurfaceGeometry","GermanTyreSurfaceGeometry"})
            foreach(var chunk in VehicleGeometryStore.Read<Data>(source,key))
            {
                if(chunk.models.Length!=1||GroundWeaponPolicy.Normalize(chunk.models[0].root)!=key)throw new InvalidDataException("Per-vehicle running-gear scope");
                bool extra=source=="GermanTyreSurfaceGeometry";
                if(chunk.models.Any(l=>l.parts.Length is <2 or >16))throw new InvalidDataException("Tyre parts scope");
                if(extra&&chunk.models.Any(l=>!GermanArmorSurfaceScope.Contains(l.root)||l.parts.Any(p=>!chunk.meshes.ContainsKey(p.mesh)||p.guards.Length==0||p.mode is not("native" or "slot" or "proxy"))))throw new InvalidDataException("German tyre binding changed");
                staged.Add((chunk,extra));
            }
            if(staged.Sum(x=>x.Data.models.Length)>1)throw new InvalidDataException("Duplicate per-vehicle running gear");
            foreach(var entry in staged)
            {
                foreach(var layout in entry.Data.models){layouts.Add(key,layout);}
                foreach(var mesh in entry.Data.meshes)data.meshes.TryAdd(mesh.Key,mesh.Value);
            }
            readRoots.Add(key);
        }
        return layouts.GetValueOrDefault(key);
    }
    private static Mesh MeshFor(string key)
    {
        if(meshes.TryGetValue(key,out var cached)&&cached!=null)return cached;
        var row=data!.meshes[key];
        if(row.v.Length is <4 or >128||row.t.Length is <4 or >252)throw new InvalidDataException("Individual tyre budget");
        var mesh=new Mesh{name="ERRFO fitted tyre "+key,vertices=row.v.Select(p=>new Vector3(p[0],p[1],p[2])).ToArray(),triangles=row.t.SelectMany(f=>f).ToArray()};
        mesh.RecalculateBounds();RoofMeshCache.Keep(mesh);RoofMeshCache.Bake(mesh);meshes[key]=mesh;shared.Add(mesh.Pointer);return mesh;
    }
    internal static bool Shared(Mesh mesh)=>mesh!=null&&shared.Contains(mesh.Pointer);
    private static void GuardSource(Vehicle vehicle,Part row)
    {
        foreach(var guard in row.guards)
        {
            var mesh=GroundTrackGeometry.Resolve(vehicle.transform,guard.path)?.GetComponent<MeshFilter>()?.sharedMesh;
            if(mesh==null||mesh.name!=guard.mesh||mesh.vertexCount!=guard.vertices)throw new InvalidDataException("Tyre model changed: "+guard.path);
        }
    }
    internal static bool NeedsWarm(string root)=>Find(root)!=null&&!warmed.Contains(GroundWeaponPolicy.Normalize(root));
    internal static void Warm(string root)
    {
        if(Find(root)is not {} layout)return;
        foreach(var row in layout.parts)MeshFor(row.mesh);
        warmed.Add(GroundWeaponPolicy.Normalize(root));
    }
    internal static Mesh? ForSlot(Vehicle vehicle,GroundTireRepairs.Slot slot)
    {
        if(Find(GroundArmorGeometry.LayoutRoot(vehicle))is not {} layout)return null;
        var row=layout.parts.FirstOrDefault(p=>p.mode=="slot"&&p.model==slot.Model&&p.center.Length==3&&p.center.Zip(slot.Center,(a,b)=>Math.Abs(a-b)).All(d=>d<.00001f));
        if(row==null)return null;
        GuardSource(vehicle,row);return MeshFor(row.mesh);
    }
    internal static Mesh? ForProxy(Vehicle vehicle,WheelCollider wheel)
    {
        try{return ProxyCore(vehicle,wheel);}
        catch(Exception error){Compatibility.Error("TyreSurface",vehicle.gameObject.name+"/proxy-fallback",error);return null;}
    }
    private static Mesh? ProxyCore(Vehicle vehicle,WheelCollider wheel)
    {
        if(Find(GroundArmorGeometry.LayoutRoot(vehicle))is not {} layout)return null;
        foreach(var row in layout.parts)
        {
            if(row.mode!="proxy")continue;
            if(GroundTrackGeometry.Resolve(vehicle.transform,row.wheel)?.GetComponent<WheelCollider>()?.Pointer!=wheel.Pointer)continue;
            GuardSource(vehicle,row);return MeshFor(row.mesh);
        }
        return null;
    }
    internal static void ApplyNative(VehicleWithWheels vehicle)
    {
        try{ApplyNativeCore(vehicle);}
        catch(Exception error){Compatibility.Error("TyreSurface",vehicle.gameObject.name+"/native-retained",error);}
    }
    private static void ApplyNativeCore(VehicleWithWheels vehicle)
    {
        if(Find(GroundArmorGeometry.LayoutRoot(vehicle))is not {} layout)return;
        if(leases.TryGetValue(vehicle.Pointer,out var prior)&&prior.Queries.All(q=>q!=null&&q.sharedMesh!=null))
        {foreach(var c in prior.Retired)if(c!=null)c.enabled=false;return;}
        var prepared=new List<(VehicleDamageableWheelPart Part,Mesh Mesh,Collider[] Old)>();
        foreach(var row in layout.parts)
        {
            if(row.mode!="native")continue;
            GuardSource(vehicle,row);
            var part=GroundTrackGeometry.Resolve(vehicle.transform,row.owner)?.GetComponent<VehicleDamageableWheelPart>();
            if(part==null||(part.rootVeh!=null?part.rootVeh.Pointer:part.GetComponentInParent<Vehicle>()?.Pointer)!=vehicle.Pointer)
                throw new InvalidDataException("Native tyre owner changed: "+row.owner);
            if(GroundTireRepairs.Ignored(part))continue;
            var old=part.GetComponentsInChildren<Collider>(true).Where(c=>c.TryCast<WheelCollider>()==null&&c.GetComponentInParent<VehicleDamagablePart>()?.Pointer==part.Pointer&&!ArmorCollision.IsContactHull(c.transform)).ToArray();
            prepared.Add((part,MeshFor(row.mesh),old));
        }
        var made=new List<MeshCollider>();var retired=new List<(Collider Collider,bool Enabled)>();var contacts=new List<GameObject>();
        try
        {
            foreach(var row in prepared)
            {
                var query=RoofMeshCache.AddCollisionWithFilter(row.Part.gameObject,row.Mesh,null,row.Part.GetComponent<MeshFilter>());
                query.isTrigger=true;made.Add(query);
                foreach(var old in row.Old)
                {
                    if(old.enabled&&!old.isTrigger&&!ArmorCollision.IsQueryOnly(old))contacts.Add(ArmorCollision.CopyContact(old));
                    retired.Add((old,old.enabled));old.enabled=false;
                }
            }
            if(made.Count>0)leases[vehicle.Pointer]=new(retired.Select(r=>r.Collider).ToArray(),made.ToArray());
        }
        catch
        {
            foreach(var old in retired)if(old.Collider!=null)old.Collider.enabled=old.Enabled;
            foreach(var c in made)if(c!=null){c.enabled=false;UnityEngine.Object.Destroy(c);}
            foreach(var c in contacts)if(c!=null)UnityEngine.Object.Destroy(c);
            throw;
        }
    }
    internal static void Forget(Vehicle vehicle)=>leases.Remove(vehicle.Pointer);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundTyreSurfaceDestroy {private static void Prefix(Vehicle __instance)=>GroundTyreSurfaces.Forget(__instance);}
