using System.Diagnostics;
using UnityEngine;

namespace ERRFO;

// Colliders keep their individual owners, meshes and local transforms. Only
// the kinematic actor is shared. Source nodes remain in the native hierarchy.
internal static partial class VehicleMotionFrames
{
    internal enum Role { Armor, Debris }
    internal sealed class Binding
    {
        internal readonly Transform Source,View;
        internal readonly PoseRead SourceRead;
        internal SupportBasis? Basis;
        internal RelativePath? Relation;
        internal readonly GameObject SourceObject,ViewObject;
        internal readonly IntPtr SourceId,ViewId,ViewObjectId;
        internal IntPtr RigidParent;
        internal bool Rigid;
        internal bool WasActive,MirroredActive;
        internal MeshRenderer? FittingRenderer;
        internal MeshRenderer? FittingLod;
        // Armor Viewer uses this field to read the individual collider's live state.
        internal string? MudguardMesh;
        internal MeshFilter? SheetFilter;
        internal int SheetVertices;
        // A matching mesh name on a pooled or cloned object is insufficient.
        // Only accept the actual object in this vehicle's native detail group.
        internal GameObject? SheetOwner;
        private IntPtr checkedSheet;
        private bool matchesSheet;
        private bool MudguardFitted()
        {
            var renderer=FittingRenderer;
            if(renderer==null || !renderer.enabled || renderer.forceRenderingOff ||
               renderer.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly ||
               SheetFilter==null || SheetFilter.sharedMesh is not {} mesh || mesh==null)return false;
            if(checkedSheet!=mesh.Pointer)
            {
                checkedSheet=mesh.Pointer;
                var name=mesh.name;
                matchesSheet=(name==MudguardMesh || name==MudguardMesh+" Instance") && mesh.vertexCount==SheetVertices;
            }
            return matchesSheet && renderer.sharedMaterial!=null;
        }
        // This renderer is the exact object toggled by RandomDetailEnabler. Keep the
        // query under it, and invalidate the physical shape independently of view caches.
        internal bool RefreshSheet()
        {
            bool active=SheetOwner!=null && SheetOwner.Pointer==SourceObject.Pointer &&
                SheetOwner.activeSelf && SourceObject.activeInHierarchy && MudguardFitted();
            if(active!=MirroredActive || ViewObject.activeSelf!=active)
            {
                ViewObject.SetActive(active);
                FreshReads();
            }
            foreach(var shape in Shapes)
                if(shape!=null && shape.enabled!=active)shape.enabled=active;
            WasActive=MirroredActive=active;
            return active;
        }
        internal bool Fitted()
        {
            if(MudguardMesh!=null)return MudguardFitted();
            // A skin can switch the mesh off without deactivating the object.
            // Do not consult camera visibility. An enabled alternate LOD also counts.
            if(FittingRenderer is null)return true;
            return FittingRenderer!=null&&FittingRenderer.enabled ||
                FittingLod!=null&&FittingLod.enabled&&FittingLod.gameObject.activeInHierarchy;
        }
        internal long Revision=-1;
        internal Frame Frame;
        internal Matrix4x4 Relative;
        internal int EnabledShapes;
        internal readonly List<Collider> Shapes = new();
        internal HashSet<IntPtr>? IndexedArmor;
        internal Bounds? PreviewBounds;
        internal Binding(Transform source, Transform view, Frame frame, Matrix4x4 relative,SupportBasis? basis=null)
        { Source=source; View=view;SourceObject=source.gameObject;ViewObject=view.gameObject;MirroredActive=WasActive=SourceObject.activeInHierarchy;SourceId=source.Pointer;ViewId=view.Pointer;ViewObjectId=ViewObject.Pointer; Frame=frame; Relative=relative;SourceRead=AcquireSource(Source,SourceObject);Basis=basis;TrackObject(ViewId);TrackObject(ViewObjectId); }
    }
    // Source remains the original marker for identity/activity. Geometry pose
    // comes from the real model plus the marker's authored LOCAL transform,
    // never the projectile actor's lagging world Transform.
    internal sealed class SupportBasis
    {
        internal readonly Transform Model;
        internal readonly PoseRead ModelRead;
        internal readonly IntPtr QueryView;
        internal SupportBasis(Binding armor)
        {Model=armor.Source;ModelRead=AcquireSource(Model,armor.SourceObject);QueryView=armor.ViewId;}
        internal void Release(){VehicleMotionFrames.Release(ModelRead);}
    }
    internal sealed class Frame
    {
        internal readonly Vehicle Owner;
        internal readonly Transform Anchor,Root;
        internal Transform LogicalRoot;
        internal Rigidbody? LogicalBody;
        internal readonly PoseRead AnchorRead;
        internal readonly GameObject AnchorObject,RootObject;
        internal readonly IntPtr AnchorId,BodyPointer,RootObjectId,RootId;
        internal IntPtr LogicalBodyId;
        internal readonly Rigidbody Body;
        internal readonly int BodyId;
        internal readonly Role Kind;
        internal readonly List<Binding> Bindings = new();
        // Only anonymous merged shapes use a detached body. Unmerged shapes
        // and all damage owners remain live on LogicalBody.
        internal int PhysicalBatches;
        internal bool DetachedIdle;
                internal Vector3 Position;
        internal Quaternion Rotation;
        internal bool Positioned;
internal int WriteReportedBindings=-1;
        internal int Demand;
        internal bool ParentedFallback,IsolationFailed;
        internal RelationNode[] ActivityPath=Array.Empty<RelationNode>();
        internal MotionAncestryCache<RelationNode>.Node? IsolationPath;
        internal bool AffineReady;
        internal Matrix4x4 AffineMatrix;
        internal Vector3 AffinePosition,AffineScale;
        internal Quaternion AffineRotation;
        internal IntPtr[] CloneInputs=Array.Empty<IntPtr>();
        internal Vector3 Scale;
        internal long TopologyValidatedEpoch=-1,SceneValidatedEpoch=-1,ActivityValidatedEpoch=-1,LifetimeValidatedEpoch=-1,RootSelfActiveEpoch=-1,FastBindingsRevision=-1;
        internal bool RootSelfActive,FastBindings;
        internal uint VerifyCounter;
        internal Frame(Vehicle owner,Transform anchor,Transform root,Rigidbody body,Role role)
        { Owner=owner;Anchor=anchor;Root=root;RootId=root.Pointer;LogicalRoot=root;AnchorObject=anchor.gameObject;RootObject=root.gameObject;RootObjectId=RootObject.Pointer;AnchorId=anchor.Pointer;Body=body;BodyPointer=body.Pointer;Kind=role;BodyId=body.GetInstanceID();AnchorRead=AcquireSource(Anchor,AnchorObject);VerifyCounter=unchecked(++nextVerifySeed);TrackObject(RootObjectId);TrackObject(BodyPointer); }
    }
    private sealed class OwnerState
    {
        internal readonly Vehicle Owner;
        internal readonly Transform Transform;internal readonly PoseRead RootRead;
        internal readonly string Name;
        internal readonly GameObject Object;
        internal readonly HashSet<IntPtr> Axes=new();
        internal readonly List<IntPtr> Turrets=new();
        internal readonly Func<RelationNode,bool> IsolationValidator,RelationValidator;
        internal long Revision,PoseEpoch,LastArmorFixedStamp=-1,LastArmorEpoch=-1,LastArmorUpdateEpoch=-1;
        internal Vector3 LastArmorRootPos;
        internal Quaternion LastArmorRootRot;
        internal bool LastArmorRootReady;
        internal readonly List<Frame> Frames = new();
        internal int ArmorFrames,DebrisFrames,LastArmorFrame=-1;
        internal OwnerState(Vehicle owner){Owner=owner;IsolationValidator=node=>ValidateIsolationNode(node,this);RelationValidator=node=>ValidateRelationNode(node,this);Object=owner.gameObject;Name=owner.name_id??owner.name;Transform=owner.transform;RefreshAxes(this);RootRead=AcquireSource(Transform,Object);}
        internal bool Has(Role role)=>role==Role.Armor?ArmorFrames>0:DebrisFrames>0;
    }
    private static readonly Dictionary<IntPtr,OwnerState> owners = new();
    private static readonly Dictionary<IntPtr,OwnerState> turretOwners = new();
    private static readonly Dictionary<(IntPtr,IntPtr,Role),Frame> frames = new();
    private static readonly Dictionary<(IntPtr,Role),Binding> bindings = new();
    private static readonly Dictionary<IntPtr,Binding> views = new(),shapes = new();
    private static readonly Dictionary<IntPtr,bool> shapeEnabled = new();
    private static readonly Dictionary<IntPtr,int> supportIds = new();
    private static readonly Dictionary<int,IntPtr> supportBodies = new();
    private static readonly List<IntPtr> expired = new();
    private static float nextPrune;
    private const string ArmorRoot = "ERRFO grouped armor actors",DebrisRoot = "ERRFO independent debris actors";
    private static bool rigidContracts;
    // Operation-local native snapshots. Entries are created with bindings,
    // reused by armor/debris in one SyncVehicle call, and invalidated before
    // any Unity mutation. No frame-time key or shared hasChanged flag.
    internal sealed class PoseRead
    {
        internal long Epoch;internal IntPtr Id,ObjectId;internal int Users;
        internal GameObject Object=null!;
        internal bool AliveReady,Alive;
        internal long LocalVersion;
        internal bool ActiveReady,Active,PoseReady,InverseReady,MatrixReady,ParentReady,LocalReady;
        internal Vector3 LocalPosition,LocalScale;internal Quaternion LocalRotation;internal Matrix4x4 Local;
        internal Vector3 Position;internal Quaternion Rotation;
        internal Matrix4x4 Inverse,Matrix;internal IntPtr Parent;
        internal bool SceneReady,SceneLoaded;internal UnityEngine.SceneManagement.Scene Scene;
        internal long CachedActiveEpoch=-1;internal bool CachedActive;
        internal void Reset(long epoch){Epoch=epoch;ActiveReady=PoseReady=InverseReady=MatrixReady=ParentReady=LocalReady=SceneReady=AliveReady=false;}
    }
    private static readonly Dictionary<IntPtr,PoseRead> poseReads=new();
    private static readonly Dictionary<IntPtr,int> trackedObjects=new();
    private static long readEpoch,localVersion,hierarchyEpoch=1,activityEpoch=1,sceneEpoch=1,lifetimeEpoch=1,forceAliveUntilTicks,globalArmorPoseEpoch,lastSyncAllFixedStamp=-1,lastSyncAllEpoch;
    internal static void NotifyTurretRotation(IntPtr turretId)
    {
        if(turretId==IntPtr.Zero||!turretOwners.TryGetValue(turretId,out var owner))return;
        owner.PoseEpoch++;globalArmorPoseEpoch++;
    }
    private static long StructEpoch()=>unchecked(hierarchyEpoch+activityEpoch*31L+lifetimeEpoch*997L+sceneEpoch*10007L);
    private static long FixedStamp()=>BitConverter.DoubleToInt64Bits(Time.fixedTimeAsDouble);
    private static uint nextVerifySeed;
    private static void TrackObject(IntPtr id)
    {if(id!=IntPtr.Zero)trackedObjects[id]=trackedObjects.TryGetValue(id,out int c)?c+1:1;}
    private static void UntrackObject(IntPtr id)
    {if(id!=IntPtr.Zero&&trackedObjects.TryGetValue(id,out int c)){if(c<=1)trackedObjects.Remove(id);else trackedObjects[id]=c-1;}}
    internal static void NotifyObjectDestroyed(IntPtr id,float delay)
    {
        if(id==IntPtr.Zero||(!trackedObjects.ContainsKey(id)&&!poseReads.ContainsKey(id)))return;
        lifetimeEpoch++;hierarchyEpoch++;activityEpoch++;FreshReads();
        double wait=float.IsFinite(delay)&&delay>0?Math.Min(delay+0.5,30.0):0.25;
        long until=Stopwatch.GetTimestamp()+(long)(wait*Stopwatch.Frequency);
        if(until>forceAliveUntilTicks)forceAliveUntilTicks=until;
    }
    internal static bool NotifyObjectDestroyedImmediate(IntPtr id)
    {
        if(id==IntPtr.Zero||(!trackedObjects.ContainsKey(id)&&!poseReads.ContainsKey(id)))return false;
        lifetimeEpoch++;hierarchyEpoch++;activityEpoch++;FreshReads();
        long until=Stopwatch.GetTimestamp()+(long)(0.05*Stopwatch.Frequency);
        if(until>forceAliveUntilTicks)forceAliveUntilTicks=until;
        return true;
    }
    private static bool IsLifetimeCacheValid()
    {
        if(!ArmorBatchNative.TopologyHooksReady)return false;
        if(forceAliveUntilTicks==0)return true;
        if(Stopwatch.GetTimestamp()<forceAliveUntilTicks)return false;
        forceAliveUntilTicks=0;
        return true;
    }
    internal static bool NotifyTransformParentChanged(IntPtr id)
    {
        if(id==IntPtr.Zero||!poseReads.ContainsKey(id))return false;
        hierarchyEpoch++;activityEpoch++;FreshReads();return true;
    }
    internal static bool NotifyDetachChildren(IntPtr id)
    {
        if(id==IntPtr.Zero||!poseReads.ContainsKey(id))return false;
        hierarchyEpoch++;activityEpoch++;FreshReads();return true;
    }
    internal static bool NotifyObjectActivityChanged(IntPtr id)
    {
        if(id==IntPtr.Zero||!trackedObjects.ContainsKey(id))return false;
        activityEpoch++;FreshReads();return true;
    }
    internal static void NotifyGlobalActivityChanged(){activityEpoch++;FreshReads();}
    internal static bool NotifyObjectSceneChanged(IntPtr id)
    {
        if(id==IntPtr.Zero||!trackedObjects.ContainsKey(id))return false;
        sceneEpoch++;FreshReads();return true;
    }
    internal static void NotifyGlobalSceneChanged(){sceneEpoch++;FreshReads();}
    private static PoseRead Acquire(IntPtr id)
    {
        if(!poseReads.TryGetValue(id,out var read))poseReads.Add(id,read=new(){Id=id});
        read.Users++;return read;
    }
    private static PoseRead AcquireSource(Transform source,GameObject obj)
    {
        var read=Acquire(source.Pointer);
        if(read.Users==1){read.ObjectId=obj.Pointer;read.Object=obj;TrackObject(read.ObjectId);}
        else if(read.ObjectId==IntPtr.Zero){read.ObjectId=obj.Pointer;read.Object=obj;TrackObject(read.ObjectId);}
        return read;
    }
    private static void Release(PoseRead read)
    {
        if(read.Users<=0)return;
        if(--read.Users==0&&poseReads.TryGetValue(read.Id,out var current)&&ReferenceEquals(read,current))
        {poseReads.Remove(read.Id);UntrackObject(read.ObjectId);}
    }
    private static PoseRead Read(PoseRead read)
    {
        if(read.Epoch!=readEpoch)read.Reset(readEpoch);
        return read;
    }
    private static void FreshReads()=>readEpoch++;
    private static bool Alive(PoseRead cached,Transform source)
    {
        var read=Read(cached);
        if(!read.AliveReady){read.Alive=MotionObjectLife.Live(source,read.Id);read.AliveReady=true;}
        return read.Alive;
    }
    private static bool Active(PoseRead cached,GameObject obj,OwnerState owner,bool allowEventCache=false)
    {
        var read=Read(cached);
        if(!read.ActiveReady)
        {
            if(allowEventCache&&read.CachedActiveEpoch==activityEpoch)
            {read.Active=read.CachedActive;read.ActiveReady=true;return read.Active;}
            bool v=MotionPoseNative.Active(obj,read.ObjectId);
            read.Active=v;read.ActiveReady=true;
            read.CachedActive=v;read.CachedActiveEpoch=activityEpoch;
        }
        return read.Active;
    }
    private static bool RootSelfActive(Frame frame,bool forceVerify)
    {
        if(!forceVerify&&ArmorBatchNative.TopologyHooksReady&&frame.RootSelfActiveEpoch==activityEpoch)
            return frame.RootSelfActive;
        bool v=MotionPoseNative.SelfActive(frame.RootObject,frame.RootObjectId);
        frame.RootSelfActive=v;frame.RootSelfActiveEpoch=activityEpoch;
        return v;
    }
    private static Matrix4x4 Matrix(PoseRead cached,Transform source,bool inverse,OwnerState owner)
    {
        var read=Read(cached);
        if(inverse){if(!read.InverseReady){read.Inverse=MotionPoseNative.Matrix(source,read.Id,true);read.InverseReady=true;}return read.Inverse;}
        if(!read.MatrixReady){read.Matrix=MotionPoseNative.Matrix(source,read.Id,false);read.MatrixReady=true;}        return read.Matrix;
    }
    private static IntPtr ParentId(PoseRead cached,Transform source,OwnerState owner)
    {
        var read=Read(cached);
        if(!read.ParentReady){read.Parent=MotionPoseNative.Parent(source,read.Id);read.ParentReady=true;}        return read.Parent;
    }
    private static Matrix4x4 Local(PoseRead cached,Transform source,OwnerState owner)
    {
        var read=Read(cached);
        if(!read.LocalReady)
        {
            MotionPoseNative.Pose(source,read.Id,true,out var p,out var q);
            var s=MotionPoseNative.Scale(source,read.Id);
            // Always sample this operation. Only reuse pure math for identical inputs.
            var a=read.LocalPosition;var b=read.LocalRotation;var c=read.LocalScale;
            if(read.LocalVersion==0 || a.x!=p.x || a.y!=p.y || a.z!=p.z ||
               b.x!=q.x || b.y!=q.y || b.z!=q.z || b.w!=q.w ||
               c.x!=s.x || c.y!=s.y || c.z!=s.z)
            {
                read.Local=SupportPoseMath.Local(p,q,s);
                read.LocalPosition=p;read.LocalRotation=q;read.LocalScale=s;
                read.LocalVersion=++localVersion;
            }
            read.LocalReady=true;
        }
        return read.Local;
    }
    private static SupportBasis? ResolveSupport(Transform marker)
    {
        if(marker.parent is {} parent&&views.TryGetValue(parent.Pointer,out var armor)&&armor.Frame.Kind==Role.Armor&&armor.Source!=null)
        {return new(armor);}
return null;
    }
    internal static void Initialize()
    {
        MotionPoseNative.Initialize();
        MotionObjectLife.Initialize();
        bool passiveMarker=MotionRigidMarkerPolicy.PassiveContract;
        rigidContracts=Compatibility.HasHook(nameof(MotionFrameCamoInvalidation))&&Compatibility.HasHook(nameof(MotionFrameDetachInvalidation))
            &&Compatibility.HasHook(nameof(MotionFrameStartupInvalidation))&&Compatibility.HasHook(nameof(MotionFrameWeaponInvalidation));
        Compatibility.Report("VehicleMotionFrames","rigid validation",rigidContracts?"READY":"NATIVE_RETAINED",
            "plain audited geometry; passive native footstep marker="+passiveMarker+"; native turret axes and animation/script nodes remain dynamic; camo, detach and pool invalidate contracts");
    }
    private static void RefreshAxes(OwnerState state)
    {
        state.Axes.Clear();
        for(int i=0;i<state.Turrets.Count;i++)
            if(turretOwners.TryGetValue(state.Turrets[i],out var cur)&&ReferenceEquals(cur,state))
                turretOwners.Remove(state.Turrets[i]);
        state.Turrets.Clear();
        foreach(var turret in state.Owner.GetComponentsInChildren<Turret>(true))
        {
            var tid=turret.Pointer;
            if(tid!=IntPtr.Zero){state.Turrets.Add(tid);turretOwners[tid]=state;}
            if(turret.xAxis!=null)state.Axes.Add(turret.xAxis.transform.Pointer);
            if(turret.yAxis!=null)state.Axes.Add(turret.yAxis.transform.Pointer);
        }
        state.LastArmorFixedStamp=-1;state.LastArmorFrame=-1;state.LastArmorRootReady=false;lastSyncAllFixedStamp=-1;
    }
    internal static void Invalidate(Vehicle vehicle)
    {
        hierarchyEpoch++;activityEpoch++;sceneEpoch++;lifetimeEpoch++;FreshReads();
        HotNativeHooks.InvalidateAi();
        if(owners.TryGetValue(vehicle.Pointer,out var state)){state.Revision++;RefreshAxes(state);}
    }
    private static bool RigidSource(Binding binding,OwnerState owner)
    {
        // Only the preflight-verified native mesh source used by the armor
        // builder may get this contract. Support-only/unknown nodes stay live.
        if(!rigidContracts||!bindings.ContainsKey((binding.SourceId,Role.Armor))
            ||binding.Source.GetComponent<MeshFilter>()==null||binding.Source.GetComponent<SkinnedMeshRenderer>()!=null)return false;
        for(Transform? p=binding.Source;p!=null;p=p.parent)
        {
            if(p.GetComponent<Animator>()!=null||p.GetComponent<Animation>()!=null)return false;
            if(p.Pointer==owner.Transform.Pointer)break;
        }
        for(Transform? p=binding.Source;p!=null;p=p.parent)
        {
            if(p.Pointer==binding.Frame.AnchorId)break;
            if(owner.Axes.Contains(p.Pointer))return false;
            var name=p.name;
            if(name.Contains("wheel",StringComparison.OrdinalIgnoreCase)||name.Contains("suspension",StringComparison.OrdinalIgnoreCase)
                ||name.Contains("hatch",StringComparison.OrdinalIgnoreCase)||name.Contains("lid",StringComparison.OrdinalIgnoreCase))return false;
            foreach(var script in p.GetComponents<MonoBehaviour>())
                if(script.TryCast<VehicleDamagableDetachablePart>()!=null
                    ||script.TryCast<VehicleDamagablePart>()==null&&script.TryCast<CamouflageManager>()==null&&!MotionRigidMarkerPolicy.Passive(script))return false;
        }
        return true;
    }

