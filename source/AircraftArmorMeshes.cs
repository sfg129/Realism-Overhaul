using UnityEngine;
using N=System.Numerics;

namespace ERRFO;

// The keys are immutable compiled preset objects, not per-aircraft pointers.
// A destroyed aircraft never owns/destroys one of these shared meshes.
internal static class AircraftArmorMeshes
{
    private static readonly Dictionary<object,Mesh> cache=new(ReferenceEqualityComparer.Instance);
    internal const MeshColliderCookingOptions Cooking=MeshColliderCookingOptions.CookForFasterSimulation
        |MeshColliderCookingOptions.EnableMeshCleaning|MeshColliderCookingOptions.WeldColocatedVertices|MeshColliderCookingOptions.UseFastMidphase;
    internal static Mesh Panel(AircraftArmorPanel panel)=>Get(panel,()=>AircraftGlazingGeometry.Prism(panel),false,"panel "+panel.Name);
    internal static Mesh Shell(AircraftArmorPresets.Shell shell)=>Get(shell,()=>shell.Faces,true,"shell "+shell.Id);
    private static Mesh Get(object key,Func<N.Vector3[][]> faces,bool shell,string label)
    {
        if(cache.TryGetValue(key,out var ready)&&ready!=null)return ready;
        var data=AircraftArmorMeshData.Build(faces(),shell);
        var mesh=new Mesh{name="ERRFO shared armor "+label,hideFlags=HideFlags.DontUnloadUnusedAsset};
        try
        {
            mesh.vertices=data.Vertices.Select(v=>new Vector3(v.X,v.Y,v.Z)).ToArray();mesh.triangles=data.Triangles;mesh.RecalculateBounds();
            // Readable generated geometry; same options and convex flag as the
            // final collider. No live aircraft or prefab is mutated here.
            try{Physics.BakeMesh(mesh.GetInstanceID(),true,Cooking);}
            catch(Exception e){Plugin.Logger.LogWarning("AIR ARMOR BAKE deferred: "+label+"; native collider cooking retained; "+e.Message);}
            cache[key]=mesh;return mesh;
        }
        catch{UnityEngine.Object.Destroy(mesh);throw;}
    }
    internal static void Bind(MeshCollider collider,Mesh mesh)
    {
        collider.enabled=false;collider.cookingOptions=Cooking;collider.convex=true;collider.sharedMesh=mesh;
    }
    internal static Action[] Jobs(string id)
    {
        if(!AircraftProtection.Enabled)return Array.Empty<Action>();
        var prefab=ItemsDatabase.GetPropPrefabCached(id);
        var plane=prefab?.GetComponentInChildren<VehiclePlane>(true);
        if(plane==null)return Array.Empty<Action>();
        // Even a battle containing only aircraft without custom armor must
        // move the one-time preset parsing out of the first Register call.
        var preset=AircraftArmorPresets.Find(plane.gameObject.name)??AircraftArmorPresets.Find(plane.name_id);
        if(preset==null||!AircraftSourceContracts.Allowed(plane.gameObject.name))return Array.Empty<Action>();
        return preset.Panels.Where(p=>AircraftExternalArmor.Physical(p)&&(p.ClipPlanes!=null||p.Polygon2D!=null))
            .Select(p=>(Action)(()=>Panel(p))).Concat(preset.Shells.Select(s=>(Action)(()=>Shell(s)))).ToArray();
    }
    internal static void Clear()
    {
        foreach(var mesh in cache.Values)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
        cache.Clear();
    }
}
