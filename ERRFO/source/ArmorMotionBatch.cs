using System.Diagnostics;
using System.Security.Cryptography;
using UnityEngine;
using N=System.Numerics;
namespace ERRFO;

// All registered vehicle armor. Physical meshes are merged, logical parts and
// their original meshes remain available for damage, preview and continuation.
// Activity-source boundaries are never crossed; turret/gun/hatches therefore
// remain independently movable. No physics contact hull is changed.
internal static partial class ArmorMotionBatch
{
    internal sealed record Member(MeshCollider Collider,Mesh Mesh,int Id,GameObject Object,Bounds Bounds,N.Matrix4x4 Local);
    private sealed record Asset(Mesh Mesh,ArmorBatchTree Tree,int Vertices)
    {internal long LastUse;}
    private const int MaxAssets=256,MaxCachedVertices=2000000,MaxCachedTriangles=1000000;
    private static int cachedVertices,cachedTriangles;
    private static long assetClock;
    internal sealed class Group
    {
        internal readonly VehicleMotionFrames.Binding Binding;
        internal readonly Vehicle Owner;
        internal readonly MeshCollider Physical;
        internal readonly Member[] Members;
        internal readonly ArmorBatchTree Tree;
        internal readonly ArmorBatchTree.Contact[] Hits;
        internal readonly bool[] SphereHits;
        internal int HitsBusy;
        internal int SphereBusy;
        internal readonly int Id;
        internal readonly int Layer;
        internal readonly IntPtr PhysicalObject;
        internal readonly Bounds LocalBounds;
        internal readonly string VehicleName,SourceName;
        internal readonly HashSet<IntPtr> CloneKeys=new();
        internal readonly List<UnityEngine.Object> CloneRoots=new();
        internal bool Retired;
        internal Group(Vehicle owner,VehicleMotionFrames.Binding binding,MeshCollider physical,Member[] members,ArmorBatchTree tree)
        {Owner=owner;VehicleName=GroundArmorGeometry.LayoutRoot(owner);SourceName=binding.Source.name;Binding=binding;Physical=physical;Members=members;Tree=tree;Hits=new ArmorBatchTree.Contact[members.Length];SphereHits=new bool[members.Length];Id=physical.GetInstanceID();PhysicalObject=physical.gameObject.Pointer;Layer=physical.gameObject.layer;LocalBounds=physical.sharedMesh.bounds;}
    }
    private static readonly Dictionary<VehicleMotionFrames.Binding,Group> groups=new();
    private static readonly Dictionary<int,Group> physicalIds=new();
    private static readonly Dictionary<IntPtr,Group> physicalPointers=new();
    private static readonly Dictionary<IntPtr,(Group Group,int Member)> logical=new();
    private static readonly Dictionary<IntPtr,(Group Group,int Member)> objects=new();
    private static readonly Dictionary<IntPtr,List<Group>> cloneSources=new();
    private static readonly Dictionary<string,Asset> assets=new(StringComparer.Ordinal);
    private static bool allowed,failed;
    private static int activeLayers;
    private static readonly int[] layerUses=new int[32];
    private static void AddLayer(int layer)
    {
        if(++layerUses[layer]==1)activeLayers|=1<<layer;
    }
    private static void RemoveLayer(int layer)
    {
        if(--layerUses[layer]==0)activeLayers&=~(1<<layer);
    }
    internal static int ActiveLayerMask=>activeLayers;
    private static int reportedJobLayers;
    internal static int Count=>groups.Count;
    internal static bool Physical(int id,out Group group)=>physicalIds.TryGetValue(id,out group!);
    internal static bool Physical(IntPtr pointer,out Group group)=>physicalPointers.TryGetValue(pointer,out group!);
    internal static bool Logical(IntPtr pointer,out Group group,out int index)
    {if(logical.TryGetValue(pointer,out var value)){group=value.Group;index=value.Member;return true;}group=null!;index=-1;return false;}
    internal static bool CanPreload=>allowed&&!failed;
    internal static void Initialize()
    {
        ArmorBatchNative.WatchJobs();
        allowed=true;
        Plugin.Logger.LogInfo("ARMOR MOTION MERGE: all registered vehicle armor; enabled="+allowed+"; cold per-source surface/index merge; native contacts and logical identities retained; incompatible queries stay original.");
    }
    // The roof installation switches this individual sheet off after Finish.
    // Do not retire the entire turret batch along with the stationary lid.
    internal static bool IndependentLid(string name)=>name is
        GroundArmorGeometry.Prefix+"cupola lid" or GroundArmorGeometry.Prefix+"III cupola lid" or GroundArmorGeometry.Prefix+"IV cupola lid";
    internal static void Finish(Vehicle owner)
    {
        if(!allowed||failed)return;
        var scene=owner.gameObject.scene;
        if(!scene.IsValid()||!scene.isLoaded){return;} // Never empty a prefab's meshes.
        try
        {
            var sources=VehicleMotionFrames.ArmorBindings(owner).ToArray();

            foreach(var binding in sources)
            {
                if(groups.ContainsKey(binding)){continue;}
                if(binding.View==null){continue;}
                float determinant=binding.View.localToWorldMatrix.determinant;
                if(!float.IsFinite(determinant)||determinant<=1e-10f){continue;}
                var eligible=new List<MeshCollider>();
                foreach(var c in binding.View.GetComponentsInChildren<MeshCollider>(true))
                {
                    if(c==null||!c.enabled||c.convex||!ArmorCollision.IsQueryOnly(c)||!GroundArmorQueryBatch.BoundsFor(c,out _)){continue;}
                    if(c.sharedMesh is not {} sourceMesh||!GroundArmorQueryBatch.RegisteredMesh(sourceMesh)){continue;}
                    if(c.transform.parent?.Pointer!=binding.ViewId){continue;}
                    if(!c.gameObject.activeSelf||IndependentLid(c.gameObject.name)){continue;}
                    if(c.GetComponent<VehicleDamagablePart>() is not {} part||part.TryCast<VehicleDamagableDetachablePart>()!=null){continue;}
                    // Multiple sheet colliders can share one damage/activity
                    // owner; retain each collider's distinct identity.
                    bool known=true;
                    foreach(var script in c.GetComponents<MonoBehaviour>())
                    {
                        if(ArmorBatchMarkerPolicy.Allowed(script))continue;
                        known=false;break;
                    }
                    if(!known)continue;
                    eligible.Add(c);
                }
                // Preserve source activity and layer/trigger filtering exactly.
                // Small leftover sets stay on the original route.
                if(eligible.Count<2){continue;}
                // One batch per binding: choose its largest compatible filter
                // set. Other sets keep their original shapes and identities.
                var filter=eligible.GroupBy(c=>(Layer:c.gameObject.layer,Trigger:c.isTrigger)).OrderByDescending(g=>g.Count()).First().Key;
                int layer=filter.Layer;bool trigger=filter.Trigger;
                eligible.RemoveAll(c=>c.gameObject.layer!=layer||c.isTrigger!=trigger);
                if(eligible.Count<2){continue;}
                if((ArmorBatchJobs.SeenMask&(1<<layer))!=0)
                {
                    if((reportedJobLayers&(1<<layer))==0)
                    {
                        reportedJobLayers|=1<<layer;
                        Compatibility.Report("ArmorMotionBatch",owner.gameObject.name,"DEFERRED",$"batch jobs can see armor layer={layer}; jobMask=0x{ArmorBatchJobs.SeenMask:X8}; original meshes retained");
                    }
                    continue;
                }
                if(!ArmorBatchNative.Ensure())return;
                Build(owner,binding,eligible);
            }
        }
        catch(Exception error){Failed(error);}
    }
    private static N.Vector3 V(Vector3 v)=>new(v.x,v.y,v.z);
    internal static N.Matrix4x4 M(Matrix4x4 m)=>new(m.m00,m.m10,m.m20,m.m30,m.m01,m.m11,m.m21,m.m31,m.m02,m.m12,m.m22,m.m32,m.m03,m.m13,m.m23,m.m33);
    private static bool FitsCache(int count,int vertices,int triangles,int addedVertices,int addedTriangles)
        =>count>=0&&count<MaxAssets&&vertices>=0&&triangles>=0&&addedVertices>0&&addedTriangles>0
            &&addedVertices<=MaxCachedVertices-vertices&&addedTriangles<=MaxCachedTriangles-triangles;
    private static bool UnusedAsset(out string key,out Asset? candidate)
    {
        key="";candidate=null;
        foreach(var row in assets)
        {
            bool used=false;
            foreach(var group in groups.Values)if(ReferenceEquals(group.Tree,row.Value.Tree)){used=true;break;}
            if(!used&&(candidate==null||row.Value.LastUse<candidate.LastUse)){key=row.Key;candidate=row.Value;}
        }
        return candidate!=null;
    }
    private static bool ReserveAsset(int vertices,int triangles)
    {
        if(vertices>MaxCachedVertices||triangles>MaxCachedTriangles||vertices<=0||triangles<=0)return false;
        while(!FitsCache(assets.Count,cachedVertices,cachedTriangles,vertices,triangles))
        {
            if(!UnusedAsset(out var key,out var unused))return false;
            assets.Remove(key);cachedVertices-=unused!.Vertices;cachedTriangles-=unused.Tree.Triangles.Length;
            if(unused.Mesh!=null)UnityEngine.Object.Destroy(unused.Mesh);        }
        return true;
    }
    private static void Build(Vehicle owner,VehicleMotionFrames.Binding binding,List<MeshCollider> colliders)
    {
        var members=new Member[colliders.Count];
        var input=new BuildInput[colliders.Count];using var snapshots=MeshReadBatch.Rent();
        for(int i=0;i<colliders.Count;i++)
        {
            var c=colliders[i];var mesh=c.sharedMesh??throw new InvalidDataException("Batch mesh missing");
            var transform=c.transform;
            var matrix=Matrix4x4.TRS(transform.localPosition,transform.localRotation,transform.localScale);
            if(!float.IsFinite(matrix.determinant)||matrix.determinant<=1e-10f)throw new InvalidDataException("Mirrored/singular batch source");
            var geometry=snapshots.Read(mesh);
            input[i]=new(geometry,matrix);
            members[i]=new(c,mesh,c.GetInstanceID(),c.gameObject,mesh.bounds,M(matrix));
        }
        string? templateTag=null;
        if(GroundArmorQueryBatch.BoundsFor(colliders[0],out var sourceBounds)&&sourceBounds.TemplatePath is {} sourcePath)
            templateTag=TemplateTag(GroundArmorGeometry.LayoutRoot(owner),sourcePath,colliders[0].isTrigger);
        var asset=PrepareAsset(input,false,templateTag);if(asset==null)return;
        const string label="ERRFO motion query batch";
        var obj=ArmorNodePool.Rent(label,binding.Frame.Root,out var spare)??M4SplitHatch.Child(label,binding.Frame.Root);
        obj.SetActive(false);obj.layer=colliders[0].gameObject.layer;
        // Mesh/BVH coordinates are relative to the logical view. Preserve its
        // authored local pose under the physical carrier without moving owners.
        binding.View.GetLocalPositionAndRotation(out var localPosition,out var localRotation);
        obj.transform.SetLocalPositionAndRotation(localPosition,localRotation);obj.transform.localScale=binding.View.localScale;
        Group? group=null;
        try
        {
            var physical=spare??obj.AddComponent<MeshCollider>();physical.enabled=false;physical.convex=false;
            physical.cookingOptions=MeshColliderCookingOptions.None;physical.sharedMesh=asset.Mesh;physical.isTrigger=colliders[0].isTrigger;
            physical.sharedMaterial=colliders[0].sharedMaterial;ArmorCollision.QueryOnly(physical);
            group=new(owner,binding,physical,members,asset.Tree);
            void CloneKey(UnityEngine.Object obj)
            {
                var pointer=obj.Pointer;
                if(!group.CloneKeys.Add(pointer))return;
                group.CloneRoots.Add(obj);
                if(!cloneSources.TryGetValue(pointer,out var list))cloneSources.Add(pointer,list=new());list.Add(group);
            }
            var visitedNodes=new HashSet<IntPtr>();
            void CloneNode(Transform transform)
            {
                if(!visitedNodes.Add(transform.Pointer))return;
                CloneKey(transform.gameObject);
                foreach(var component in transform.GetComponents<Component>())if(component!=null)CloneKey(component);
            }
            for(Transform? p=physical.transform;p!=null;p=p.parent)CloneNode(p);
            for(Transform? p=binding.Source;p!=null;p=p.parent)CloneNode(p);
            foreach(var member in members)CloneNode(member.Collider.transform);
            // Substitute only after the complete mesh, BVH and identity tables exist.
            ArmorBatchNative.Mutating=true;
            try
            {
                foreach(var m in members)m.Collider.sharedMesh=null;
                VehicleMotionFrames.ArmBatch(binding.Frame);
                groups.Add(binding,group);binding.Frame.PhysicalBatches++;AddLayer(group.Layer);
                physicalIds.Add(group.Id,group);physicalPointers.Add(physical.Pointer,group);
                objects.Add(group.PhysicalObject,(group,-1));
                for(int i=0;i<members.Length;i++){logical.Add(members[i].Collider.Pointer,(group,i));objects.TryAdd(members[i].Object.Pointer,(group,i));}
                physical.enabled=true;obj.SetActive(binding.MirroredActive);
            }
            finally{ArmorBatchNative.Mutating=false;}

            Compatibility.Report("ArmorMotionBatch",owner.gameObject.name,"APPLIED",$"source={binding.Source.name};logical={members.Length};physical=1;triangles={asset.Tree.Triangles.Length};BVH={asset.Tree.NodeCount};no geometry simplification");
        }
        catch
        {
            if(group!=null)Restore(group,"build rollback");
            ArmorBatchNative.Mutating=true;try{foreach(var m in members)if(m.Collider!=null)m.Collider.sharedMesh=m.Mesh;}finally{ArmorBatchNative.Mutating=false;}
            UnityEngine.Object.Destroy(obj);throw;
        }
    }
    internal static void Retire(VehicleMotionFrames.Binding binding,string reason)
    {if(groups.TryGetValue(binding,out var group))Restore(group,reason);}
    internal static void Forget(IntPtr owner,string reason)
    {foreach(var group in groups.Values.Where(g=>g.Owner.Pointer==owner).ToArray())Restore(group,reason);}
    internal static void Changed(IntPtr collider,string reason)
    {if(logical.TryGetValue(collider,out var member))Restore(member.Group,reason);}
    internal static void ViewActivity(VehicleMotionFrames.Binding binding,bool active)
    {
        if(groups.TryGetValue(binding,out var group)&&group.Physical!=null)
            group.Physical.gameObject.SetActive(active);
    }
    internal static void ChangingActivity(IntPtr obj,bool active)
    {
        if(!objects.TryGetValue(obj,out var entry)||entry.Member<0)return;
        var target=entry.Group.Members[entry.Member].Object;
        if(target!=null&&target.activeSelf==active)return;
        Restore(entry.Group,"logical object activity changed");
    }
    internal static void ChangingLayer(IntPtr obj,int layer)
    {
        if(!objects.TryGetValue(obj,out var entry))return;
        if(layer!=entry.Group.Layer)
            Restore(entry.Group,entry.Member<0?"physical batch layer changed":"logical object layer changed");
    }
    internal static void ChangingEnabled(IntPtr collider,bool enabled)
    {
        if(!logical.TryGetValue(collider,out var entry))return;
        var c=entry.Group.Members[entry.Member].Collider;
        if(c==null||c.enabled!=enabled)Restore(entry.Group,"logical collider enabled changed");
    }
    internal static void BeforeClone(IntPtr source)
    {
        if(!cloneSources.TryGetValue(source,out var targets))return;
        foreach(var group in targets.ToArray())
        {VehicleMotionFrames.RestoreArmorParent(group.Binding.Frame);Restore(group,"live vehicle/query hierarchy cloned");}
    }
    internal static void RestoreAll(string reason)
    {foreach(var g in groups.Values.ToArray())Restore(g,reason);}
    private static void Restore(Group group,string reason)
    {
        if(group.Retired)return;group.Retired=true;
        bool previous=ArmorBatchNative.Mutating;ArmorBatchNative.Mutating=true;
        try
        {
            // Remove synthetic query first. Logical identities are never forwarded
            // while both the old and new physical routes are enabled.
            if(group.Physical!=null)group.Physical.enabled=false;
            if(groups.TryGetValue(group.Binding,out var registered)&&ReferenceEquals(registered,group))
            {
                groups.Remove(group.Binding);
                group.Binding.Frame.PhysicalBatches--;RemoveLayer(group.Layer);
            }
            physicalIds.Remove(group.Id);physicalPointers.Remove(group.Physical!.Pointer);
            foreach(var asset in assets.Values)if(ReferenceEquals(asset.Tree,group.Tree)){asset.LastUse=++assetClock;break;}
            objects.Remove(group.PhysicalObject);
            foreach(var key in group.CloneKeys)if(cloneSources.TryGetValue(key,out var list)){list.Remove(group);if(list.Count==0)cloneSources.Remove(key);}
            foreach(var m in group.Members){logical.Remove(m.Collider!.Pointer);objects.Remove(m.Object.Pointer);if(m.Collider!=null)m.Collider.sharedMesh=m.Mesh;}
            group.CloneRoots.Clear();group.CloneKeys.Clear();
            if(group.Physical!=null)
            {
                var obj=group.Physical.gameObject;
                obj.SetActive(false);
                if(!allowed||failed||reason=="build rollback"||!ArmorNodePool.RetireBatch(group.Physical,group.Binding.Frame.Root))
                    UnityEngine.Object.Destroy(obj);
            }
        }
        finally{ArmorBatchNative.Mutating=previous;}

        Compatibility.Report("ArmorMotionBatch",group.Owner.Pointer.ToString(),"RESTORED",
            $"{reason};vehicle={group.VehicleName};members={group.Members.Length};source={group.SourceName}");
    }
    internal static void Failed(Exception error)
    {failed=true;RestoreAll("query/build failure");Compatibility.Error("ArmorMotionBatch","restored original collision",error);}
    internal static void SuspendForJobs(int mask)
    {
        if((mask&activeLayers)==0)return;
        foreach(var group in groups.Values.Where(g=>(mask&(1<<g.Layer))!=0).ToArray())Restore(group,"batch ray job can query this armor layer");
    }
    internal static bool Map(Group group,ref ArmorBatchNative.Hit hit,ArmorBatchNative.Ray ray,float maximum)
    {
        var matrix=ArmorBatchPose.Read(group);
        bool invertible=N.Matrix4x4.Invert(matrix,out var inverse);
        int index=-1;bool recovered=false;string reason="singular native contact pose";
        if(invertible&&ArmorBatchHitMap.Resolve(group.Tree,matrix,inverse,ray.Origin.Numerics,ray.Direction.Numerics,maximum,
            hit.Point.Numerics,hit.Normal.Numerics,hit.Distance,hit.Face,Physics.queriesHitBackfaces,out index,out recovered,out reason))
        {
            var t=group.Tree.Triangles[index];hit.Collider=group.Members[t.Owner].Id;hit.Face=(uint)t.Face;return true;
        }
        Restore(group,"single-ray contact identity fallback;reason="+reason+";face="+hit.Face);return false;
    }
    internal static void Rays(Group g,ArmorBatchNative.Ray ray,float maximum,List<ArmorBatchNative.Hit> result,int only=-1)
    {
        if(!g.Physical.gameObject.activeInHierarchy)return;
        var matrix=ArmorBatchPose.Read(g);
        if(!N.Matrix4x4.Invert(matrix,out var inverse))throw new InvalidDataException("Singular batch pose");
        var origin=ArmorBatchHitMap.LocalOrigin(ray.Origin.Numerics,matrix,inverse);var direction=N.Vector3.TransformNormal(ray.Direction.Numerics,inverse);
        bool reentrant=System.Threading.Interlocked.CompareExchange(ref g.HitsBusy,1,0)!=0;
        var hitsBuf=reentrant?new ArmorBatchTree.Contact[g.Members.Length]:g.Hits;
        try
        {
            if(only<0)g.Tree.Ray(origin,direction,maximum,Physics.queriesHitBackfaces,hitsBuf);
            else g.Tree.RayMember(origin,direction,maximum,Physics.queriesHitBackfaces,hitsBuf,only);
            var normalMatrix=N.Matrix4x4.Transpose(inverse);
            int stop=only<0?hitsBuf.Length:only+1;
            for(int i=only<0?0:only;i<stop;i++)
            {
                var h=hitsBuf[i];if(h.Triangle<0)continue;var t=g.Tree.Triangles[h.Triangle];
                var normal=N.Vector3.Normalize(N.Vector3.TransformNormal(N.Vector3.Cross(t.B-t.A,t.C-t.A),normalMatrix));
                if(N.Vector3.Dot(normal,ray.Direction.Numerics)>0)normal=-normal;
                result.Add(new(){Point=new(ray.Origin.Numerics+ray.Direction.Numerics*h.Distance),Normal=new(normal),Face=(uint)t.Face,Distance=h.Distance,U=h.U,V=h.V,Collider=g.Members[i].Id});
            }
        }
        finally{if(!reentrant)System.Threading.Volatile.Write(ref g.HitsBusy,0);}
    }
    internal static void Sphere(Group g,ArmorBatchNative.Vec world,float radius,List<IntPtr> result)
    {
        var matrix=ArmorBatchPose.Read(g);
        if(!N.Matrix4x4.Invert(matrix,out var inverse))throw new InvalidDataException("Singular overlap pose");
        bool reentrant=System.Threading.Interlocked.CompareExchange(ref g.SphereBusy,1,0)!=0;
        var buf=reentrant?new bool[g.Members.Length]:g.SphereHits;
        try
        {
            g.Tree.Sphere(world.Numerics,radius,matrix,inverse,buf);
            for(int i=0;i<g.Members.Length;i++)if(buf[i])result.Add(g.Members[i].Collider.Pointer);
        }
        finally{if(!reentrant)System.Threading.Volatile.Write(ref g.SphereBusy,0);}
    }
    internal static void Capsule(Group g,ArmorBatchNative.Vec a,ArmorBatchNative.Vec b,float radius,List<IntPtr> result)
    {
        var matrix=ArmorBatchPose.Read(g);
        if(!N.Matrix4x4.Invert(matrix,out var inverse))throw new InvalidDataException("Singular capsule overlap pose");
        bool reentrant=System.Threading.Interlocked.CompareExchange(ref g.SphereBusy,1,0)!=0;
        var buf=reentrant?new bool[g.Members.Length]:g.SphereHits;
        try
        {
            g.Tree.Capsule(a.Numerics,b.Numerics,radius,matrix,inverse,buf);
            int start=result.Count;
            for(int i=0;i<g.Members.Length;i++)if(buf[i])result.Add(g.Members[i].Collider.Pointer);
            // The native candidate already overlapped this identical triangle set.
            // Never silently drop its collision if numerical agreement is lost.
            if(result.Count==start)throw new InvalidDataException("Native capsule overlap had no logical triangle contact");
        }
        finally{if(!reentrant)System.Threading.Volatile.Write(ref g.SphereBusy,0);}
    }
    internal static bool MayRay(ArmorBatchNative.Ray ray,float max,int mask)
    {
        foreach(var g in groups.Values)
        {
            if((mask&(1<<g.Layer))==0||!g.Physical.gameObject.activeInHierarchy)continue;
            var matrix=ArmorBatchPose.Read(g);
            if(!N.Matrix4x4.Invert(matrix,out var inverse))return true;
            if(g.Tree.MayRay(ArmorBatchHitMap.LocalOrigin(ray.Origin.Numerics,matrix,inverse),N.Vector3.TransformNormal(ray.Direction.Numerics,inverse),max))return true;
        }
        return false;
    }
    internal static bool MaySphere(ArmorBatchNative.Vec p,float radius,int mask)
    {
        var world=new Vector3(p.X,p.Y,p.Z);
        foreach(var g in groups.Values)
        {
            if((mask&(1<<g.Layer))==0||!g.Physical.gameObject.activeInHierarchy)continue;
            var bounds=ArmorBatchPose.Bounds(ArmorBatchPose.Read(g),g.LocalBounds);
            if((bounds.ClosestPoint(world)-world).sqrMagnitude<=radius*radius)return true;
        }
        return false;
    }
    internal static bool MayCapsule(ArmorBatchNative.Vec a,ArmorBatchNative.Vec b,float radius,int mask)
    {
        var extent=new N.Vector3(radius);
        var min=N.Vector3.Min(a.Numerics,b.Numerics)-extent;var max=N.Vector3.Max(a.Numerics,b.Numerics)+extent;
        foreach(var g in groups.Values)
        {
            if((mask&(1<<g.Layer))==0||!g.Physical.gameObject.activeInHierarchy)continue;
            var bounds=ArmorBatchPose.Bounds(ArmorBatchPose.Read(g),g.LocalBounds);
            var low=V(bounds.min);var high=V(bounds.max);
            // Broad phase only: allow rounding of large world-space bounds to
            // request an extra native retry, never to suppress a possible hit.
            float size=Math.Max(1,Math.Max(N.Vector3.Abs(low).Length(),N.Vector3.Abs(high).Length()));
            var slack=new N.Vector3(size*(8*1.1920929e-7f));
            low-=slack;high+=slack;
            if(min.X<=high.X&&min.Y<=high.Y&&min.Z<=high.Z&&max.X>=low.X&&max.Y>=low.Y&&max.Z>=low.Z)return true;
        }
        return false;
    }
    internal static bool Bounds(IntPtr pointer,out ArmorBatchNative.Box box)
    {
        box=default;if(!Logical(pointer,out var group,out int i))return false;
        if(!group.Physical.gameObject.activeInHierarchy)return true;
        var member=group.Members[i];var b=ArmorBatchPose.Bounds(member.Local*ArmorBatchPose.Read(group),member.Bounds);
        box=new(){Center=new(V(b.center)),Extents=new(V(b.extents))};return true;
    }
    internal static void Shutdown()
    {
        allowed=false;RestoreAll("plugin shutdown");VehicleMotionFrames.RestoreArmorParents();ArmorBatchNative.Shutdown();
        foreach(var a in assets.Values)if(a.Mesh!=null)UnityEngine.Object.Destroy(a.Mesh);assets.Clear();descriptors.Clear();cachedVertices=cachedTriangles=0;
    }
}
