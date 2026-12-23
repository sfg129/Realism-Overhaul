using UnityEngine;

namespace ERRFO;

[Flags]
internal enum DebrisLanding
{
    None=0, Exterior=1, HullTop=2, TurretTop=4, HullInside=8, TurretInside=16
}

// Cold assembly policy only. Armor queries, steel geometry and driving filters
// are never modified by this policy.
internal static class DebrisLandingPolicy
{
    internal static DebrisLanding Layout(string id,bool turretMount)
    {
        if(id.StartsWith("M10WOLVERINE",StringComparison.Ordinal)||id is "M10ACHILLES" or "M36JACKSON")
            return DebrisLanding.Exterior|DebrisLanding.TurretTop|DebrisLanding.TurretInside|DebrisLanding.HullInside;
        if(id.Contains("STUART",StringComparison.Ordinal))return DebrisLanding.Exterior|DebrisLanding.HullTop;
        if(id is "M8SCOTT" or "M8GRAYHOUND" or "LVTA4" or "SDKFZ222" or "SDKFZ222CHN")
            return DebrisLanding.TurretInside|DebrisLanding.HullInside;
        if(id.StartsWith("SDKFZ",StringComparison.Ordinal)||id.StartsWith("LVT",StringComparison.Ordinal)||
            id.Contains("HALFTRACK",StringComparison.Ordinal)||id is "M7PRIEST" or "M15A1CGMC" or "MK28E1CGMC" or
            "DUKWMG" or "GMCCCKWOPENMG" or "GMCCCKWCAGEMG" or "JEEPWILLYSMG" or "M3A3RECCE" or "M45QUADMOUNT")
            return DebrisLanding.HullInside;
        return DebrisLanding.Exterior|(turretMount?DebrisLanding.TurretTop:DebrisLanding.HullTop);
    }
    internal static Transform? Turret(Transform root)
    {
        foreach(string path in new[]{"TurretData/TurretY","TurretPivot/Turret1","MainTurret/AxisY","MainTurret/Turret_Y","Turret","TurretScript/YAxis","AxisY"})
            if(root.Find(path) is {} t)return t;
        return null;
    }
    internal static bool Under(Transform source,Transform? parent)
    {
        if(parent==null)return false;
        for(int i=0;i<64&&source!=null;i++,source=source.parent)
            if(source.Pointer==parent.Pointer)return true;
        return false;
    }
    internal static DebrisLanding For(string id,TurretGun gun,Vehicle vehicle)
    {
        string normalized=GroundWeaponPolicy.Normalize(id);
        if(normalized is "GMCCCKWOPENMG" or "GMCCCKWCAGEMG"&&vehicle.transform.Find("CCKW/mg hole")!=null)
            return DebrisLanding.Exterior|DebrisLanding.HullTop|DebrisLanding.HullInside;
        return Layout(normalized,Under(gun.transform,Turret(vehicle.transform)));
    }
    internal static void ExcludeOriginals(Vehicle vehicle)
    {
        foreach(var c in vehicle.GetComponentsInChildren<Collider>(true))
            if(c!=null&&c.gameObject.layer!=MachineGunDebrisBudget.Layer&&!VehicleMotionFrames.IsDebrisSupport(c)&&!c.isTrigger&&
                !ArmorCollision.IsQueryOnly(c))DebrisContactExclusions.Exclude(c);
    }
    // Extent is evaluated per connected physical item, never over a whole
    // merged exterior mesh. Small handles/caps and low fenders do not qualify.
    internal static bool RunningGear(VehicleDamagablePart? part)=>part!=null&&(part.TryCast<VehicleDamageableTrackPart>()!=null||part.TryCast<VehicleDamageableWheelPart>()!=null);
    internal static bool LargeTop(float x,float z,float bottom,float roof)
        =>MathF.Max(x,z)>=.16f&&x*z>=.02f&&bottom>=roof-.16f;
    internal static bool Basic(DebrisLanding plan,bool turret,bool manual)
        =>(plan&DebrisLanding.Exterior)!=0||turret&&(plan&DebrisLanding.TurretInside)!=0||manual&&(plan&DebrisLanding.HullInside)!=0;
    internal static bool Top(DebrisLanding plan,bool turret)
        =>(plan&(turret?DebrisLanding.TurretTop:DebrisLanding.HullTop))!=0;
}