    // Native weapon axes and names select an initial candidate. Unknown or
    // animated bindings keep the live relative-matrix guard at each boundary;
    // verified rigid meshes use the event-invalidated contract above.
    private static Transform MotionAnchor(Vehicle owner,Transform source)
    {
        if(!owners.TryGetValue(owner.Pointer,out var state))owners[owner.Pointer]=state=new(owner);
        if(source.parent is {} queryParent&&views.TryGetValue(queryParent.Pointer,out var query)&&query.Frame.Kind==Role.Armor)
            return MotionAnchor(owner,query.Source);
        var root=owner.transform;
        for(Transform? node=source;node!=null&&node.Pointer!=root.Pointer;node=node.parent)
        {
            string name=node.name;
            if(state.Axes.Contains(node.Pointer)||name.Contains("hatch",StringComparison.OrdinalIgnoreCase)||name.Contains("lid",StringComparison.OrdinalIgnoreCase)
                ||name is "TurretY" or "TurretX" or "AxisY" or "AxisX" or "Turret1" or "GunPivot" or "Barrel"
                ||node.GetComponent<TurretGun>()!=null||node.GetComponent<Animator>()!=null||node.GetComponent<Animation>()!=null)
                return node;
            if(node.GetComponent<Rigidbody>() is {} body && body!=owner.GetRigidbody())return node;
        }
        return root;
    }
    private static Frame GetFrame(Vehicle owner,Transform anchor,Role role,bool sourceHierarchy=false)
    {
        var key=(owner.Pointer,anchor.Pointer,role);
        if(frames.TryGetValue(key,out var old)&&old.Body!=null)
        {return old;}
        var go=M4SplitHatch.Child(role==Role.Armor?ArmorRoot:DebrisRoot,anchor);
        go.layer=role==Role.Debris?VehicleDebrisSurfaces.ProxyLayer:anchor.gameObject.layer;
        var body=go.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;
        body.interpolation=RigidbodyInterpolation.None;body.detectCollisions=true;
        var frame=new Frame(owner,anchor,go.transform,body,role);
        if(role==Role.Armor)
        {if(sourceHierarchy)frame.ParentedFallback=true;else IsolateArmor(frame);}
        if(role==Role.Debris)
        {
            anchor.GetPositionAndRotation(out var position,out var rotation);
            frame.Scale=anchor.lossyScale;
            frame.Root.SetParent(null,false);frame.Root.SetPositionAndRotation(position,rotation);frame.Root.localScale=frame.Scale;
            if(!MotionFrameMath.Near(frame.Root.localToWorldMatrix,anchor.localToWorldMatrix))
            {
                // Preserve native shear exactly rather than distort a collider.
                frame.Root.SetParent(anchor,false);frame.Root.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                frame.Root.localScale=Vector3.one;frame.ParentedFallback=true;
            }
        }
        if(!owners.TryGetValue(owner.Pointer,out var state))owners[owner.Pointer]=state=new(owner);
        state.Frames.Add(frame);frames[key]=frame;
        if(role==Role.Armor){state.ArmorFrames++;state.LastArmorFixedStamp=-1;state.LastArmorFrame=-1;state.LastArmorRootReady=false;lastSyncAllFixedStamp=-1;}else state.DebrisFrames++;
        if(role==Role.Debris)supportBodies[frame.BodyId]=owner.Pointer;
        FreshReads();SyncBody(frame,state,frame.AnchorObject.activeInHierarchy,true,false);
        return frame;
    }
    internal static Binding Parent(Vehicle owner,Transform source,Role role,string viewName)
        =>ParentWithBasis(owner,source,role,viewName,null);
    internal static Binding ParentOnSheet(Vehicle owner,Transform source,string viewName,string mesh,int vertices)
    {
        var renderer=source.GetComponent<MeshRenderer>();
        var filter=source.GetComponent<MeshFilter>();
        if(renderer==null||filter==null)throw new InvalidDataException("Missing SU sheet renderer");
        var binding=ParentWithBasis(owner,source,Role.Armor,viewName,null,true);
        if(!binding.Frame.ParentedFallback || binding.Frame.AnchorId!=source.Pointer || !binding.View.IsChildOf(source))
            throw new InvalidDataException("SU sheet lost native parent");
        binding.FittingRenderer=renderer;
        binding.SheetFilter=filter;
        binding.MudguardMesh=mesh;
        binding.SheetVertices=vertices;
        var groups=owner.GetComponent<RandomDetailEnabler>()?.groups;
        if(groups!=null)
            foreach(var group in groups)
                if(group?.objects is {} objects && objects.Length==1 && objects[0] is {} detail &&
                    detail!=null && detail.Pointer==binding.SourceObject.Pointer)
                {binding.SheetOwner=detail;break;}
        if(binding.SheetOwner==null)
            Compatibility.Report("SU mudguard",source.name,"UNBOUND","no live random detail on this vehicle; query withheld");
        binding.RefreshSheet();
        return binding;
    }
    internal static Binding ParentOnSource(Vehicle owner,Transform source,string viewName)
    {
        var binding=ParentWithBasis(owner,source,Role.Armor,viewName,null,true);
        if(binding.FittingRenderer is null && source.name is
            "ER2_ISU_152_Rand.004" or "ER2_ISU_152_Rand.005" or "ER2_ISU_152_Rand.006" or "ER2_ISU_152_Rand.008" or
            "ER2_ISU_152_Rand.009" or "ER2_SU100_Rand.2" or "ER2_SU85_Rand.2" or "ER2_SU76M_Random" or
            "t34_1940_details1" or "t34_1944_details1" or "t34_1944_details2" or "ER2_Turan1_Rand1" or
            "ER2_Turan1_Rand2" or "ER2_Turan1_Rand3" or "ER2_Turan1_Rand4" or "ER2_Zrinyi_Rand1" or
            "ER2_Zrinyi_Rand2" or "ER2_Zrinyi_Rand3" or "ER2_Zrinyi_Rand4" or
            "t34_1940_skirt_L1" or "t34_1940_skirt_L3" or "t34_1940_skirt_R1" or "t34_1940_skirt_R3" or
            "t34_1940_details2" or "t34_1944_details3" or "ER2_SU76M_Random1" or "ER2_SU76M_Random2" or
            "ER2_SU76M_Random3" or "ER2_SU76M_Random4" or "ER2_SU85_Rand.1" or "ER2_SU85_Rand.3" or
            "ER2_SU100_Rand.3" or "ER2_SU122_Rand.1" or "ER2_SU122_Rand.2" or "ER2_SU122_Rand.3")
        {
            binding.FittingRenderer=source.GetComponent<MeshRenderer>();
            var lod=source.Find(source.name+"_LOD");
            if(lod!=null)binding.FittingLod=lod.GetComponent<MeshRenderer>();
            bool active=binding.SourceObject.activeInHierarchy&&binding.Fitted();
            if(active!=binding.MirroredActive)
            {
                binding.WasActive=binding.MirroredActive=active;
                binding.ViewObject.SetActive(active);
                ArmorMotionBatch.ViewActivity(binding,active);
                FreshReads();
            }
        }
        return binding;
    }
    private static Binding ParentWithBasis(Vehicle owner,Transform source,Role role,string viewName,SupportBasis? basis,bool sourceHierarchy=false)
    {
        if(bindings.TryGetValue((source.Pointer,role),out var old))
        {
            var previous=old.Frame;
            if(previous.Body!=null&&previous.Anchor!=null&&previous.Root!=null)
            {
                if(old.View!=null)
                {
                    if(sourceHierarchy)
                    {
                        // An existing binding already tracks this exact source pose and
                        // activity. Primary and external sheets may share it.
                        // Do not migrate its live shapes or restore a different
                        // anchor merely because a later optional sheet requests
                        // native parenting. New sources still use that path.
                        if(previous.Owner.Pointer!=owner.Pointer||old.SourceId!=source.Pointer)
                            throw new InvalidDataException("Armor source binding belongs to another vehicle");
                    }
                    basis?.Release();return old;
                }
                if(owners.TryGetValue(owner.Pointer,out var state))
                {
                    RetireBinding(state,previous,old);
                    previous.Bindings.Remove(old);
                }
            }
            else if(owners.TryGetValue(owner.Pointer,out var state))
            {
                int index=state.Frames.IndexOf(previous);
                if(index>=0)RetireFrame(state,previous,index);
            }
        }
        FreshReads();
        var logical=basis?.Model??source;
        var anchor=sourceHierarchy?logical:MotionAnchor(owner,logical);
        var frame=GetFrame(owner,anchor,role,sourceHierarchy);
        RelativePath? relation=null;GameObject? go=null;bool transferred=false;
        try
        {
            relation=CreateRelation(logical,anchor);
            var poseOwner=owners[owner.Pointer];
            Matrix4x4 relative;
            Vector3 localPosition,localScale;Quaternion localRotation;
            bool canShare=relation!=null&&RelationParents(relation,poseOwner);
            relative=canShare?EvaluateRelation(relation!,poseOwner):Matrix4x4.identity;
            if(basis!=null)
            {source.GetLocalPositionAndRotation(out var p,out var q);relative=MotionFrameMath.Multiply(relative,SupportPoseMath.Local(p,q,source.localScale));}
            if(!canShare||!SupportPoseMath.Decompose(relative,out localPosition,out localRotation,out localScale))
            {
                // A non-ancestor relation or unrepresentable shear cannot be
                // flattened into one Transform. Use the true source as anchor,
                // preserving the original affine geometry instead of approximating.
                relation?.Release();frame=GetFrame(owner,logical,role);relation=CreateRelation(logical,logical);                if(basis==null){localPosition=Vector3.zero;localRotation=Quaternion.identity;localScale=Vector3.one;relative=Matrix4x4.identity;}
                else
                {source.GetLocalPositionAndRotation(out localPosition,out localRotation);localScale=source.localScale;relative=SupportPoseMath.Local(localPosition,localRotation,localScale);}
            }
            go=M4SplitHatch.Child(viewName,frame.LogicalRoot);go.layer=source.gameObject.layer;
            var view=go.transform;
            view.SetLocalPositionAndRotation(localPosition,localRotation);view.localScale=localScale;
            var binding=new Binding(source,view,frame,relative,basis){Relation=relation};
            frame.Bindings.Add(binding);frame.FastBindings=false;bindings[(source.Pointer,role)]=binding;views[view.Pointer]=binding;
            transferred=true;view.gameObject.SetActive(binding.MirroredActive);
            FreshReads();
            return binding;
        }
        finally
        {
            if(!transferred){relation?.Release();basis?.Release();if(go!=null)UnityEngine.Object.Destroy(go);}
        }
    }
    internal static Transform? Find(Transform source,string name)
        =>bindings.TryGetValue((source.Pointer,Role.Armor),out var binding)&&binding.View!=null?GroundArmorGeometry.DirectMarker(binding.View,name):null;
    internal static Transform Source(Transform marker)
        =>marker.parent is {} parent&&views.TryGetValue(parent.Pointer,out var binding)?binding.Source:marker;
    internal static void AttachSupport(Collider collider)
    {
        if(shapes.ContainsKey(collider.Pointer))return;
        var transform=collider.transform;var source=transform.parent;
        if(source==null||source.GetComponentInParent<Vehicle>() is not {} owner)return;
        // Resolve the original marker's direct query view, preserving its
        // authored local pose and activity without any world-matrix coincidence.
        var basis=bindings.ContainsKey((source.Pointer,Role.Debris))?null:ResolveSupport(source);
        var binding=ParentWithBasis(owner,source,Role.Debris,"ERRFO debris source view",basis);
        transform.SetParent(binding.View,false);binding.Shapes.Add(collider);shapes[collider.Pointer]=binding;
        SupportEnabled(collider,collider.enabled);
        supportIds[collider.Pointer]=DebrisContactBatch.RegisterSupport(owner,collider);
    }
    internal static void SupportEnabled(Collider collider,bool enabled)
    {
        if(!shapes.TryGetValue(collider.Pointer,out var binding))return;
        if(binding.Frame.Kind==Role.Debris&&!DebrisSettings.GenerationEnabled)
        {if(enabled)collider.enabled=false;enabled=false;}
        bool previous=shapeEnabled.TryGetValue(collider.Pointer,out bool old)&&old;
        if(previous==enabled)return;
        shapeEnabled[collider.Pointer]=enabled;int delta=enabled?1:-1;
        binding.EnabledShapes+=delta;binding.Frame.Demand+=delta;
    }
    internal static void DisableDebrisSupports()
    {
        // Registered cosmetic proxies only: no scene scan, armor/query or
        // preserved chassis/contact shell changes. Reset first-step placement
        // so re-enabling after driving cannot synthesize a huge platform speed.
        foreach(var frame in frames.Values)
        {
            if(frame.Kind!=Role.Debris)continue;
            frame.Positioned=false;
            foreach(var binding in frame.Bindings)foreach(var shape in binding.Shapes)
                if(shape!=null){shape.enabled=false;SupportEnabled(shape,false);}
        }
    }
    internal static void ReparentSupport(Collider collider,Transform source)
    {
        // Construction-time camouflage rebinding must preserve the logical
        // model pose, not a support actor's previous physics-step pose.
        if(shapes.TryGetValue(collider.Pointer,out var binding))
        {
            var proxy=collider.transform;
            var parentPose=M4SplitHatch.Child("ERRFO support reparent basis",binding.Basis?.Model??binding.Source);
            var pose=M4SplitHatch.Child("ERRFO support reparent pose",parentPose.transform);
            try
            {
                if(binding.Basis!=null)
                {parentPose.transform.SetLocalPositionAndRotation(binding.Source.localPosition,binding.Source.localRotation);parentPose.transform.localScale=binding.Source.localScale;}
                pose.transform.SetLocalPositionAndRotation(proxy.localPosition,proxy.localRotation);pose.transform.localScale=proxy.localScale;
                pose.transform.SetParent(source,true);
                proxy.SetParent(source,false);proxy.SetLocalPositionAndRotation(pose.transform.localPosition,pose.transform.localRotation);
                proxy.localScale=pose.transform.localScale;
            }
            finally {UnityEngine.Object.Destroy(pose);UnityEngine.Object.Destroy(parentPose);}
        }
        else collider.transform.SetParent(source,true);
        if(shapes.Remove(collider.Pointer,out var old))
        {
            bool active=shapeEnabled.Remove(collider.Pointer,out bool enabled)&&enabled;
            old.Shapes.Remove(collider);
            if(active){old.EnabledShapes--;old.Frame.Demand--;}
            if(old.Shapes.Count==0&&owners.TryGetValue(old.Frame.Owner.Pointer,out var state))
            {old.Frame.Bindings.Remove(old);RetireBinding(state,old.Frame,old);}
        }
        AttachSupport(collider);
    }
    // Cold bounds use the logical model pose, including inactive skins. A
    // pending kinematic target may not yet be visible in the physics Transform.
    internal static Matrix4x4 SupportMatrix(Collider collider)
    {
        if(!shapes.TryGetValue(collider.Pointer,out var binding))return collider.transform.localToWorldMatrix;
        var t=collider.transform;
        var source=binding.Basis is {} basis?MotionFrameMath.Multiply(basis.Model.localToWorldMatrix,
            SupportPoseMath.Local(binding.Source.localPosition,binding.Source.localRotation,binding.Source.localScale)):binding.Source.localToWorldMatrix;
        return MotionFrameMath.Multiply(source,SupportPoseMath.Local(t.localPosition,t.localRotation,t.localScale));
    }
    internal static bool BelongsTo(int bodyId,IntPtr owner)
        =>supportBodies.TryGetValue(bodyId,out var target)&&target==owner;
    internal static Transform SupportFrame(Collider collider)
        =>shapes.TryGetValue(collider.Pointer,out var binding)?binding.Source:collider.transform;
    internal static IEnumerable<Collider> SupportColliders(Vehicle vehicle)
        =>owners.TryGetValue(vehicle.Pointer,out var state)?state.Frames.Where(f=>f.Kind==Role.Debris).SelectMany(f=>f.Bindings).SelectMany(b=>b.Shapes):Enumerable.Empty<Collider>();
    internal static IEnumerable<Binding> ArmorBindings(Vehicle vehicle)
        =>owners.TryGetValue(vehicle.Pointer,out var state)?state.Frames.Where(f=>f.Kind==Role.Armor).SelectMany(f=>f.Bindings):Enumerable.Empty<Binding>();

