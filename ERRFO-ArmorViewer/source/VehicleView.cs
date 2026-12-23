using UnityEngine;
using UnityEngine.Rendering;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using V=System.Numerics.Vector3;

namespace ERRFOArmorViewer;

internal enum PlateKind { Main, Exterior }
internal sealed class VehicleView : IDisposable
{
    internal sealed class Surface
    {
        internal readonly ArmorBridge.Shape Shape;
        internal readonly VehicleDamagablePart Part;
        internal readonly Geometry.Data Data;
        internal readonly PlateKind Kind;
        internal readonly bool PathExterior;

        internal readonly float Thickness;
        internal readonly bool Hollow;
        internal ArmorBridge.RuleData Rule;
        internal string VolumeGroup="";
        internal float[]? ColorMm;
        private readonly GameObject sourceObject;
        internal V Min,Max;
        internal Matrix4x4 Matrix,Inverse;
        internal Mesh? Display;
        internal int[] Groups=Array.Empty<int>();
        internal readonly Dictionary<int,int> SelectionSubmeshes=new();
        internal Surface(ArmorBridge.Shape shape,VehicleDamagablePart part,Geometry.Data data,PlateKind kind,bool pathExterior)
        {Shape=shape;Part=part;Data=data;Kind=kind;PathExterior=pathExterior;Thickness=part.armorThickness;sourceObject=shape.Source.gameObject;
         Hollow=part.gameObject.name.StartsWith("ERRFO spaced plate hollow ",StringComparison.Ordinal)&&part.GetComponent<Collider>()?.Pointer==shape.Collider.Pointer;}
        internal bool Live=>Shape.Collider!=null&&Shape.Source!=null&&Shape.Collider.enabled&&sourceObject.activeInHierarchy;
        internal void Pose(bool picking=true){Matrix=Shape.Source.localToWorldMatrix*Shape.Relative;if(picking)Inverse=Matrix.inverse;}
    }
    internal readonly record struct Pick(Surface Surface,int Group,float Distance,Vector3 Normal,bool FarWall=false);
    private readonly record struct Facet(Surface Surface,int Face,int Index);
    internal readonly Vehicle Vehicle;
    internal readonly List<Surface> Surfaces=new();
    internal readonly List<(MeshFilter Filter,MeshRenderer Renderer,Material[] Materials)> Masks=new();
    internal readonly List<(SkinnedMeshRenderer Renderer,int Submeshes,Material[] Materials)> TrackMasks=new();
    private readonly RenderAssets modelRenderer;