internal sealed partial class VehicleDebrisSurfaces
{
    internal DebrisLanding Landing {get;private set;}
    private DebrisLanding preparedLanding;
    private bool interiorOnly=>(Landing&DebrisLanding.Exterior)==0;
    private readonly HashSet<IntPtr> exteriorOnly=new(),optionalObjects=new();
    private static readonly Dictionary<string,Mesh> landingMeshes=new(StringComparer.Ordinal);
    private static int landingVertices;
    private readonly HashSet<IntPtr> nativeCopies=new(),lidIds=new();
    private sealed record LandingPart(int[] Corners,int[] Points,Vector3 Min,Vector3 Max);
    private sealed record LandingShape(Vector3[] V,int[] T,LandingPart[] Components);
    private static readonly Dictionary<IntPtr,LandingShape> componentCache=new();
    // Speculative work has its own budget. An unspawned vehicle must never
    // exhaust the live surface cache or cause another vehicle to lose a part.
    private static readonly Dictionary<IntPtr,(Mesh Source,LandingShape Shape)> preparedTops=new();
    private static int preparedVertices;
    private static int componentVertices;
    private readonly HashSet<SupportIdentity> supportKeys=new();
    private string landingId="";
    private readonly HashSet<IntPtr> interiorSources=new();
    private Transform? landingTurret;
    private TurretGun[] landingGuns=Array.Empty<TurretGun>();