    internal static int SelectPreviewOwners(ArmorPreviewRay ray,List<Vehicle> selected)
    {
        int tested=0;
        foreach(var state in owners.Values)
        {
            if(!state.Frames.Exists(IsArmorFrame)||state.Owner==null)continue;
            tested++;
            if(MayIntersectPreview(state,ray))selected.Add(state.Owner);
        }
        return tested;
    }

    private static bool IsArmorFrame(Frame frame)=>frame.Kind==Role.Armor&&frame.Bindings.Count>0;

    private static bool MayIntersectPreview(OwnerState state,ArmorPreviewRay ray)
    {
        foreach(var frame in state.Frames)
        {
            if(frame.Kind!=Role.Armor)continue;
            foreach(var binding in frame.Bindings)
            {
                // Source pose can change after the last update of the query view.
                if(binding.Source==null||binding.PreviewBounds is not {} local)return true;
                if(ray.Intersects(local,binding.Source.localToWorldMatrix))return true;
            }
        }
        return false;
    }

    internal static void TrackIndexedArmor(MeshCollider collider)
    {
        for(var parent=collider.transform.parent;parent!=null;parent=parent.parent)
        {
            if(!views.TryGetValue(parent.Pointer,out var binding))continue;
            if(binding.Frame.Kind==Role.Armor&&(binding.IndexedArmor??=new()).Add(collider.Pointer))
            {
                binding.Shapes.Add(collider);
                if(binding.MudguardMesh!=null)binding.RefreshSheet();
            }
            break;
        }
    }

