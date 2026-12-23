using System.Text.Json;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

// Rigidly placed reference solids, locally cleared around ER2 ports with ER2 UVs.
// No WT material, runtime mesh sampling, per-frame component or new physics.
internal static class StzAppliqueVisual
{
    private const string Marker="ERRFO STZ applique display";
    private sealed class Part
    {
        public string name{get;set;}="";
        public float[][] v{get;set;}=Array.Empty<float[]>();
        public int[][] t{get;set;}=Array.Empty<int[]>();
        public float[][] uv{get;set;}=Array.Empty<float[]>();
        public float[][] uv2{get;set;}=Array.Empty<float[]>();
        internal Mesh Mesh=null!;
    }
    private sealed class Data
    {
        public string root{get;set;}="";
        public string path{get;set;}="";
        public string sourceMesh{get;set;}="";
        public int sourceVertices{get;set;}
        public Part[] parts{get;set;}=Array.Empty<Part>();
    }
    private static Data? data;
    private static bool displayReported;
    private sealed class PaintState
    {
        internal readonly Vehicle Owner;
        internal readonly MeshRenderer Original;
        internal readonly Renderer[] Targets;
        internal readonly IntPtr Manager;
        internal readonly MaterialPropertyBlock Block=new();
        internal PaintState(Vehicle owner,MeshRenderer original,Renderer[] targets,CamouflageManager? manager)
        {Owner=owner;Original=original;Targets=targets;Manager=manager?.Pointer??IntPtr.Zero;}
    }
    private static readonly Dictionary<IntPtr,PaintState> owners=new(),painters=new();
    internal static void Forget(Vehicle vehicle)
    {
        if(owners.Remove(vehicle.Pointer,out var state)&&state.Manager!=IntPtr.Zero)
            painters.Remove(state.Manager);
    }
    private static void RegisterPaint(Vehicle vehicle,MeshRenderer original,Renderer[] targets,CamouflageManager? manager)
    {
        Forget(vehicle);var state=new PaintState(vehicle,original,targets,manager);owners[vehicle.Pointer]=state;
        if(state.Manager!=IntPtr.Zero)painters[state.Manager]=state;
        Paint(state,null);
    }
    // Native paint callbacks only. Closed/non-STZ vehicles do no scene lookup,
    // and no material or mesh polling is added to the frame loop.
    internal static void Painted(CamouflageManager manager,Texture? selected=null)
    {
        if(!painters.TryGetValue(manager.Pointer,out var state))return;
        try{Paint(state,selected);}
        catch(Exception e){Compatibility.Error("STZ applique paint","T34 1942 STZ",e);}
    }
    private static void Paint(PaintState state,Texture? selected)
    {
        if(state.Original==null)return;
        var slots=state.Original.sharedMaterials;
        if(slots.Length==0||slots[0]==null)throw new InvalidDataException("STZ hull paint material missing");
        var skin=slots[0];var block=state.Block;block.Clear();
        state.Original.GetPropertyBlock(block,0);if(block.isEmpty)state.Original.GetPropertyBlock(block);
        int tex=CamouflageManager.MaskLayerTextureId,st=CamouflageManager.MaskLayerTexture_STId;
        var active=selected??block.GetTexture(tex);
        if(active==null&&skin.HasProperty(tex))active=skin.GetTexture(tex);
        if(active!=null)block.SetTexture(tex,active);
        if(!block.HasVector(st)&&skin.HasProperty(tex))
        {
            var scale=skin.GetTextureScale("_MaskLayerTexture");var offset=skin.GetTextureOffset("_MaskLayerTexture");
            block.SetVector(st,new Vector4(scale.x,scale.y,offset.x,offset.y));
        }
        foreach(var target in state.Targets)if(target!=null)
        {target.sharedMaterial=skin;target.SetPropertyBlock(block,0);}
    }
    internal static void Warm()
    {
        if(data!=null&&data.parts.All(p=>p.Mesh!=null&&p.Mesh.vertexCount==p.v.Length))return;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.StzAppliqueVisual.json")
            ??throw new InvalidDataException("Missing STZ applique visual");
        var row=JsonSerializer.Deserialize<Data>(stream)??throw new InvalidDataException("Empty STZ visual");
        if(row.root!="T34 1942 STZ"||row.path!="t34_1940_hull"||row.sourceVertices!=2700||row.parts.Length!=2)
            throw new InvalidDataException("STZ display scope");
        foreach(var p in row.parts)
        {
            if(p.v.Length is <3 or >1100||p.t.Length is <1 or >2166||p.v.Length!=p.uv.Length||p.v.Length!=p.uv2.Length||
                p.v.Any(v=>v.Length!=3||v.Any(x=>!float.IsFinite(x)))||p.t.Any(t=>t.Length!=3||t.Any(i=>i<0||i>=p.v.Length))||
                p.uv.Concat(p.uv2).Any(v=>v.Length!=2||v.Any(x=>!float.IsFinite(x)))||
                !p.uv.Any(v=>v[0]!=p.uv[0][0]||v[1]!=p.uv[0][1])||!p.uv2.Any(v=>v[0]!=p.uv2[0][0]||v[1]!=p.uv2[0][1]))
                throw new InvalidDataException("Invalid STZ visual mesh");
            var mesh=new Mesh{name=Marker+" "+p.name,vertices=p.v.Select(v=>new Vector3(v[0],v[1],v[2])).ToArray(),
                triangles=p.t.SelectMany(t=>t).ToArray(),uv=p.uv.Select(v=>new Vector2(v[0],v[1])).ToArray(),
                uv2=p.uv2.Select(v=>new Vector2(v[0],v[1])).ToArray()};
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            RoofMeshCache.Keep(mesh);p.Mesh=mesh;
        }
        data=row;
    }
    internal static void Apply(Vehicle vehicle)
    {
        if(GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(vehicle))!="T341942STZ")return;
        if(!GroundArmorGeometry.SurfaceApplied(vehicle))
        {
            Compatibility.Report("StzAppliqueVisual","T34 1942 STZ","SURFACE_NOT_READY","Display waits for guarded surface replacement");
            return;
        }
        Warm();var d=data!;var hull=vehicle.transform.Find(d.path)??throw new InvalidDataException("Missing STZ hull");
        var filter=hull.GetComponent<MeshFilter>();var original=hull.GetComponent<MeshRenderer>();
        if(filter?.sharedMesh is not {} mesh||mesh.name!=d.sourceMesh||mesh.vertexCount!=d.sourceVertices||original==null)
            throw new InvalidDataException("STZ source changed; display not attached");
        var cm=vehicle.GetComponent<CamouflageManager>();
        if(hull.Find(Marker) is {} existing)
        {RegisterPaint(vehicle,original,existing.GetComponentsInChildren<Renderer>(true).ToArray(),cm);return;}
        var lodGroup=hull.GetComponentInParent<LODGroup>()??throw new InvalidDataException("Missing STZ LOD group");
        var levels=lodGroup.GetLODs();
        var before=new Renderer[levels.Length][];
        var sources=new Renderer?[levels.Length];
        for(int i=0;i<levels.Length;i++)
        {
            before[i]=levels[i].renderers?.ToArray()??Array.Empty<Renderer>();
            sources[i]=before[i].FirstOrDefault(r=>r!=null&&r.transform.IsChildOf(hull));
        }
        if(!sources.Any(r=>r!=null)||original.sharedMaterials.Length==0||original.sharedMaterials[0]==null)
            throw new InvalidDataException("STZ display has no hull LOD/material route");
        var beforeCamo=cm?.targetMeshes?.ToArray()??Array.Empty<Renderer>();
        var group=M4SplitHatch.Child(Marker,hull);group.SetActive(false);
        bool lodChanged=false,camoChanged=false;
        try
        {
            var renderers=new List<Renderer>();var block=new MaterialPropertyBlock();
            original.GetPropertyBlock(block,0);if(block.isEmpty)original.GetPropertyBlock(block);
            for(int i=0;i<levels.Length;i++)
            {
                if(sources[i] is not {} source)continue;
                var added=new List<Renderer>(d.parts.Length);
                foreach(var p in d.parts)
                {
                    var obj=M4SplitHatch.Child(p.name+" LOD "+i,group.transform);obj.layer=hull.gameObject.layer;
                    var addedFilter=obj.AddComponent<MeshFilter>();addedFilter.sharedMesh=p.Mesh;
                    if(addedFilter.sharedMesh==null||addedFilter.sharedMesh.vertexCount!=p.v.Length)
                        throw new InvalidDataException("STZ preloaded display mesh lost before attachment");
                    var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=original.sharedMaterials[0];renderer.SetPropertyBlock(block);
                    renderer.shadowCastingMode=source.shadowCastingMode;renderer.receiveShadows=source.receiveShadows;
                    renderer.renderingLayerMask=source.renderingLayerMask;
                    renderer.enabled=true;
                    added.Add(renderer);renderers.Add(renderer);
                }
                // Crossfade shaders require distinct Renderer instances per
                // LOD. Reusing one instance in every level makes near-camera
                // visibility depend on the last (normally hidden) level.
                var level=levels[i];level.renderers=new Il2CppReferenceArray<Renderer>(before[i].Concat(added).ToArray());levels[i]=level;
            }
            // Let native future camo/charred-material assignments include the
            // added renderers exactly as they include the original hull.
            lodChanged=true;lodGroup.SetLODs(levels);
            if(cm!=null){camoChanged=true;cm.targetMeshes=new Il2CppReferenceArray<Renderer>(beforeCamo.Concat(renderers).ToArray());}
            group.SetActive(true);
            RegisterPaint(vehicle,original,renderers.ToArray(),cm);
            Compatibility.Report("StzAppliqueVisual","T34 1942 STZ","APPLIED",
                "reference solids; "+renderers.Count+" unique LOD renderers, "+d.parts.Length+" shared meshes; ER2 camouflage");
            if(!displayReported)
            {
                displayReported=true;
                Plugin.Logger.LogInfo("STZ APPLIQUE DISPLAY: attached "+renderers.Count+" unique LOD renderers / "+d.parts.Length+" retained live meshes; original hull material and camouflage; ER2 port-clearance geometry.");
            }
        }
        catch
        {
            Forget(vehicle);
            try
            {
                if(camoChanged&&cm!=null)cm.targetMeshes=new Il2CppReferenceArray<Renderer>(beforeCamo);
                if(lodChanged)
                {
                    for(int i=0;i<levels.Length;i++){var level=levels[i];level.renderers=new Il2CppReferenceArray<Renderer>(before[i]);levels[i]=level;}
                    lodGroup.SetLODs(levels);
                }
            }
            finally{UnityEngine.Object.Destroy(group);}
            throw;
        }
    }
}
