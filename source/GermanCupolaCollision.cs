using HarmonyLib;
using System.Text.Json;
using UnityEngine;
namespace ERRFO;

// Missing wall cells were measured against both the native render skin and the
// convex-cooked stock collision. Existing armor, damage ownership and lids stay native.
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class GermanCupolaCollision
{
    private sealed class Piece { public float[][] v {get;set;}=Array.Empty<float[]>(); public int[][] t {get;set;}=Array.Empty<int[]>(); }
    private sealed class Layout
    {
        public string root {get;set;}="";public string path {get;set;}="";public string nativeMesh {get;set;}="";
        public int nativeVertices {get;set;}
        public float[] boxCenter {get;set;}=Array.Empty<float>();public float[] boxSize {get;set;}=Array.Empty<float>();
        public bool box {get;set;} public Piece[] pieces {get;set;}=Array.Empty<Piece>();
        public Piece? cap {get;set;}
        internal Mesh[]? Meshes;internal Mesh? Cap;
    }
    private static Dictionary<string,Layout>? layouts;
    private const string Prefix="ERRFO German cupola wall ";
    private static Dictionary<string,Layout> Load()
    {
        if(layouts!=null)return layouts;
        using var r=RoofMeshCache.Open("ERRFO.GermanCupolaCollision");
        var rows=JsonSerializer.Deserialize<Layout[]>(r.BaseStream)??Array.Empty<Layout>();
        return layouts=rows.ToDictionary(l=>GroundWeaponPolicy.Normalize(l.root));
    }
    private static Mesh[] Geometry(Layout l)
    {
        if(l.Meshes!=null&&l.Meshes.All(m=>m!=null))return l.Meshes;
        return l.Meshes=l.pieces.Select((p,i)=>
        {
            var m=new Mesh{name=Prefix+l.root+" "+i,vertices=p.v.Select(v=>new Vector3(v[0],v[1],v[2])).ToArray(),triangles=p.t.SelectMany(t=>t).ToArray()};
            m.RecalculateBounds();RoofMeshCache.Bake(m);return m;
        }).ToArray();
    }
    private static Mesh? Cap(Layout l)
    {
        if(l.Cap!=null||l.cap==null)return l.Cap;
        var p=l.cap;var m=new Mesh{name=Prefix+l.root+" closed lid",vertices=p.v.Select(v=>new Vector3(v[0],v[1],v[2])).ToArray(),triangles=p.t.SelectMany(t=>t).ToArray()};
        m.RecalculateBounds();RoofMeshCache.Bake(m);return l.Cap=m;
    }
    internal static void Warm(string root)
    {
        if(GermanArmorSurfaceScope.Contains(root))return;
        if(Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var l)){Geometry(l);Cap(l);}
    }
    internal static IEnumerable<string> Roots=>Load().Values.Select(l=>l.root);
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    {
        List<MeshCollider>? added=null;
        try
        {
            var name=GermanRoofVariants.For(__instance)?.root??__instance.gameObject.name;
            string id=GroundWeaponPolicy.Normalize(name);
            if(!id.StartsWith("PANZERIII",StringComparison.Ordinal)&&!id.StartsWith("PANZERIV",StringComparison.Ordinal)&&
                !id.StartsWith("PANZERVPANTHER",StringComparison.Ordinal)&&!id.StartsWith("PANZERTIGER",StringComparison.Ordinal)&&id!="TIGERII")return;
            // Reviewed ground surface layouts already own the complete simple
            // cupola. A missing movable lid marker is not permission to append
            // the obsolete detailed native-wall patches to that cylinder.
            // Failed/unsupported surface layouts still use the legacy repair.
            if(GroundArmorGeometry.SurfaceApplied(__instance))return;
            if(!Load().TryGetValue(id,out var l)||(l.pieces.Length==0&&l.cap==null))return;
            var target=__instance.transform.Find(l.path);
            if(target?.parent is {} turret&&GroundArmorGeometry.HasApplied(__instance)&&
                GroundArmorGeometry.CupolaLid(turret)!=null)return;
            var part=target?.GetComponent<VehicleDamagablePart>();
            if(part==null)throw new InvalidDataException("Native cupola armor owner missing: "+l.path);
            var colliders=target!.GetComponents<Collider>();
            if(colliders.Any(c=>c.TryCast<MeshCollider>()?.sharedMesh?.name.StartsWith(Prefix,StringComparison.Ordinal)==true))return;
            var stock=colliders.FirstOrDefault(c=>l.box?c.TryCast<BoxCollider>()!=null:c.TryCast<MeshCollider>()?.sharedMesh?.name==l.nativeMesh);
            if(stock==null)throw new InvalidDataException("Native cupola collision changed: "+l.root);
            if(l.box)
            {
                var b=stock.TryCast<BoxCollider>();
                if(b==null||l.boxSize.Length!=3||l.boxCenter.Length!=3||
                    (b.size-new Vector3(l.boxSize[0],l.boxSize[1],l.boxSize[2])).sqrMagnitude>1e-6f||
                    (b.center-new Vector3(l.boxCenter[0],l.boxCenter[1],l.boxCenter[2])).sqrMagnitude>1e-6f)
                    throw new InvalidDataException("Native turret box changed: "+l.root);
            }
            else if(stock.TryCast<MeshCollider>()?.sharedMesh?.vertexCount!=l.nativeVertices)
                throw new InvalidDataException("Native turret collision geometry changed: "+l.root);
            var geometry=Geometry(l).AsEnumerable();
            if(GermanRoofVariants.For(__instance)==null&&Cap(l) is {} lid)geometry=geometry.Append(lid);
            added=new List<MeshCollider>();
            foreach(var mesh in geometry)
            {
                added.Add(RoofMeshCache.AddCollision(target.gameObject,mesh,stock.sharedMaterial));
            }
        }
        catch(Exception e)
        {
            if(added!=null)foreach(var c in added){c.enabled=false;UnityEngine.Object.Destroy(c);}
            Compatibility.Error("GermanCupola",__instance.gameObject.name,e);
        }
    }
}