    private static void RetireBinding(OwnerState owner,Frame frame,Binding binding)
    {
        FreshReads();
        frame.FastBindings=false;
        UntrackObject(binding.ViewId);UntrackObject(binding.ViewObjectId);
        ArmorMotionBatch.Retire(binding,"binding retired");
        var key=(binding.SourceId,frame.Kind);
        if(bindings.TryGetValue(key,out var registered)&&ReferenceEquals(registered,binding))
            bindings.Remove(key);
        views.Remove(binding.ViewId);
        binding.Relation?.Release();binding.Relation=null;Release(binding.SourceRead);binding.Basis?.Release();binding.Basis=null;
        frame.Demand-=binding.EnabledShapes;
        foreach(var collider in binding.Shapes)
        {
            var pointer=collider.Pointer;
            shapes.Remove(pointer);
            shapeEnabled.Remove(pointer);
            if(supportIds.Remove(pointer,out var id))DebrisContactBatch.UnregisterSupport(owner.Owner.Pointer,id);
        }
        if(binding.IndexedArmor is {} armor)
            foreach(var pointer in armor)GroundArmorQueryBatch.RemoveCollider(owner.Owner,pointer);
        if(binding.View!=null)
        {
            binding.ViewObject.SetActive(false);
            UnityEngine.Object.Destroy(binding.ViewObject);
        }
    }

