using Corvostudio.Weapons;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// A triangle mesh has its own cooked spatial index. Share one kinematic query
// frame per rigid motion group; retain each damage owner, plate and triangle.
// No convex hull is taken across separate plates or across an opening.
internal static class GroundArmorQueryBatch
{
    internal const string RootName="ERRFO indexed armor queries";
    private static readonly Dictionary<string,Mesh> meshes=new(StringComparer.Ordinal);
    private static readonly HashSet<string> modelRoots=new(StringComparer.Ordinal);
    internal sealed record BoundsEntry(Vehicle Vehicle,Transform Transform,Bounds[] Pieces,(float[][] V,int[][] T)[] Geometry) {internal string? TemplatePath;}
    private sealed record Definition(Mesh Mesh,Bounds[] Pieces,(float[][] V,int[][] T)[] Geometry)
    {internal (float[][] V,int[][] T)[]? QueryGeometry;internal Mesh[]? Supports;internal bool Surface;}
    private static readonly Dictionary<IntPtr,Definition> pieceBounds=new();
    private static readonly Dictionary<IntPtr,BoundsEntry> colliderBounds=new();
    private static readonly Dictionary<IntPtr,List<IntPtr>> boundOwners=new();
    internal static bool Ready{get;private set;}
    
    internal static void Initialize()
    {
        VehicleMotionFrames.Initialize();
        GroundArmorQueryBatchPreview.Initialize();
        ArmorSyncQueries.Initialize();
        foreach(var hook in new[]{nameof(GroundArmorQueryBatchMove),nameof(GroundArmorQueryBatchPhysics),
            nameof(GroundArmorQueryBatchRay),nameof(GroundArmorQueryBatchPreview),nameof(GroundArmorQueryBatchClosestBounds),
            nameof(GroundArmorQueryBatchReuse),nameof(GroundArmorQueryBatchDestroy)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException(hook);
        Ready=true;
        Compatibility.Report("GroundArmorQueryBatch","rebuilt ground armor","READY",
            "same-owner triangle-mesh index; independent query frames; native contacts, damage rules and piece-wise blast bounds retained");
    }
    internal static bool Target(string name)
    {
        int split=name.IndexOf('/');
        if(split>=0)
        {
            if(name.AsSpan(split+1).StartsWith("legacy",StringComparison.OrdinalIgnoreCase))return false;
            name=name[..split];
        }
        return !string.IsNullOrWhiteSpace(name);
    }
    internal static bool CanIndex((float[][] V,int[][] T)[] pieces)
    {
        // PhysX normally cooks each input as a convex hull. A triangle index
        // is equivalent only if those faces already form the outward hull.
        // Keep the original convex cooking for concave or miswound inputs.
        foreach(var piece in pieces)
        {
            bool face=false;
            var edges=new Dictionary<(int,int),(int Count,int Winding)>();
            foreach(var t in piece.T)
            {
                for(int i=0;i<3;i++)
                {
                    int x=t[i],y=t[(i+1)%3];var key=(Math.Min(x,y),Math.Max(x,y));
                    edges.TryGetValue(key,out var edge);edges[key]=(edge.Count+1,edge.Winding+(x<y?1:-1));
                }
                var a=new Vector3(piece.V[t[0]][0],piece.V[t[0]][1],piece.V[t[0]][2]);
                var b=new Vector3(piece.V[t[1]][0],piece.V[t[1]][1],piece.V[t[1]][2]);
                var c=new Vector3(piece.V[t[2]][0],piece.V[t[2]][1],piece.V[t[2]][2]);
                var n=Vector3.Cross(b-a,c-a);float length=n.magnitude;
                if(length<1e-10f)continue;
                face=true;
                foreach(var v in piece.V)
                    if(Vector3.Dot(n,new Vector3(v[0],v[1],v[2])-a)>length*.0000001f)return false;
            }
            if(!face||edges.Values.Any(e=>e.Count!=2||e.Winding!=0))return false;
        }
        return true;
    }
    internal static Mesh Mesh(string name,(float[][] V,int[][] T)[] pieces)
    {
        int split=name.IndexOf('/');
        modelRoots.Add(GroundWeaponPolicy.Normalize(split<0?name:name[..split]));
        if(meshes.TryGetValue(name,out var previous)&&previous!=null)
        {RoofMeshCache.TriangleMesh(previous);return previous;}
        var geometry=GroundArmorQueryGeometry.Geometry(name,pieces);
        int vertexCount=0,indexCount=0;
        foreach(var p in geometry){vertexCount+=p.V.Length;indexCount+=p.T.Length*3;}
        if(pieces.Length is <2 or >9||vertexCount is <8 or >1100||indexCount>6500)
            throw new InvalidDataException("Indexed armor mesh budget: "+name);
        var vertices=new Vector3[vertexCount];var indices=new int[indexCount];var bounds=new Bounds[pieces.Length];int at=0,ix=0,piece=0;
        foreach(var p in geometry)
        {
            int start=at;
            foreach(var v in p.V)vertices[at++]=new(v[0],v[1],v[2]);
            foreach(var t in p.T){indices[ix++]=start+t[0];indices[ix++]=start+t[1];indices[ix++]=start+t[2];}
            var original=pieces[piece].V;
            var box=new Bounds(new Vector3(original[0][0],original[0][1],original[0][2]),Vector3.zero);
            for(int i=1;i<original.Length;i++)box.Encapsulate(new Vector3(original[i][0],original[i][1],original[i][2]));
            bounds[piece++]=box;
        }
        var mesh=new Mesh{name="ERRFO indexed armor "+name,vertices=vertices,triangles=indices};
        mesh.RecalculateBounds();RoofMeshCache.TriangleMesh(mesh);meshes[name]=mesh;
        pieceBounds[mesh.Pointer]=new(mesh,bounds,pieces){QueryGeometry=geometry};return mesh;
    }
    // Open sheets must never pass through convex cooking, including their
    // debris copies: a convex hull would silently seal the original openings.
    internal static Mesh SurfaceMesh(string name,string key,float[][] v,int[][] t)
    {
        int split=name.IndexOf('/');
        modelRoots.Add(GroundWeaponPolicy.Normalize(split<0?name:name[..split]));
        string cacheKey="surface/"+ArmorGeometryIdentity.Key(key,v,t);
        if(meshes.TryGetValue(cacheKey,out var previous)&&previous!=null)return previous;
        if(v.Length is <3 or >1100||t.Length is <1 or >2166||v.Any(p=>p.Length!=3)||
            t.Any(f=>f.Length!=3||f.Any(i=>i<0||i>=v.Length)))
            throw new InvalidDataException("Surface armor mesh budget: "+name);
        var mesh=new Mesh{name="ERRFO surface armor "+name,
            vertices=v.Select(p=>new Vector3(p[0],p[1],p[2])).ToArray(),triangles=t.SelectMany(f=>f).ToArray()};
        mesh.RecalculateBounds();RoofMeshCache.TriangleMesh(mesh);meshes[cacheKey]=mesh;
        pieceBounds[mesh.Pointer]=new(mesh,new[]{mesh.bounds},new[]{(v,t)}){Surface=true};
        return mesh;
    }
    internal static bool IsSurface(Mesh mesh)=>mesh!=null&&pieceBounds.TryGetValue(mesh.Pointer,out var row)&&row.Surface;
    internal static bool RegisteredMesh(Mesh mesh)=>mesh!=null&&pieceBounds.TryGetValue(mesh.Pointer,out var row)&&row.Mesh!=null;
    internal static Mesh[]? ConvexSupports(Mesh mesh)
    {
        if(mesh==null||!pieceBounds.TryGetValue(mesh.Pointer,out var source)||source.Mesh==null)return null;
        if(source.Surface)return null;
        if(source.Supports!=null&&source.Supports.All(m=>m!=null))return source.Supports;
        var result=new Mesh[source.Geometry.Length];
        for(int i=0;i<result.Length;i++)
        {
            var p=source.Geometry[i];
            var support=new Mesh{name=source.Mesh.name+" support "+i,
                vertices=p.V.Select(v=>new Vector3(v[0],v[1],v[2])).ToArray(),triangles=p.T.SelectMany(t=>t).ToArray()};
            support.RecalculateBounds();RoofMeshCache.Bake(support);result[i]=support;
        }
        return source.Supports=result;
    }
    internal static void WarmSupports(string root)
    {
        string id=GroundWeaponPolicy.Normalize(root);
        foreach(var row in meshes)
        {
            int split=row.Key.IndexOf('/');
            if(split<=0)continue;
            string source=GroundWeaponPolicy.Normalize(row.Key[..split]);
            if(source==id||id=="ISU122SDSHK"&&source=="ISU122DSHK")ConvexSupports(row.Value);
        }
    }
    internal static Transform SupportParent(Transform marker)=>VehicleMotionFrames.Source(marker);
    internal static void RegisterCollider(Vehicle vehicle,MeshCollider collider)=>RegisterCollider(vehicle,collider,null);
    internal static void RegisterCollider(Vehicle vehicle,MeshCollider collider,string? templatePath)
    {
        var mesh=collider.sharedMesh;
        if(mesh==null||!pieceBounds.TryGetValue(mesh.Pointer,out var source)||source.Mesh==null)return;
        if(colliderBounds.ContainsKey(collider.Pointer))return;
        colliderBounds[collider.Pointer]=new(vehicle,collider.transform,source.Pieces,source.QueryGeometry??source.Geometry){TemplatePath=templatePath};
        VehicleMotionFrames.TrackIndexedArmor(collider);
        if(!boundOwners.TryGetValue(vehicle.Pointer,out var list))boundOwners[vehicle.Pointer]=list=new();
        list.Add(collider.Pointer);
    }
    internal static bool BoundsFor(Collider collider,out BoundsEntry entry)=>colliderBounds.TryGetValue(collider.Pointer,out entry!);
    internal static void RemoveCollider(Vehicle vehicle,Collider collider)
        =>RemoveCollider(vehicle,collider.Pointer);
    internal static void RemoveCollider(Vehicle vehicle,IntPtr pointer)
    {
        colliderBounds.Remove(pointer);
        if(boundOwners.TryGetValue(vehicle.Pointer,out var ids))ids.Remove(pointer);
    }
    internal static Bounds WorldBounds(Matrix4x4 matrix,Bounds local)
    {
        var e=local.extents;
        var x=matrix.MultiplyVector(new Vector3(e.x,0,0));
        var y=matrix.MultiplyVector(new Vector3(0,e.y,0));
        var z=matrix.MultiplyVector(new Vector3(0,0,e.z));
        return new Bounds(matrix.MultiplyPoint3x4(local.center),2*new Vector3(
            Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
            Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),
            Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z)));
    }
    internal static bool ClosestBounds(Collider collider,Vector3 point,out Vector3 result)
    {
        result=default;if(!BoundsFor(collider,out var entry))return false;
        var matrix=entry.Transform.localToWorldMatrix;float distance=float.PositiveInfinity;
        foreach(var local in entry.Pieces)
        {
            var candidate=WorldBounds(matrix,local).ClosestPoint(point);float d=(candidate-point).sqrMagnitude;
            if(d<distance){distance=d;result=candidate;}
        }
        return true;
    }
    internal static Transform Parent(Vehicle vehicle,Transform anchor)
        =>VehicleMotionFrames.Parent(vehicle,anchor,VehicleMotionFrames.Role.Armor,RootName).View;
    internal static void Sync(Vehicle vehicle)=>VehicleMotionFrames.SyncVehicle(vehicle);
    internal static void SyncAll()=>VehicleMotionFrames.SyncAll(VehicleMotionFrames.Role.Armor);
    internal static void SyncPreview(Vehicle vehicle)=>VehicleMotionFrames.Sync(vehicle,VehicleMotionFrames.Role.Armor);
    internal static void Finish(Vehicle vehicle)
    {
        bool knownRoot=modelRoots.Contains(GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(vehicle)));
        if(!knownRoot)return;
        int shapes=0,sources=0;
        foreach(var binding in VehicleMotionFrames.ArmorBindings(vehicle))
        {
            if(binding.View==null)continue;
            sources++;
            Bounds? previewBounds=null;
            bool complete=true;
            var toView=binding.View.worldToLocalMatrix;
            foreach(var collider in binding.View.GetComponentsInChildren<MeshCollider>(true))
            {
                if(collider==null)continue;
                var mesh=collider.sharedMesh;
                if(mesh==null){complete=false;continue;}
                var local=WorldBounds(MotionFrameMath.Multiply(toView,collider.transform.localToWorldMatrix),mesh.bounds);
                if(previewBounds is {} hull)
                {
                    hull.Encapsulate(local);
                    previewBounds=hull;
                }
                else previewBounds=local;
                if(ArmorCollision.IsQueryOnly(collider)&&RoofMeshCache.IsTriangleMesh(mesh))
                {RegisterCollider(vehicle,collider);shapes++;}
            }
            binding.PreviewBounds=complete?previewBounds:null;
        }
        VehicleMotionFrames.AuditArmorOwners(vehicle);
        Sync(vehicle);ArmorMotionBatch.Finish(vehicle);
        if(sources>0)Compatibility.Report("GroundArmorQueryBatch",vehicle.gameObject.name,"APPLIED",
            $"grouped kinematic queries; source views={sources};indexed armor shapes={shapes};individual owners/triangles retained; live articulation split guard");
    }
    internal static void Forget(Vehicle vehicle)
    {
        StzAppliqueVisual.Forget(vehicle);
        ArmorMotionBatch.Forget(vehicle.Pointer,"armor rebuild/pool reset");
VehicleMotionFrames.Reset(vehicle);
        if(boundOwners.Remove(vehicle.Pointer,out var ids))foreach(var id in ids)colliderBounds.Remove(id);
    }
    internal static void Destroy(Vehicle vehicle)
    {Forget(vehicle);VehicleMotionFrames.Forget(vehicle);}


}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Update))]
internal static class GroundArmorQueryBatchMove
{private static void Postfix(Vehicle __instance){GroundArmorQueryBatch.Sync(__instance);}}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.FixedUpdate))]
internal static class GroundArmorQueryBatchPhysics
{private static void Postfix(Vehicle __instance){GroundArmorQueryBatch.Sync(__instance);}}
[HarmonyPatch(typeof(ProjectilesManager),nameof(ProjectilesManager.FixedUpdate))]
internal static class GroundArmorQueryBatchRay
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(out ProjectileSyncScope.State __state)
    {
        ArmorSyncQueries.BeginProjectileStep(out __state);
    }
    private static Exception? Finalizer(Exception? __exception,ProjectileSyncScope.State __state)
    {ArmorSyncQueries.EndProjectileStep(__state);return __exception;}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class GroundArmorQueryBatchReuse
{private static void Prefix(Vehicle __instance)=>GroundArmorQueryBatch.Forget(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundArmorQueryBatchDestroy
{private static void Prefix(Vehicle __instance)=>GroundArmorQueryBatch.Destroy(__instance);}
[HarmonyPatch(typeof(Collider),nameof(Collider.ClosestPointOnBounds))]
internal static class GroundArmorQueryBatchClosestBounds
{
    private static bool Prefix(Collider __instance,Vector3 __0,ref Vector3 __result)
    {if(!GroundArmorQueryBatch.ClosestBounds(__instance,__0,out var point))return true;__result=point;return false;}
}