    internal readonly Material Material,SelectedMaterial;
    internal Color[] ArmorColors=Array.Empty<Color>();
    internal Color[] ExteriorColors=Array.Empty<Color>();
    internal float[] ArmorSteps=Array.Empty<float>();
    internal float[] ExteriorSteps=Array.Empty<float>();
    internal bool ExteriorSaturated;
    internal bool ScaleSaturated;
    internal ulong Fingerprint;
    internal int Highlight=-1;
    private readonly List<Mesh> owned=new();
    private readonly List<Pick> pathHits=new();
    private readonly Dictionary<IntPtr,int> pathOwners=new();
    private readonly List<Pick> pathFar=new();
    private readonly List<ArmorPath.Layer> pathLayers=new();
    private readonly HashSet<string> pathVolumes=new();
    private readonly ArmorPath path=new();
    internal VehicleView(Vehicle v,RenderAssets renderer){Vehicle=v;modelRenderer=renderer;Material=renderer.MaterialFor(0);SelectedMaterial=renderer.MaterialFor(1);}
    internal static ulong Signature(List<ArmorBridge.Shape> shapes,ArmorBridge bridge)
    {
        ulong h=14695981039346656037;
        foreach(var s in shapes)
        {
            var c=s.Collider;if(c==null)continue;
            unchecked
            {
                h=(h^(ulong)c.GetInstanceID())*1099511628211;
                bool live=s.Source.gameObject.activeInHierarchy&&c.enabled;
                h=(h^(live?1UL:0UL))*1099511628211;
                if(!live)continue;
                var part=c.GetComponent<VehicleDamagablePart>()??c.GetComponentInParent<VehicleDamagablePart>();
                if(part!=null){h=(h^(uint)BitConverter.SingleToInt32Bits(part.armorThickness))*1099511628211;h=(h^(bridge.Additional(part)?1UL:0UL))*1099511628211;}
                if(c.TryCast<MeshCollider>() is {} mesh&&mesh.sharedMesh is {} asset)h=(h^(uint)asset.GetInstanceID())*1099511628211;
            }
        }
        return h;
    }
    private static PlateKind Kind(VehicleDamagablePart part,ArmorBridge bridge,out bool pathExterior)
    {
        pathExterior=true;
        if(part.TryCast<VehicleDamageableTrackPart>()!=null||part.GetIl2CppType().Name.Contains("Wheel",StringComparison.OrdinalIgnoreCase)
            ||part.GetIl2CppType().Name.Contains("Tire",StringComparison.OrdinalIgnoreCase))return PlateKind.Exterior;
        pathExterior=bridge.Category(part)!=0;
        return bridge.DisplayExterior(part,pathExterior)?PlateKind.Exterior:PlateKind.Main;
    }
    internal IEnumerable<int> Build(List<ArmorBridge.Shape> shapes,ArmorBridge bridge,Dictionary<(int,bool),Geometry.Data?> meshCache)
    {
        Fingerprint=Signature(shapes,bridge);
        foreach(var shape in shapes)
        {
            var c=shape.Collider;
            if(c==null||!c.enabled||!shape.Source.gameObject.activeInHierarchy||c.gameObject.layer==2)continue;
            var part=c.GetComponent<VehicleDamagablePart>()??c.GetComponentInParent<VehicleDamagablePart>();
            if(part==null||part.rootVeh==null||part.rootVeh.Pointer!=Vehicle.Pointer||!float.IsFinite(part.armorThickness)||part.armorThickness<0)continue;
            Geometry.Data? data;
            if(c.TryCast<MeshCollider>() is {} mc&&mc.sharedMesh is {} asset)
            {
                var key=(asset.GetInstanceID(),mc.convex);
                if(!meshCache.TryGetValue(key,out data))
                {
                    data=null;
                    if(asset.isReadable)data=Geometry.Read(c);
                    else
                    {
                        MeshReadback? readback=null;
                        try{readback=new MeshReadback(asset);}
                        catch(Exception e){Plugin.Instance.Log.LogWarning($"ARMOR VIEWER mesh unavailable name={asset.name}: {e.Message}");}
                        if(readback!=null)
                        {
                            using(readback)
                            {
                                // One yield ends this frame's build slice; no
                                // GPU waits or repeated requests in the aim loop.
                                bool done=false,failed=false;
                                while(!done&&!failed)
                                {
                                    try{done=readback.Poll();}
                                    catch(Exception e){failed=true;Plugin.Instance.Log.LogWarning($"ARMOR VIEWER mesh readback name={asset.name}: {e.Message}");}
                                    if(!done&&!failed)yield return 3;
                                }
                                if(!failed)try{data=readback.Read(mc.convex);}
                                catch(Exception e){Plugin.Instance.Log.LogWarning($"ARMOR VIEWER mesh decode name={asset.name}: {e.Message}");}
                            }
                        }
                    }
                    meshCache[key]=data;
                }
            }
            else data=Geometry.Read(c);
            if(data==null||data.Vertices.Length==0||data.Triangles.Length==0){continue;}
            data=bridge.DisplayGeometry(part,data);
            if(data.Triangles.Length==0)continue;
            var kind=Kind(part,bridge,out bool pathExterior);
            var surface=new Surface(shape,part,data,kind,pathExterior){ColorMm=bridge.Colors(part,data),Rule=bridge.Rule(part),VolumeGroup=bridge.VolumeGroup(part)};surface.Pose();
            surface.Min=surface.Max=data.Vertices[0];
            foreach(var p in data.Vertices){surface.Min=V.Min(surface.Min,p);surface.Max=V.Max(surface.Max,p);}
            Surfaces.Add(surface);
            yield return 0;
        }
        foreach(var filter in Vehicle.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<MeshRenderer>();
            if(renderer==null||filter.sharedMesh==null||renderer.shadowCastingMode==ShadowCastingMode.ShadowsOnly||ArmorBridge.Cosmetic(filter.transform)||filter.GetComponentInParent<Soldier>()!=null)continue;
            Masks.Add((filter,renderer,renderer.sharedMaterials.ToArray()));
        }
        var trackMeshes=new HashSet<IntPtr>();
        foreach(var track in Vehicle.GetComponentsInChildren<VehicleDamageableTrackPart>(true))
        {
            var renderer=track.trackMesh;
            if(renderer==null||renderer.sharedMesh==null||!trackMeshes.Add(renderer.Pointer))continue;
            TrackMasks.Add((renderer,renderer.sharedMesh.subMeshCount,renderer.sharedMaterials.ToArray()));yield return 0;
        }
        // Aircraft, softskins and other vehicles can use skinned body/gear
        // meshes too. Draw their current native renderer, not an unskinned copy.
        foreach(var renderer in Vehicle.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if(renderer.sharedMesh==null||ArmorBridge.Cosmetic(renderer.transform)||renderer.GetComponentInParent<Soldier>()!=null||!trackMeshes.Add(renderer.Pointer))continue;
            var owner=renderer.GetComponentInParent<Vehicle>();
            if(owner==null||owner.Pointer!=Vehicle.Pointer)continue;
            TrackMasks.Add((renderer,renderer.sharedMesh.subMeshCount,renderer.sharedMaterials.ToArray()));yield return 0;
        }
        // Text and palettes use the same display class. Path evaluation is independent.
        var scale=ArmorScale.Create(Surfaces.Where(s=>s.Kind!=PlateKind.Exterior&&s.ColorMm==null).Select(s=>s.Thickness),VolumeSamples(),ArmorPalette.Count);
        ArmorSteps=scale.Steps;ScaleSaturated=scale.Saturated;
        var exterior=ArmorScale.Create(Surfaces.Where(s=>s.Kind==PlateKind.Exterior).Select(s=>s.Thickness),Array.Empty<float>(),ArmorPalette.Count);
        ExteriorSteps=exterior.Steps;ExteriorSaturated=exterior.Saturated;
        ArmorColors=Enumerable.Range(0,ArmorPalette.Count).Select(i=>Palette(i,ArmorPalette.Count)).ToArray();
        ExteriorColors=Enumerable.Range(0,ArmorPalette.Count).Select(i=>{var c=ArmorPalette.ExteriorAt(i,ArmorPalette.Count);return new Color(c.X,c.Y,c.Z);}).ToArray();
        var topology=new PlateTopology();var facets=new List<Facet>();
        foreach(var s in Surfaces)
        {
            s.Groups=new int[s.Data.Triangles.Length/3];
            s.Pose();
            var relative=Vehicle.transform.worldToLocalMatrix*s.Matrix;
            for(int t=0;t<s.Data.Triangles.Length;t+=3)
            {
                var a=PoseMath.Point(relative,s.Data.Vertices[s.Data.Triangles[t]]);
                var b=PoseMath.Point(relative,s.Data.Vertices[s.Data.Triangles[t+1]]);
                var c=PoseMath.Point(relative,s.Data.Vertices[s.Data.Triangles[t+2]]);
                int index=topology.Add((int)MathF.Round(s.Thickness*100),a,b,c);
                facets.Add(new(s,t/3,index));
                if((t/3&15)==15)yield return 1;
            }
            yield return 1;
        }
        var groups=topology.Finish();
        foreach(var f in facets)
        {
            int id=groups[f.Index];
            f.Surface.Groups[f.Face]=id;

        }
        bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
        foreach(var s in Surfaces)
        {
            int n=s.Data.Triangles.Length;
            var vertices=new Vector3[n];var colors=new Color[n];var uv=new Vector2[n];var triangles=new int[n];
            var steps=s.Kind==PlateKind.Exterior?ExteriorSteps:ArmorSteps;
            var baseColor=(s.Kind==PlateKind.Exterior?ExteriorColors:ArmorColors)[Bucket(s.Thickness,steps)];
            for(int t=0;t<n;t+=3)
            {
                var a=s.Data.Vertices[s.Data.Triangles[t]];var b=s.Data.Vertices[s.Data.Triangles[t+1]];var c=s.Data.Vertices[s.Data.Triangles[t+2]];
                var cross=V.Cross(b-a,c-a);var normal=cross.LengthSquared()<1e-16f?V.UnitY:V.Normalize(cross);
                float shade=.77f+.23f*MathF.Abs(V.Dot(normal,V.Normalize(new V(.31f,.88f,.35f))));
                for(int j=0;j<3;j++)
                {
                    int vertex=s.Data.Triangles[t+j];
                    var rgb=s.ColorMm is {} samples?(s.Kind==PlateKind.Exterior?ArmorPalette.ExteriorThickness(samples[vertex],steps[0],steps[^1]):ArmorPalette.Thickness(samples[vertex],steps[0],steps[^1])):new V(baseColor.r,baseColor.g,baseColor.b);
                    var color=new Color(rgb.X*shade,rgb.Y*shade,rgb.Z*shade,1);if(linear)color=color.linear;
                    vertices[t+j]=PoseMath.To(s.Data.Vertices[vertex]);colors[t+j]=color;uv[t+j]=new(s.Groups[t/3],0);triangles[t+j]=t+j;
                }
                if((t/3&127)==127)yield return 2;
            }
            var mesh=new Mesh{name="ERRFO viewer surface",hideFlags=HideFlags.HideAndDontSave,indexFormat=IndexFormat.UInt32};
            owned.Add(mesh);mesh.vertices=vertices;mesh.colors=colors;mesh.uv=uv;
            var selectedGroups=s.Groups.Distinct().ToArray();
            mesh.subMeshCount=selectedGroups.Length+1;
            mesh.SetTriangles(new Il2CppStructArray<int>(triangles),0,false,0);
            foreach(int group in selectedGroups)
            {
                int sub=s.SelectionSubmeshes.Count+1;
                mesh.SetTriangles(new Il2CppStructArray<int>(SelectionGeometry.Indices(s.Groups,group)),sub,false,0);
                s.SelectionSubmeshes.Add(group,sub);
            }
            mesh.RecalculateBounds();s.Display=mesh;
            yield return 2;
        }
    }
    private IEnumerable<float> VolumeSamples()
    {
        foreach(var surface in Surfaces)
            if(surface.Kind!=PlateKind.Exterior&&surface.ColorMm is {Length:>0} samples)yield return samples[0];
    }
    internal static int Bucket(float thickness,float[] steps)
    {if(steps.Length<2)return 0;float p=(thickness-steps[0])/(steps[^1]-steps[0]);return Math.Clamp((int)MathF.Round(p*(steps.Length-1)),0,steps.Length-1);}
    internal static Color Palette(int index,int count)
    {
        var rgb=ArmorPalette.At(index,count);return new Color(rgb.X,rgb.Y,rgb.Z);
    }
    internal void RecordModel(CommandBuffer commands,Material mask)
    {
        if(Vehicle==null||!Vehicle.gameObject.activeInHierarchy)return;
        foreach(var pair in Masks)
        {
            if(pair.Filter==null||pair.Renderer==null||!pair.Renderer.enabled||!pair.Renderer.gameObject.activeInHierarchy||!pair.Renderer.isVisible)continue;
            var mesh=pair.Filter.sharedMesh;if(mesh==null)continue;
            for(int sub=0;sub<Math.Min(mesh.subMeshCount,pair.Materials.Length);sub++)
            {var actual=modelRenderer.ModelMask(pair.Materials[sub],mask);if(actual==null)continue;commands.DrawMesh(mesh,pair.Filter.transform.localToWorldMatrix,actual,sub,0);}
        }
        foreach(var pair in TrackMasks)
        {
            if(pair.Renderer==null||!pair.Renderer.enabled||!pair.Renderer.gameObject.activeInHierarchy||!pair.Renderer.isVisible)continue;
            for(int sub=0;sub<Math.Min(pair.Submeshes,pair.Materials.Length);sub++)
            {var actual=modelRenderer.ModelMask(pair.Materials[sub],mask);if(actual==null)continue;commands.DrawRenderer(pair.Renderer,actual,sub,0);}
        }
    }
    internal void RecordArmor(CommandBuffer commands,bool selected,bool orthographic,Matrix4x4 view,Matrix4x4 viewProjection)
    {
        if(Vehicle==null||!Vehicle.gameObject.activeInHierarchy)return;
        var material=selected?SelectedMaterial:Material;
        material.SetVector(RenderAssets.PropColor,new Vector4(selected?Highlight:-1,0,selected?1:0,0));
        foreach(var s in Surfaces)
        {
            if(!s.Live||s.Display==null)continue;
            int sub=0;
            if(selected&&!s.SelectionSubmeshes.TryGetValue(Highlight,out sub))continue;
            s.Pose(false);commands.DrawMesh(s.Display,s.Matrix,material,sub,0);
        }
    }
    internal Pick? PickAt(Vector3 origin,Vector3 direction,float limit)
    {
        Pick? result=null;pathHits.Clear();pathOwners.Clear();pathFar.Clear();float nearest=limit;
        foreach(var s in Surfaces)
        {
            if(!s.Live)continue;s.Pose();
            var o=PoseMath.RelativePoint(s.Matrix,s.Inverse,PoseMath.From(origin));var d=PoseMath.Vector(s.Inverse,PoseMath.From(direction));
            if(!Geometry.RayBounds(o,d,s.Min,s.Max,limit))continue;
            var v=s.Data.Vertices;var t=s.Data.Triangles;
            float surfaceLimit=limit,farLimit=0;Pick? surfaceHit=null,farHit=null;
            for(int i=0;i<t.Length;i+=3)
            {
                if(!Geometry.Hit(o,d,v[t[i]],v[t[i+1]],v[t[i+2]],out float distance,out var normal)||distance>=limit||!s.Hollow&&distance>=surfaceLimit)continue;
                var n=PoseMath.Normal(s.Inverse,normal);
                if(V.Dot(n,PoseMath.From(direction))>0)n=-n;
                if(distance<surfaceLimit){surfaceLimit=distance;surfaceHit=new(s,s.Groups[i/3],distance,PoseMath.To(n));}
                if(s.Hollow&&distance>farLimit){farLimit=distance;farHit=new(s,s.Groups[i/3],distance,PoseMath.To(n),true);}
            }
            if(surfaceHit is not {} hit)continue;
            if(hit.Distance<nearest){nearest=hit.Distance;result=hit;}
            if(pathOwners.TryGetValue(s.Part.Pointer,out int prior))
            {if(pathHits[prior].Distance>hit.Distance)pathHits[prior]=hit;}
            else {pathOwners.Add(s.Part.Pointer,pathHits.Count);pathHits.Add(hit);}
            if(farHit is {} far&&far.Distance-hit.Distance>.004f)pathFar.Add(far);
        }
        foreach(var far in pathFar)
        {
            float first=pathHits[pathOwners[far.Surface.Part.Pointer]].Distance,next=float.PositiveInfinity;
            foreach(var hit in pathHits)if(hit.Surface.Part.Pointer!=far.Surface.Part.Pointer&&hit.Distance>=first)next=MathF.Min(next,hit.Distance);
            if(ArmorPath.HollowReachable(first,far.Distance,next))pathHits.Add(far);
        }
        pathHits.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
        return result;
    }
    private readonly List<Pick> candidates=new();
    private readonly List<(VehicleDamagablePart Part,float Distance,Vector3 Normal,bool Volume,bool Interior)> route=new();
    internal float Required(ArmorBridge bridge,Vector3 origin,Vector3 direction,out float simulated)
    {
        simulated=float.NaN;candidates.Clear();route.Clear();
        pathLayers.Clear();pathVolumes.Clear();
        foreach(var hit in pathHits)
        {
            var s=hit.Surface;var rule=s.Rule;string volume="";bool interior=false;
            float cosine=MathF.Abs(Vector3.Dot(direction,hit.Normal));
            float cost=cosine<=1e-6f?float.PositiveInfinity:s.Thickness/cosine;
            if(s.VolumeGroup.Length>0)
            {
                if(pathVolumes.Contains(s.VolumeGroup))continue;
                if(bridge.VolumePath(s.Part,origin,direction,out float measured,out interior,out bool failed))
                {cost=measured;volume=s.VolumeGroup;pathVolumes.Add(volume);}
                else if(failed)return float.NaN;
            }
            // Conditional mount orientation belongs to its actual live axis;
            // Rule refresh reads transforms only, never synchronizes colliders.
            rule=bridge.Rule(s.Part);
            float entryDistance=bridge.DamageEntryDistance(s.Part,origin+direction*hit.Distance,direction);
            long owner=s.Part.Pointer.ToInt64();if(hit.FarWall)owner^=long.MinValue;
            bool exteriorOnly=(s.PathExterior||bridge.Additional(s.Part))&&!float.IsFinite(entryDistance);
            candidates.Add(hit);
            pathLayers.Add(new(owner,hit.Distance,cost,exteriorOnly||float.IsNaN(entryDistance),volume,interior,
                rule.Assembly,rule.Role,rule.FrontOnly,Vector3.Dot(direction,rule.Axis)<-.5f,
                rule.Oriented?bridge.EntryFacing(s.Part,origin+direction*hit.Distance,direction):Vector3.Dot(hit.Normal,rule.Axis),rule.Conditional,rule.Oriented,rule.Entity,bridge.AcceptBacking(s.Part,direction),entryDistance));
        }
        float required=path.Evaluate(pathLayers);
        if(!float.IsNaN(required)&&bridge.HasSimulation)
        {
            foreach(int i in path.Paid)
            {
                var hit=candidates[i];var layer=pathLayers[i];
                route.Add((hit.Surface.Part,hit.Distance,hit.Normal,layer.Volume.Length!=0,layer.Interior));
            }
            simulated=ArmorReadout.Round(bridge.Simulate(origin,direction,route));
        }
        return ArmorReadout.Round(required);
    }
    public void Dispose(){foreach(var mesh in owned)if(mesh!=null)UnityEngine.Object.Destroy(mesh);owned.Clear();if(Material!=null)UnityEngine.Object.Destroy(Material);if(SelectedMaterial!=null)UnityEngine.Object.Destroy(SelectedMaterial);}
}