    private static void RetireFrame(OwnerState owner,Frame frame,int index)
    {
        FreshReads();
        UnindexActivity(frame);
        var key=(owner.Owner.Pointer,frame.AnchorId,frame.Kind);
        if(frames.TryGetValue(key,out var registered)&&ReferenceEquals(registered,frame))
            frames.Remove(key);
        if(frame.Kind==Role.Debris)supportBodies.Remove(frame.BodyId);
        foreach(var binding in frame.Bindings)RetireBinding(owner,frame,binding);
        frame.Bindings.Clear();
        if(frame.Root!=null)
        {
            frame.RootObject.SetActive(false);
            UnityEngine.Object.Destroy(frame.RootObject);
        }
        if(frame.LogicalRoot!=null&&frame.LogicalRoot.Pointer!=(frame.Root?.Pointer??IntPtr.Zero))
        {frame.LogicalRoot.gameObject.SetActive(false);UnityEngine.Object.Destroy(frame.LogicalRoot.gameObject);}
        owner.Frames.RemoveAt(index);
        Release(frame.AnchorRead);
        UntrackObject(frame.RootObjectId);UntrackObject(frame.BodyPointer);
        if(frame.Kind==Role.Armor)owner.ArmorFrames--;else owner.DebrisFrames--;
    }