    private void InitializeLanding(Vehicle owner)
    {landingId=GroundWeaponPolicy.Normalize(owner.gameObject.name);landingTurret=DebrisLandingPolicy.Turret(owner.transform);landingGuns=MountedMachineGunCases.DiscoverEmitters(owner).Select(row=>row.Gun).ToArray();}
    private bool MayBuildArmor(Transform marker)
    {
        if((Landing&DebrisLanding.Exterior)!=0&&marker.name.Contains("M10 counterweight",StringComparison.Ordinal))return true;
        if(landingId=="M7PRIEST"&&(marker.name.Contains("Hull upper side",StringComparison.Ordinal)||marker.name.Contains("Hull upper front",StringComparison.Ordinal)))return true;
        var model=VehicleMotionFrames.Source(marker);
        if(landingGuns.Any(g=>DebrisLandingPolicy.Under(model,g.transform)))return true;
        bool turret=DebrisLandingPolicy.Under(model,landingTurret);
        var part=marker.GetComponentInParent<VehicleDamagablePart>();
        if(DebrisLandingPolicy.RunningGear(part)){return false;}
        bool keep=part==null||ArmorViewerQueries.Category(part)==0?DebrisLandingPolicy.Basic(Landing,turret,false):DebrisLandingPolicy.Top(Landing,turret);
        if(!keep){}return keep;
    }
    private readonly record struct SupportIdentity(IntPtr Source,IntPtr Mesh,int Kind,int Direction,
        System.Numerics.Vector3 Center,System.Numerics.Vector3 Size,System.Numerics.Vector3 Position,System.Numerics.Vector3 Scale,System.Numerics.Quaternion Rotation,float Radius,float Height);
    private SupportIdentity SupportKey(Collider support)
    {
        static System.Numerics.Vector3 V(Vector3 v)=>new(v.x,v.y,v.z);
        var source=VehicleMotionFrames.SupportModel(support);var t=support.transform;
        IntPtr mesh=IntPtr.Zero;int kind=0,direction=0;System.Numerics.Vector3 center=default,size=default;float radius=0,height=0;
        if(support.TryCast<MeshCollider>() is {} m){kind=1;mesh=m.sharedMesh?.Pointer??IntPtr.Zero;}
        else if(support.TryCast<BoxCollider>() is {} b){kind=2;center=V(b.center);size=V(b.size);}
        else if(support.TryCast<CapsuleCollider>() is {} c){kind=3;center=V(c.center);radius=c.radius;height=c.height;direction=c.direction;}
        else if(support.TryCast<SphereCollider>() is {} sphere){kind=4;center=V(sphere.center);radius=sphere.radius;}
        var rotation=t.localRotation;
        return new(SupportSources.TryGetValue(support.Pointer,out var original)?original.Pointer:source.Pointer,mesh,kind,direction,center,size,V(t.localPosition),V(t.localScale),new(rotation.x,rotation.y,rotation.z,rotation.w),radius,height);
    }
    internal void SuspendLanding()
    {
        SetContacts(false);preparedLanding|=Landing;Landing=DebrisLanding.None;
    }
    internal void ExpandLanding(Vehicle owner,DebrisLanding requested)
    {
        Landing|=preparedLanding;
        var added=requested&~Landing;if(added==0)return;
        // Late native/camouflage assembly can introduce another valid mount.
        // Add the missing landing route, retaining every live support identity.
        var extra=new VehicleDebrisSurfaces(owner,added);
        foreach(var support in extra.Supports)
        {
            var key=extra.SupportKey(support);
            if(!supportKeys.Add(key)){VehicleMotionFrames.DiscardSupport(support);continue;}
            Supports.Add(support);
            if(extra.SupportSources.TryGetValue(support.Pointer,out var source))SupportSources[support.Pointer]=source;
            support.enabled=ContactsEnabled;VehicleMotionFrames.SupportEnabled(support,ContactsEnabled);
        }
        foreach(var c in extra.Replaced)if(!Replaced.Any(x=>x.Pointer==c.Pointer))Replaced.Add(c);
        Landing|=requested;Hatch??=extra.Hatch;CacheBounds(owner);
    }
    private void ApplyLanding(Vehicle owner)
    {
        var root=owner.transform;var turret=landingTurret;
        var inverse=root.worldToLocalMatrix;
        float hullRoof=float.NegativeInfinity,turretRoof=float.NegativeInfinity;
        var emitters=landingGuns;
        // Roof anchors come from real primary armor bounds, not WT coordinates.
        foreach(var support in Supports)
        {
            if(!SupportSources.TryGetValue(support.Pointer,out var source))continue;
            string label=source.name;
            bool tr=DebrisLandingPolicy.Under(VehicleMotionFrames.SupportModel(support),turret);
            if(!(label.Contains(tr?"Turret roof":"Hull roof",StringComparison.OrdinalIgnoreCase)))continue;
            var b=ShapeBounds(support,inverse);
            if(tr)turretRoof=MathF.Max(turretRoof,b.center.y);else hullRoof=MathF.Max(hullRoof,b.center.y);
        }
        // Older layouts have lightweight hand-fitted decks instead of named
        // roof plates. Use main shell bounds only as their conservative anchor.
        if(!float.IsFinite(hullRoof))hullRoof=BasicRoof(false);
        if(!float.IsFinite(turretRoof))turretRoof=BasicRoof(true);
        for(int i=Supports.Count-1;i>=0;i--)
        {
            var support=Supports[i];var model=VehicleMotionFrames.SupportModel(support);
            bool tr=DebrisLandingPolicy.Under(model,turret);
            var source=SupportSources.GetValueOrDefault(support.Pointer);
            bool gun=emitters.Any(g=>DebrisLandingPolicy.Under(model,g.transform));
            bool manual=source==null||source!=null&&interiorSources.Contains(source.Pointer);
            bool basic=!optionalObjects.Contains(support.Pointer)&&(manual||source!.GetComponentInParent<VehicleDamagablePart>() is {} part&&ArmorViewerQueries.Category(part)==0);
            string label=source?.name??support.gameObject.name;
            if(label.Contains("M10 counterweight",StringComparison.Ordinal)&&(Landing&DebrisLanding.Exterior)!=0)basic=true;
            if(label.Contains("separate skirt",StringComparison.OrdinalIgnoreCase))basic=false;
            bool priestWall=landingId=="M7PRIEST"&&source!=null&&
                (label.Contains("Hull upper side",StringComparison.Ordinal)||label.Contains("Hull upper front",StringComparison.Ordinal));
            if(priestWall&&support.TryCast<MeshCollider>() is {} wall&&wall.sharedMesh!=null)
            {
                var clipped=SelectPriestInterior(wall.sharedMesh,inverse*VehicleMotionFrames.SupportMatrix(support));
                if(clipped!=null){RoofMeshCache.Bind(wall,clipped);manual=true;}else basic=false;
            }
            bool keep=gun||basic&&DebrisLandingPolicy.Basic(Landing,tr,manual)&&(!interiorOnly||!exteriorOnly.Contains(support.Pointer));
            // Detailed meshes for ordinary fittings can contain dozens of
            // disconnected objects. Select the large roof objects separately.
            if(!keep&&!basic&&DebrisLandingPolicy.Top(Landing,tr))
            {
                if(support.TryCast<MeshCollider>() is {} mesh&&mesh.sharedMesh!=null)
                {
                    var original=mesh.sharedMesh;
                    var selected=SelectTop(original,inverse*VehicleMotionFrames.SupportMatrix(support),tr?turretRoof:hullRoof);
                    if(selected!=null){RoofMeshCache.Bind(mesh,selected);keep=true;}
                }
                else
                {
                    var b=ShapeBounds(support,inverse);
                    keep=DebrisLandingPolicy.LargeTop(b.size.x,b.size.z,b.min.y,tr?turretRoof:hullRoof);
                }
            }
            if(keep)
            {
                supportKeys.Add(SupportKey(support));
                continue;
            }
            SupportSources.Remove(support.Pointer);Supports.RemoveAt(i);
            VehicleMotionFrames.DiscardSupport(support);        }
        if(Hatch is {} hatch)Hatch=hatch with{RoofSupports=HatchCopies(hatch.Roof),InteriorSupports=HatchCopies(hatch.Interior)};
        DebrisLandingPolicy.ExcludeOriginals(owner);
        float BasicRoof(bool tr)
        {
            float y=float.NegativeInfinity;
            foreach(var c in Supports)
                if(SupportSources.TryGetValue(c.Pointer,out var s)&&s.GetComponent<VehicleDamagablePart>() is {} p&&
                    ArmorViewerQueries.Category(p)==0&&DebrisLandingPolicy.Under(VehicleMotionFrames.SupportModel(c),turret)==tr)
                    y=MathF.Max(y,ShapeBounds(c,inverse).max.y);
            return float.IsFinite(y)?y:0;
        }
    }
    private Collider[] HatchCopies(Collider? original)
    {
        if(original==null)return Array.Empty<Collider>();
        var originalMesh=original.TryCast<MeshCollider>()?.sharedMesh;
        return Supports.Where(c=>SupportSources.TryGetValue(c.Pointer,out var source)&&
            (source.Pointer==original.Pointer||originalMesh!=null&&source.TryCast<MeshCollider>()?.sharedMesh?.Pointer==originalMesh.Pointer)).ToArray();
    }
    private static Bounds ShapeBounds(Collider c,Matrix4x4 toRoot)
    {
        Bounds b=c.TryCast<MeshCollider>() is {} m&&m.sharedMesh!=null?m.sharedMesh.bounds:
            c.TryCast<BoxCollider>() is {} box?new(box.center,box.size):
            c.TryCast<CapsuleCollider>() is {} cap?new(cap.center,Vector3.one*MathF.Max(cap.height,cap.radius*2)):
            c.TryCast<SphereCollider>() is {} sphere?new(sphere.center,Vector3.one*sphere.radius*2):default;
        return GroundArmorQueryBatch.WorldBounds(toRoot*VehicleMotionFrames.SupportMatrix(c),b);
    }
    private static bool CanPrepareTop(IntPtr id,int count)
        =>count>0&&!componentCache.ContainsKey(id)&&!preparedTops.ContainsKey(id)&&
            preparedTops.Count<2048&&preparedVertices+count<=500000;
    internal static void WarmTop(Mesh mesh,float[][] points,int[][] faces)
    {
        if(!CanPrepareTop(mesh.Pointer,points.Length)||faces.Length==0)return;
        WarmDetail(mesh,points.Select(p=>new Vector3(p[0],p[1],p[2])).ToArray(),faces.SelectMany(t=>t).ToArray());
    }
    internal static void WarmDetail(Mesh mesh,Vector3[] v,int[] t)
    {
        if(!CanPrepareTop(mesh.Pointer,v.Length))return;
        preparedTops.Add(mesh.Pointer,(mesh,SplitTop(v,t)));preparedVertices+=v.Length;
    }
    private static LandingShape SplitTop(Vector3[] v,int[] t)
    {
        var groups=DebrisComponentSelection.Components(v.Select(p=>(p.x,p.y,p.z)).ToArray(),t);
        var parts=new LandingPart[groups.Count];
        for(int i=0;i<parts.Length;i++)
        {
            var corners=groups[i];
            var points=corners.Select(k=>t[k]).Distinct().ToArray();
            Vector3 min=v[points[0]],max=min;
            foreach(int index in points)
            {
                var p=v[index];
                min=new(MathF.Min(min.x,p.x),MathF.Min(min.y,p.y),MathF.Min(min.z,p.z));
                max=new(MathF.Max(max.x,p.x),MathF.Max(max.y,p.y),MathF.Max(max.z,p.z));
            }
            parts[i]=new(corners,points,min,max);
        }
        return new(v,t,parts);
    }
    private static Vector3 Project(in Matrix4x4 m,Vector3 p)=>new(
        m.m00*p.x+m.m01*p.y+m.m02*p.z+m.m03,
        m.m10*p.x+m.m11*p.y+m.m12*p.z+m.m13,
        m.m20*p.x+m.m21*p.y+m.m22*p.z+m.m23);
    private static bool IsTop(LandingShape shape,LandingPart part,Matrix4x4 m,float roof)
    {
        float x,z,bottom;
        if(m.m01==0&&m.m02==0&&m.m10==0&&m.m12==0&&m.m20==0&&m.m21==0)
        {
            var a=Project(in m,part.Min);var b=Project(in m,part.Max);
            x=MathF.Abs(b.x-a.x);z=MathF.Abs(b.z-a.z);bottom=MathF.Min(a.y,b.y);
        }
        else
        {
            // A rotated component's box can enclose empty space. Measure the
            // actual vertices once each, never the corners of that box.
            float x0=float.PositiveInfinity,z0=x0,x1=-x0,z1=-x0;bottom=x0;
            foreach(int index in part.Points)
            {
                var p=Project(in m,shape.V[index]);
                x0=MathF.Min(x0,p.x);x1=MathF.Max(x1,p.x);z0=MathF.Min(z0,p.z);z1=MathF.Max(z1,p.z);
                bottom=MathF.Min(bottom,p.y);
            }
            x=x1-x0;z=z1-z0;
        }
        // Reproduce Unity Bounds rounding at eligibility thresholds.
        if(MathF.Abs(MathF.Max(x,z)-.16f)<.0001f||MathF.Abs(x*z-.02f)<.0001f||MathF.Abs(bottom-roof+.16f)<.0001f)
        {
            bool first=true;Bounds bounds=default;
            foreach(int index in part.Corners)
            {
                var p=m.MultiplyPoint3x4(shape.V[shape.T[index]]);
                if(first){bounds=new(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
            }
            x=bounds.size.x;z=bounds.size.z;bottom=bounds.min.y;
        }
        return DebrisLandingPolicy.LargeTop(x,z,bottom,roof);
    }
    private static Mesh? SelectTop(Mesh mesh,Matrix4x4 toRoot,float roof)
    {
        var id=mesh.Pointer;
        if(!componentCache.TryGetValue(id,out var geometry))
        {
            if(componentCache.Count>=2048)return null;
            if(preparedTops.Remove(id,out var warm))preparedVertices-=warm.Shape.V.Length;
            if(warm.Source!=null&&warm.Source.Pointer==id)geometry=warm.Shape;
            else
            {
                var raw=ArmorMotionBatch.ReadLanding(mesh);
                if(raw.V.Length==0||raw.T.Length==0||componentVertices+raw.V.Length>2000000)return null;
                geometry=SplitTop(raw.V,raw.T);
            }
            if(componentVertices+geometry.V.Length>2000000)return null;
            RoofMeshCache.Keep(mesh);
            componentCache[id]=geometry;componentVertices+=geometry.V.Length;
        }
        var v=geometry.V;var t=geometry.T;
        if(geometry.Components.Length==1)return IsTop(geometry,geometry.Components[0],toRoot,roof)?mesh:null;
        var selected=new List<int>();
        for(int i=0;i<geometry.Components.Length;i++)
            if(IsTop(geometry,geometry.Components[i],toRoot,roof))selected.Add(i);
        if(selected.Count==0)return null;if(selected.Count==geometry.Components.Length)return mesh;
        // Component order is fixed for this mesh. Avoid serializing every
        // triangle corner on repeat spawns of the same model/skin.
        string key=id+":"+string.Join(',',selected);
        if(landingMeshes.TryGetValue(key,out var cached)&&cached!=null)return cached;
        var chosen=new List<int>();
        foreach(int part in selected)chosen.AddRange(geometry.Components[part].Corners);
        chosen.Sort();
        // Bounded cold asset cache. Never fall back to the full exterior mesh.
        if(landingMeshes.Count>=2048||landingVertices+v.Length>1000000){return null;}
        var map=new Dictionary<int,int>();var points=new List<Vector3>();var indicesOut=new int[chosen.Count];
        for(int i=0;i<chosen.Count;i++)
        {int original=t[chosen[i]];if(!map.TryGetValue(original,out int index)){map[original]=index=points.Count;points.Add(v[original]);}indicesOut[i]=index;}
        var result=new Mesh{name="ERRFO landing objects "+mesh.name,vertices=points.ToArray(),triangles=indicesOut};
        result.RecalculateBounds();RoofMeshCache.TriangleMesh(result);
        landingVertices+=points.Count;landingMeshes.Add(key,result);return result;
    }
    internal static void ClearLandingCache()
    {
        foreach(var mesh in landingMeshes.Values)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
        preparedTops.Clear();preparedVertices=0;
        landingMeshes.Clear();landingVertices=0;componentCache.Clear();componentVertices=0;
    }
    internal void RefreshLids(Vehicle owner)
    {
        bool changed=false;
        foreach(var marker in owner.GetComponentsInChildren<Transform>(true))
        {
            if(marker.name!="ERRFO deferred debris lid"||lidIds.Contains(marker.Pointer))continue;
            var leaf=marker.parent;if(leaf==null)continue;
            bool turret=DebrisLandingPolicy.Under(leaf,landingTurret);
            if(!DebrisLandingPolicy.Basic(Landing,turret,true))continue;
            var mesh=leaf.GetComponent<MeshFilter>()?.sharedMesh;if(mesh==null)continue;
            var bounds=mesh.bounds;if(bounds.size.sqrMagnitude>1.5f)continue;
            var box=AddBox(leaf,bounds.center,Vector3.Max(bounds.size,Vector3.one*.025f),Quaternion.identity);
            Supports.Add(box);lidIds.Add(marker.Pointer);supportKeys.Add(SupportKey(box));
            box.enabled=ContactsEnabled;VehicleMotionFrames.SupportEnabled(box,ContactsEnabled);changed=true;
        }
        if(changed)CacheBounds(owner);
    }
    private static Mesh? SelectPriestInterior(Mesh source,Matrix4x4 toRoot)
    {
        // The clipping planes are in vehicle space. Equal meshes under different
        // relative transforms cannot share the clipped result.
        string key="priest/"+source.Pointer+"/"+source.GetInstanceID()+"/"+
            string.Join("/",Enumerable.Range(0,12).Select(i=>BitConverter.SingleToInt32Bits(toRoot.get_Item(i/4,i%4))));
        if(landingMeshes.TryGetValue(key,out var cached)&&cached!=null){return cached;}
        // The measured M7 fighting floor is 2.51 x 2.57 m around (0,1.01,.24).
        // Keep its real side/front wall faces only, without the engine deck.
        var (v,t)=ArmorMotionBatch.ReadLanding(source);var output=new List<Vector3>();var triangles=new List<int>();
        var inverse=toRoot.inverse;
        for(int i=0;i<t.Length;i+=3)
        {
            var polygon=new List<Vector3>{toRoot.MultiplyPoint3x4(v[t[i]]),toRoot.MultiplyPoint3x4(v[t[i+1]]),toRoot.MultiplyPoint3x4(v[t[i+2]])};
            foreach(var plane in new[]{(1,.95f,1),(2,-1.05f,1),(2,1.60f,-1),(0,-1.35f,1),(0,1.35f,-1)})
            {
                if(polygon.Count==0)break;var clipped=new List<Vector3>();var previous=polygon[^1];float pd=(previous[plane.Item1]-plane.Item2)*plane.Item3;
                foreach(var point in polygon)
                {
                    float d=(point[plane.Item1]-plane.Item2)*plane.Item3;
                    if((d>=0)!=(pd>=0))clipped.Add(previous+(point-previous)*(pd/(pd-d)));
                    if(d>=0)clipped.Add(point);previous=point;pd=d;
                }
                polygon=clipped;
            }
            for(int j=1;j+1<polygon.Count;j++)
            {int start=output.Count;output.Add(inverse.MultiplyPoint3x4(polygon[0]));output.Add(inverse.MultiplyPoint3x4(polygon[j]));output.Add(inverse.MultiplyPoint3x4(polygon[j+1]));triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);}
        }
        if(triangles.Count==0||landingMeshes.Count>=2048||landingVertices+output.Count>1000000)return null;
        var mesh=new Mesh{name="ERRFO Priest inner walls",vertices=output.ToArray(),triangles=triangles.ToArray()};mesh.RecalculateBounds();RoofMeshCache.TriangleMesh(mesh);
        landingMeshes[key]=mesh;landingVertices+=output.Count;return mesh;
    }
    private void OptionalBox(Transform frame,Vector3 center,Vector3 size,Quaternion? rotation=null)
    {int before=Supports.Count;Box(frame,center,size,rotation);if(Supports.Count>before)optionalObjects.Add(Supports[^1].Pointer);}
    private void ExteriorBox(Transform frame,Vector3 center,Vector3 size,Quaternion? rotation=null)
    {int before=Supports.Count;Box(frame,center,size,rotation);if(Supports.Count>before)exteriorOnly.Add(Supports[^1].Pointer);}
    private void NativeBasic(Vehicle owner)
    {
        if(interiorOnly||(Landing&DebrisLanding.TurretInside)!=0||GroundArmorGeometry.SurfaceApplied(owner))return;
        string id=GroundWeaponPolicy.Normalize(owner.gameObject.name);
        var replaced=new HashSet<IntPtr>(Replaced.Select(c=>c.Pointer));
        foreach(var c in owner.GetComponentsInChildren<Collider>(true))
        {
            if(c==null||c.gameObject.layer==MachineGunDebrisBudget.Layer||VehicleMotionFrames.IsDebrisSupport(c)||c.isTrigger||ArmorCollision.IsQueryOnly(c)||
                c.TryCast<WheelCollider>()!=null||replaced.Contains(c.Pointer))continue;
            if((id.StartsWith("M10",StringComparison.Ordinal)||id=="M36JACKSON")&&DebrisLandingPolicy.Under(c.transform,DebrisLandingPolicy.Turret(owner.transform)))continue;
            var part=c.GetComponentInParent<VehicleDamagablePart>();
            if(part==null||DebrisLandingPolicy.RunningGear(part)||ArmorViewerQueries.Category(part)!=0)continue;
            // Preserve the ordinary native basic hull only where no fitted
            // replacement claimed it; do not copy solid open-compartment caps.
            CloneNative(c);
        }
    }
    private void NativeGuns(Vehicle owner)
    {
        if(landingId.StartsWith("LVT4",StringComparison.Ordinal))
            foreach(var c in owner.GetComponentsInChildren<Collider>(true))
            {
                if(c==null||c.gameObject.layer==MachineGunDebrisBudget.Layer||VehicleMotionFrames.IsDebrisSupport(c)||c.isTrigger||ArmorCollision.IsQueryOnly(c))continue;
                for(var p=c.transform;p!=null&&p.Pointer!=owner.transform.Pointer;p=p.parent)
                    if(p.name.Contains("ramp",StringComparison.OrdinalIgnoreCase)){interiorSources.Add(c.Pointer);CloneNative(c);break;}
            }
        foreach(var gun in landingGuns)
            foreach(var c in gun.GetComponentsInChildren<Collider>(true))
                if(c!=null&&c.gameObject.layer!=MachineGunDebrisBudget.Layer&&!c.isTrigger&&!VehicleMotionFrames.IsDebrisSupport(c)&&!ArmorCollision.IsQueryOnly(c)&&c.TryCast<WheelCollider>()==null)CloneNative(c);
    }
    private void CloneNative(Collider source)
    {
        if(!nativeCopies.Add(source.Pointer))return;
        var obj=CreateSurface(source.transform,Vector3.zero,Quaternion.identity);Collider? target=null;
        try
        {
            if(source.TryCast<MeshCollider>() is {} mesh&&mesh.sharedMesh!=null)
            {var c=obj.AddComponent<MeshCollider>();target=c;c.enabled=false;VehicleMotionFrames.AttachSupport(c);c.cookingOptions=RoofMeshCache.Cooking;c.convex=mesh.convex;c.sharedMesh=mesh.sharedMesh;}
            else if(source.TryCast<BoxCollider>() is {} box){var c=obj.AddComponent<BoxCollider>();c.center=box.center;c.size=box.size;target=c;}
            else if(source.TryCast<CapsuleCollider>() is {} capsule){var c=obj.AddComponent<CapsuleCollider>();c.center=capsule.center;c.radius=capsule.radius;c.height=capsule.height;c.direction=capsule.direction;target=c;}
            else if(source.TryCast<SphereCollider>() is {} sphere){var c=obj.AddComponent<SphereCollider>();c.center=sphere.center;c.radius=sphere.radius;target=c;}
            if(target==null){UnityEngine.Object.Destroy(obj);return;}
            target.sharedMaterial=source.sharedMaterial;target.contactOffset=source.contactOffset;EnableSurface(target);Supports.Add(target);SupportSources[target.Pointer]=source;
        }
        catch{if(target!=null)VehicleMotionFrames.DiscardSupport(target);else UnityEngine.Object.Destroy(obj);throw;}
    }
}

// Pure cold component topology: coordinate welding joins duplicated render
// vertices, but disconnected objects are not joined by overlapping AABBs.
internal static class DebrisComponentSelection
{
    internal static List<int[]> Components((float X,float Y,float Z)[] v,int[] triangles)
    {
        int[] parent=Enumerable.Range(0,v.Length).ToArray();
        int Find(int i){while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;}
        void Union(int a,int b){a=Find(a);b=Find(b);if(a!=b)parent[b]=a;}
        var weld=new Dictionary<(long,long,long),int>();
        for(int i=0;i<v.Length;i++)
        {
            var p=v[i];var key=((long)Math.Round(p.X*100000),(long)Math.Round(p.Y*100000),(long)Math.Round(p.Z*100000));
            if(weld.TryGetValue(key,out int old))Union(i,old);else weld[key]=i;
        }
        for(int i=0;i<triangles.Length;i+=3){Union(triangles[i],triangles[i+1]);Union(triangles[i],triangles[i+2]);}
        var groups=new Dictionary<int,List<int>>();
        for(int i=0;i<triangles.Length;i+=3)
        {int root=Find(triangles[i]);if(!groups.TryGetValue(root,out var list))groups[root]=list=new();list.Add(i);list.Add(i+1);list.Add(i+2);}
        return groups.Values.Select(g=>g.ToArray()).ToList();
    }
}

internal static partial class VehicleMotionFrames
{
    internal static bool IsDebrisSupport(Collider c)=>shapes.TryGetValue(c.Pointer,out var b)&&b.Frame.Kind==Role.Debris;
    internal static Transform SupportModel(Collider support)
        =>shapes.TryGetValue(support.Pointer,out var b)?b.Basis?.Model??b.Source:support.transform.parent;
    internal static void DiscardSupport(Collider support)
    {
        var pointer=support.Pointer;
        if(shapes.TryGetValue(pointer,out var b)&&b.Frame.Kind==Role.Debris)
        {
            shapes.Remove(pointer);
            bool enabled=shapeEnabled.Remove(pointer,out var active)&&active;
            b.Shapes.Remove(support);if(enabled){b.EnabledShapes--;b.Frame.Demand--;}
            if(supportIds.Remove(pointer,out var id))DebrisContactBatch.UnregisterSupport(b.Frame.Owner.Pointer,id);
            if(owners.TryGetValue(b.Frame.Owner.Pointer,out var owner))
            {
                if(b.Shapes.Count==0){b.Frame.Bindings.Remove(b);RetireBinding(owner,b.Frame,b);}
                if(b.Frame.Bindings.Count==0){int index=owner.Frames.IndexOf(b.Frame);if(index>=0)RetireFrame(owner,b.Frame,index);}
            }
        }
        support.enabled=false;UnityEngine.Object.Destroy(support.gameObject);
    }
}