    private static void Split(Binding binding,OwnerState owner,Matrix4x4 candidate)
    {
        ArmorMotionBatch.Retire(binding,"source movement frame changed");
        if(binding.Basis is {} basis)
        {
            var read=Read(binding.SourceRead);Local(binding.SourceRead,binding.Source,owner);
            var priorFrame=binding.Frame;var nextFrame=GetFrame(owner.Owner,basis.Model,priorFrame.Kind);
            if(!ReferenceEquals(priorFrame,nextFrame))
            {
                priorFrame.Bindings.Remove(binding);nextFrame.Bindings.Add(binding);binding.Frame=nextFrame;
                priorFrame.FastBindings=false;nextFrame.FastBindings=false;
                priorFrame.Demand-=binding.EnabledShapes;nextFrame.Demand+=binding.EnabledShapes;
}
            binding.View.SetParent(nextFrame.LogicalRoot,false);binding.View.SetLocalPositionAndRotation(read.LocalPosition,read.LocalRotation);binding.View.localScale=read.LocalScale;
            binding.Relative=read.Local;binding.Rigid=false;ResetRelation(binding);
            foreach(var shape in binding.Shapes){}FreshReads();return;
        }
        FreshReads();
        ArmorMotionBatch.Retire(binding,"motion frame split");
        var previous=binding.Frame;
        var next=GetFrame(owner.Owner,binding.Source,previous.Kind);
        binding.View.SetParent(next.LogicalRoot,false);
        binding.View.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);binding.View.localScale=Vector3.one;
        previous.Bindings.Remove(binding);next.Bindings.Add(binding);binding.Frame=next;binding.Relative=Matrix4x4.identity;
        previous.FastBindings=false;next.FastBindings=false;
        previous.Demand-=binding.EnabledShapes;next.Demand+=binding.EnabledShapes;ResetRelation(binding);
        foreach(var shape in binding.Shapes){}        FreshReads();
    }
    internal static void ArmBatch(Frame frame)
    {
        if(!frame.DetachedIdle)return;
        // Called while the first replacement shape is still disabled. Replay
        // both components, including a previous rotation-only change.
        if(frame.Positioned)
        {
            frame.Body.position=frame.Position;
            frame.Body.rotation=frame.Rotation;
        }
        frame.DetachedIdle=false;
    }
    private static bool SyncBody(Frame frame,OwnerState owner,bool anchorActive,bool forceVerify,bool skipAliveWalk)
    {
        // Detached armor mirrors source activity, including native SetActive calls.
        if(frame.Kind==Role.Armor&&!frame.ParentedFallback&&RootSelfActive(frame,forceVerify)!=anchorActive)
        {frame.RootObject.SetActive(anchorActive);frame.RootSelfActive=anchorActive;frame.RootSelfActiveEpoch=activityEpoch;FreshReads();}
        if(!anchorActive){frame.Positioned=false;return false;}
        var read=Read(frame.AnchorRead);
        if(!read.PoseReady){MotionPoseNative.Pose(frame.Anchor,frame.AnchorId,false,out read.Position,out read.Rotation);read.PoseReady=true;}
        var position=read.Position;var rotation=read.Rotation;
        if(!MotionFrameMath.Finite(position,rotation)){return false;}
        ValidateArmorIsolation(frame,owner,position,rotation,forceVerify,skipAliveWalk);
        if(frame.IsolationFailed)return false;
        bool move=!frame.Positioned||!PhysicsValueMath.SamePosition(position,frame.Position);
        bool turn=!frame.Positioned||!PhysicsValueMath.SameRotation(rotation,frame.Rotation);
        bool target=frame.Kind==Role.Debris&&frame.Positioned&&!frame.ParentedFallback;
        if(frame.Kind==Role.Debris&&!frame.ParentedFallback)
        {
            var scale=frame.Anchor.lossyScale;            if(!DebrisRestPolicy.Finite(scale)){return false;}
            if(!PhysicsValueMath.SamePosition(scale,frame.Scale))
            {
                if(!MotionFrameMath.Near(Matrix4x4.TRS(position,rotation,scale),frame.Anchor.localToWorldMatrix))
                {
                    frame.Root.SetParent(frame.Anchor,false);frame.Root.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                    frame.Root.localScale=Vector3.one;frame.ParentedFallback=true;target=false;
                }
                else frame.Root.localScale=scale;
                frame.Scale=scale;
            }
        }
        // Kinematic targets preserve surface motion in the native contact
        // solver. Detached support actors are never teleported every step.
        var logical=frame.LogicalBody;
        bool mirror=(move||turn)&&logical is not null&&!ReferenceEquals(logical,frame.Body)&&frame.LogicalBodyId!=frame.BodyPointer&&MotionObjectLife.Live(logical,frame.LogicalBodyId);
        // A detached query frame with zero groups has no shapes to move.
        // Keep logical poses exact. The first subsequent build must wake the
        // physical body before it becomes queryable. Never defer live shapes.
        if(frame.Kind==Role.Armor&&!frame.ParentedFallback&&frame.PhysicalBatches==0&&mirror)
        {
            if(move){logical!.position=position;frame.Position=position;}
            if(turn){logical!.rotation=rotation;frame.Rotation=rotation;}
            frame.DetachedIdle=true;frame.Positioned=true;
            return true;
        }
        // Unity's combined Move submits one complete kinematic target. Never
        // defer the immediate pose of query actors or the first placement.
        if(target&&move&&turn&&!mirror)
        {
            frame.Body.Move(position,rotation);
            frame.Position=position;frame.Rotation=rotation;
            return true;
        }
        if(move)
        {
            if(target)frame.Body.MovePosition(position);
            else {frame.Body.position=position;if(frame.Kind==Role.Debris)frame.Body.MovePosition(position);}
            if(mirror)logical!.position=position;
            frame.Position=position;        }
        if(turn)
        {
            if(target)frame.Body.MoveRotation(rotation);
            else {frame.Body.rotation=rotation;if(frame.Kind==Role.Debris)frame.Body.MoveRotation(rotation);}
            if(mirror)logical!.rotation=rotation;
            frame.Rotation=rotation;        }
        frame.Positioned=true;
        return move||turn;
    }
    internal static void Sync(Vehicle vehicle,Role role)
    {
        // Physics targets use the fixed-step source pose, not an interpolated
        // render-frame pose. Initial actor construction still sets its pose.
        if(!owners.TryGetValue(vehicle.Pointer,out var owner)||!owner.Has(role))return;
        if(role==Role.Debris&&!Time.inFixedTimeStep)return;
        FreshReads();Sync(owner,role);
    }

    internal static void SyncVehicle(Vehicle vehicle)
    {
        if(vehicle is not null)SyncVehicleById(vehicle.Pointer);
    }

    private static void RecordArmorRoot(OwnerState owner)
    {
        var rr=owner.RootRead;
        if(rr.Epoch==readEpoch&&rr.PoseReady)
        {
            owner.LastArmorRootPos=rr.Position;owner.LastArmorRootRot=rr.Rotation;owner.LastArmorRootReady=true;
            return;
        }
        if(MotionObjectLife.Live(owner.Transform,rr.Id))
        {
            MotionPoseNative.Pose(owner.Transform,rr.Id,false,out owner.LastArmorRootPos,out owner.LastArmorRootRot);
            owner.LastArmorRootReady=true;
        }
        else owner.LastArmorRootReady=false;
    }
    internal static void SyncVehicleById(IntPtr vehicleId)
    {
        if(vehicleId==IntPtr.Zero||!owners.TryGetValue(vehicleId,out var owner))return;
        bool inFixed=Time.inFixedTimeStep;
        if(owner.Has(Role.Armor))
        {
            bool canDedupe=ArmorBatchNative.TopologyHooksReady&&HotNativeHooks.ApplyRotationHooked;
            long se=StructEpoch();
            long pep=se^owner.PoseEpoch;
            if(inFixed)
            {
                long stamp=FixedStamp();
                bool skip=false;
                if(canDedupe&&owner.LastArmorFixedStamp==stamp&&owner.LastArmorEpoch==pep&&owner.LastArmorRootReady
                    &&MotionObjectLife.Live(owner.Transform,owner.RootRead.Id))
                {
                    MotionPoseNative.Pose(owner.Transform,owner.RootRead.Id,false,out var rp,out var rr);
                    skip=PhysicsValueMath.SamePosition(rp,owner.LastArmorRootPos)&&PhysicsValueMath.SameRotation(rr,owner.LastArmorRootRot);
                }
                if(!skip)
                {
                    FreshReads();
                    Sync(owner,Role.Armor);
                    long donePep=StructEpoch()^owner.PoseEpoch;
                    owner.LastArmorFixedStamp=stamp;
                    owner.LastArmorEpoch=donePep;
                    owner.LastArmorFrame=Time.frameCount;
                    owner.LastArmorUpdateEpoch=donePep;
                    RecordArmorRoot(owner);
                }
            }
            else
            {
                int frame=Time.frameCount;
                if(!canDedupe||owner.LastArmorFrame!=frame||owner.LastArmorUpdateEpoch!=pep)
                {
                    FreshReads();
                    Sync(owner,Role.Armor);
                    owner.LastArmorFrame=frame;
                    owner.LastArmorUpdateEpoch=StructEpoch()^owner.PoseEpoch;
                    RecordArmorRoot(owner);
                }
            }
        }
        if(owner.Has(Role.Debris)&&inFixed)
        {
            FreshReads();
            Sync(owner,Role.Debris);
        }
    }

    private static bool Sync(OwnerState owner,Role role)
    {
        if(role==Role.Debris&&!DebrisSettings.GenerationEnabled)return false;
        
        bool changed=false,armor=role==Role.Armor;
        bool lifeCacheBase=IsLifetimeCacheValid();
        bool ownerActive=armor||Active(owner.RootRead,owner.Object,owner);
        // Splitting can append a new frame; indexed iteration intentionally
        // includes it before returning to the physics/query caller.
        for(int i=0;i<owner.Frames.Count;i++)
        {
            var frame=owner.Frames[i];if(frame.Kind!=role)continue;
            if(frame.IsolationFailed||!MotionObjectLife.Live(frame.Body,frame.BodyPointer)||!Alive(frame.AnchorRead,frame.Anchor))
            {
                RetireFrame(owner,frame,i--);
                continue;
            }
            bool forceVerify=!ArmorBatchNative.TopologyHooksReady||(unchecked(++frame.VerifyCounter)&63)==0;
            bool canCacheActive=armor&&!frame.ParentedFallback&&frame.ActivityPath.Length>0&&!forceVerify;
            if(role==Role.Debris&&MotionObjectLife.Live(frame.Root,frame.RootId))
            {
                if(RootSelfActive(frame,forceVerify)!=ownerActive){FreshReads();frame.RootObject.SetActive(ownerActive);frame.RootSelfActive=ownerActive;frame.RootSelfActiveEpoch=activityEpoch;}
                if(!ownerActive){frame.Positioned=false;continue;}
            }
            if(frame.Bindings.Count==0)
            {
                RetireFrame(owner,frame,i--);
                continue;
            }
            if(role==Role.Debris&&frame.Demand==0){frame.Positioned=false;continue;}
            bool lifeCache=!forceVerify&&lifeCacheBase;
            if(canCacheActive&&lifeCache&&frame.FastBindings&&frame.FastBindingsRevision==owner.Revision
                &&frame.TopologyValidatedEpoch==hierarchyEpoch&&frame.ActivityValidatedEpoch==activityEpoch&&frame.LifetimeValidatedEpoch==lifetimeEpoch)
            {
                changed|=SyncBody(frame,owner,Active(frame.AnchorRead,frame.AnchorObject,owner,true),false,true);
                continue;
            }
            bool mutated=false;int visibleDemand=0;
            bool? anchorActive=null;
            bool allFast=canCacheActive&&lifeCache;
            for(int j=frame.Bindings.Count-1;j>=0;j--)
            {
                var binding=frame.Bindings[j];
                bool direct=binding.SourceId==frame.AnchorId;
                if(!MotionObjectLife.Live(binding.View,binding.ViewId)||(!direct||mutated)&&!Alive(binding.SourceRead,binding.Source))
                {
                    mutated=true;allFast=false;
                    RetireBinding(owner,frame,binding);
                    frame.Bindings.RemoveAt(j);
                    continue;
                }
                if(binding.Basis is {} basis&&(!Alive(basis.ModelRead,basis.Model)||ParentId(binding.SourceRead,binding.Source,owner)!=basis.QueryView))
                {
                    basis.Release();binding.Basis=null;binding.Rigid=false;binding.Revision=-1;allFast=false;                }
                if(binding.MudguardMesh!=null)
                {
                    allFast=false;
                    bool was=binding.MirroredActive;
                    bool fitted=binding.RefreshSheet();
                    if(was!=fitted)mutated=true;
                    anchorActive=fitted;
                    if(fitted)visibleDemand+=binding.EnabledShapes;
                    continue;
                }
                bool active=Active(binding.SourceRead,binding.SourceObject,owner,canCacheActive&&!mutated);
                if(direct)anchorActive=active;
                if(binding.FittingRenderer is not null){allFast=false;if(active)active=binding.Fitted();}
                bool reactivated=active&&!binding.WasActive;binding.WasActive=active;
                if(binding.MirroredActive!=active){mutated=true;allFast=false;FreshReads();binding.ViewObject.SetActive(active);ArmorMotionBatch.ViewActivity(binding,active);FreshReads();binding.MirroredActive=active;}
                if(active)visibleDemand+=binding.EnabledShapes;
                if(!active||direct)continue;
                bool contractDue=reactivated||binding.Revision!=owner.Revision;
                if(!PrepareRelation(binding,owner,forceVerify||mutated,out bool rebuilt))
                {mutated=true;allFast=false;Split(binding,owner,binding.Relative);continue;}
                contractDue|=rebuilt;
                if(!contractDue&&binding.Rigid){continue;}
                if(!MatchesBinding(binding,owner,out var relative)){mutated=true;allFast=false;Split(binding,owner,relative);}
                if(contractDue)
                {
                    binding.Rigid=binding.Basis==null&&RigidSource(binding,owner);
                    binding.RigidParent=ParentId(binding.SourceRead,binding.Source,owner);
                    binding.Revision=owner.Revision;                }
                if(!binding.Rigid||binding.Basis!=null||binding.Revision!=owner.Revision)allFast=false;
            }
            if(frame.Bindings.Count==0)
            {
                RetireFrame(owner,frame,i--);
                continue;
            }
            bool demand=armor||visibleDemand>0;
            if(!demand){if(role==Role.Debris)frame.Positioned=false;continue;}
            // The direct binding and pose reader refer to the same native anchor.
            // SetActive, retirement and splitting can dispatch Unity callbacks.
            // Revalidate after those operations, even within this call.
            if((mutated||!armor)&&(!MotionObjectLife.Live(frame.Body,frame.BodyPointer)||!Alive(frame.AnchorRead,frame.Anchor)))continue;
            changed|=SyncBody(frame,owner,!mutated&&anchorActive.HasValue?anchorActive.Value:Active(frame.AnchorRead,frame.AnchorObject,owner,canCacheActive&&!mutated),forceVerify||mutated,false);
            if(allFast&&!mutated&&!frame.ParentedFallback&&!frame.IsolationFailed)
            {
                frame.FastBindings=true;
                frame.FastBindingsRevision=owner.Revision;
                frame.ActivityValidatedEpoch=activityEpoch;
                frame.LifetimeValidatedEpoch=lifetimeEpoch;
            }
            else frame.FastBindings=false;
        }
        return changed;
    }
    internal static void PruneExpired()
    {
        float now=Time.unscaledTime;
        if(now>=nextPrune)
        {
            nextPrune=now+5;
            foreach(var row in owners)if(row.Value.Owner==null)expired.Add(row.Key);
            foreach(var key in expired)ForgetOwner(key);
            expired.Clear();
        }
    }

    internal static void SyncAll(Role role)
    {
        if(role==Role.Debris&&!DebrisSettings.GenerationEnabled)return;
        bool inFixed=Time.inFixedTimeStep;
        if(role==Role.Debris&&!inFixed)return;
        if(role==Role.Armor&&inFixed&&ArmorBatchNative.TopologyHooksReady&&HotNativeHooks.ApplyRotationHooked)
        {
            long stamp=FixedStamp();
            long se=StructEpoch();
            long gEpoch=se^globalArmorPoseEpoch;
            if(lastSyncAllFixedStamp==stamp&&lastSyncAllEpoch==gEpoch)return;
            PruneExpired();
            FreshReads();
            int frame=Time.frameCount;
            foreach(var owner in owners.Values)
            {
                if(!owner.Has(Role.Armor))continue;
                long pep=se^owner.PoseEpoch;
                if(owner.LastArmorFixedStamp==stamp&&owner.LastArmorEpoch==pep)continue;
                Sync(owner,Role.Armor);
                long donePep=StructEpoch()^owner.PoseEpoch;
                owner.LastArmorFixedStamp=stamp;
                owner.LastArmorEpoch=donePep;
                owner.LastArmorFrame=frame;
                owner.LastArmorUpdateEpoch=donePep;
                RecordArmorRoot(owner);
                se=StructEpoch();
            }
            lastSyncAllFixedStamp=stamp;
            lastSyncAllEpoch=StructEpoch()^globalArmorPoseEpoch;
            return;
        }
        PruneExpired();
        FreshReads();
        foreach(var owner in owners.Values)
            if(owner.Has(role))Sync(owner,role);
    }
    internal static void Reset(Vehicle owner)
    {
        if(!owners.TryGetValue(owner.Pointer,out var state))return;
        hierarchyEpoch++;activityEpoch++;sceneEpoch++;lifetimeEpoch++;FreshReads();state.Revision++;state.LastArmorFixedStamp=-1;state.LastArmorFrame=-1;RefreshAxes(state);
        HotNativeHooks.InvalidateAi();
        foreach(var frame in state.Frames)
        {
            frame.Positioned=false;frame.TopologyValidatedEpoch=-1;frame.SceneValidatedEpoch=-1;frame.ActivityValidatedEpoch=-1;frame.LifetimeValidatedEpoch=-1;frame.RootSelfActiveEpoch=-1;frame.FastBindings=false;
        }
    }
    internal static void Forget(Vehicle vehicle)
        =>ForgetOwner(vehicle.Pointer);
    internal static void ForgetOwner(IntPtr key)
    {
        HotNativeHooks.InvalidateAi();
        if(!owners.Remove(key,out var owner))return;
        lastSyncAllFixedStamp=-1;
        for(int i=0;i<owner.Turrets.Count;i++)
            if(turretOwners.TryGetValue(owner.Turrets[i],out var cur)&&ReferenceEquals(cur,owner))
                turretOwners.Remove(owner.Turrets[i]);
        owner.Turrets.Clear();
        ArmorMotionBatch.Forget(key,"owner forgotten");
        for(int i=owner.Frames.Count-1;i>=0;i--)RetireFrame(owner,owner.Frames[i],i);
        Release(owner.RootRead);
    }
    
    
}

internal static class MotionFrameMath
{
    internal static bool Finite(Vector3 p,Quaternion q)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)
        &&float.IsFinite(q.x)&&float.IsFinite(q.y)&&float.IsFinite(q.z)&&float.IsFinite(q.w);
    internal static bool Near(Matrix4x4 a,Matrix4x4 b)
    {
        // Sub-millimetre numerical cancellation in distant world coordinates
        // is allowed; actual articulation is split, never silently approximated.
        // NaN (including infinity minus itself) fails <=, as does infinity.
        return MathF.Abs(a.m00-b.m00)<=.00001f&&MathF.Abs(a.m01-b.m01)<=.00001f&&MathF.Abs(a.m02-b.m02)<=.00001f&&MathF.Abs(a.m03-b.m03)<=.0002f &&
            MathF.Abs(a.m10-b.m10)<=.00001f&&MathF.Abs(a.m11-b.m11)<=.00001f&&MathF.Abs(a.m12-b.m12)<=.00001f&&MathF.Abs(a.m13-b.m13)<=.0002f &&
            MathF.Abs(a.m20-b.m20)<=.00001f&&MathF.Abs(a.m21-b.m21)<=.00001f&&MathF.Abs(a.m22-b.m22)<=.00001f&&MathF.Abs(a.m23-b.m23)<=.0002f &&
            MathF.Abs(a.m30-b.m30)<=.00001f&&MathF.Abs(a.m31-b.m31)<=.00001f&&MathF.Abs(a.m32-b.m32)<=.00001f&&MathF.Abs(a.m33-b.m33)<=.0002f;
    }
    internal static Matrix4x4 Multiply(Matrix4x4 a,Matrix4x4 b)=>new()
    {
        m00=a.m00*b.m00+a.m01*b.m10+a.m02*b.m20+a.m03*b.m30,m01=a.m00*b.m01+a.m01*b.m11+a.m02*b.m21+a.m03*b.m31,m02=a.m00*b.m02+a.m01*b.m12+a.m02*b.m22+a.m03*b.m32,m03=a.m00*b.m03+a.m01*b.m13+a.m02*b.m23+a.m03*b.m33,
        m10=a.m10*b.m00+a.m11*b.m10+a.m12*b.m20+a.m13*b.m30,m11=a.m10*b.m01+a.m11*b.m11+a.m12*b.m21+a.m13*b.m31,m12=a.m10*b.m02+a.m11*b.m12+a.m12*b.m22+a.m13*b.m32,m13=a.m10*b.m03+a.m11*b.m13+a.m12*b.m23+a.m13*b.m33,
        m20=a.m20*b.m00+a.m21*b.m10+a.m22*b.m20+a.m23*b.m30,m21=a.m20*b.m01+a.m21*b.m11+a.m22*b.m21+a.m23*b.m31,m22=a.m20*b.m02+a.m21*b.m12+a.m22*b.m22+a.m23*b.m32,m23=a.m20*b.m03+a.m21*b.m13+a.m22*b.m23+a.m23*b.m33,
        m30=a.m30*b.m00+a.m31*b.m10+a.m32*b.m20+a.m33*b.m30,m31=a.m30*b.m01+a.m31*b.m11+a.m32*b.m21+a.m33*b.m31,m32=a.m30*b.m02+a.m31*b.m12+a.m32*b.m22+a.m33*b.m32,m33=a.m30*b.m03+a.m31*b.m13+a.m32*b.m23+a.m33*b.m33
    };
}
