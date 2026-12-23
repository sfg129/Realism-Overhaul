using UnityEngine;
namespace ERRFO;

internal static partial class VehicleMotionFrames
{
    private static readonly Dictionary<IntPtr,HashSet<Frame>> activityFrames=new();
    private static readonly Dictionary<IntPtr,HashSet<Frame>> cloneActorFrames=new();
    private static readonly MotionAncestryCache<RelationNode> isolationAncestry=new();
    private static long ownershipFailures;
    internal static bool ExactActorAffine(Matrix4x4 matrix,Vector3 position,Quaternion rotation,Vector3 scale)
        =>DebrisRestPolicy.Finite(scale)&&MotionFrameMath.Finite(position,rotation)
            &&MotionFrameMath.Near(SupportPoseMath.Local(position,rotation,scale),matrix);

    private static void IndexActivity(Frame frame)
    {
        var nodes=new List<RelationNode>();var cloneKeys=new HashSet<IntPtr>();
        try
        {
            for(Transform? p=frame.Anchor;p!=null;p=p.parent)
            {
                if(nodes.Count==RelativeDepthLimit)throw new InvalidOperationException("armor ancestry depth");
                var obj=p.gameObject;var parent=p.parent;
                nodes.Add(new(p,AcquireSource(p,obj),parent?.Pointer??IntPtr.Zero));
                if(!activityFrames.TryGetValue(obj.Pointer,out var set))activityFrames.Add(obj.Pointer,set=new());
                set.Add(frame);
                // Component Instantiate is as important as GameObject Instantiate.
                // Register cold; unrelated clone calls never inspect engine objects.
                cloneKeys.Add(obj.Pointer);
                foreach(var component in p.GetComponents<Component>())if(component!=null)cloneKeys.Add(component.Pointer);
            }
            frame.ActivityPath=nodes.ToArray();
            for(int i=frame.ActivityPath.Length-1;i>=0;i--)
            {
                var node=frame.ActivityPath[i];
                frame.IsolationPath=isolationAncestry.Acquire(node.Read.Id,node.Parent,node,frame.IsolationPath);
            }
            frame.CloneInputs=cloneKeys.ToArray();
            foreach(var key in frame.CloneInputs)
            {if(!cloneActorFrames.TryGetValue(key,out var set))cloneActorFrames.Add(key,set=new());set.Add(frame);}
        }
        catch
        {
            frame.ActivityPath=nodes.ToArray();frame.CloneInputs=cloneKeys.ToArray();UnindexActivity(frame);throw;
        }
    }
    private static void UnindexActivity(Frame frame)
    {
        isolationAncestry.Release(frame.IsolationPath);frame.IsolationPath=null;
        frame.TopologyValidatedEpoch=-1;frame.SceneValidatedEpoch=-1;frame.FastBindings=false;
        foreach(var node in frame.ActivityPath)
        {
            if(activityFrames.TryGetValue(node.Read.ObjectId,out var set))
            {set.Remove(frame);if(set.Count==0)activityFrames.Remove(node.Read.ObjectId);}
            Release(node.Read);
        }
        frame.ActivityPath=Array.Empty<RelationNode>();
        foreach(var key in frame.CloneInputs??Array.Empty<IntPtr>())
            if(cloneActorFrames.TryGetValue(key,out var set))
            {set.Remove(frame);if(set.Count==0)cloneActorFrames.Remove(key);}
        frame.CloneInputs=Array.Empty<IntPtr>();
    }
    // Called after the real native SetActive; no hierarchy search on unrelated calls.
    internal static void ArmorSourceActivityChanged(IntPtr obj)
    {
        if(!activityFrames.TryGetValue(obj,out var set)||set.Count==0)return;
        bool changed=false;
        if(set.Count==1)
        {
            foreach(var frame in set){if(ApplySourceActivity(frame))changed=true;break;}
        }
        else
        {
            var snapshot=set.ToArray();
            for(int i=0;i<snapshot.Length;i++)if(ApplySourceActivity(snapshot[i]))changed=true;
        }
        if(changed)FreshReads();
    }
    private static bool ApplySourceActivity(Frame frame)
    {
        try
        {
            if(frame.ParentedFallback)return false;
            if(frame.Root==null||frame.Anchor==null||frame.RootObject==null||frame.AnchorObject==null)
                throw new InvalidOperationException("Armor activity source expired");
            bool active=frame.AnchorObject.activeInHierarchy;
            if(MotionPoseNative.SelfActive(frame.RootObject,frame.RootObjectId)!=active)
            {frame.RootObject.SetActive(active);frame.Positioned=false;return true;}
            return false;
        }
        catch(Exception e)
        {
            ParentArmorFallback(frame,"activity exception");
            Compatibility.Error("ArmorActorIsolation","single-frame activity fallback",e);
            return false;
        }
    }
    private static void ParentArmorFallback(Frame frame,string reason="explicit restore",IntPtr trigger=default)
    {
        if(frame.IsolationFailed)return;
        try
        {
        UnindexActivity(frame);
        if(frame.Anchor==null||frame.Root==null)throw new InvalidOperationException("Armor fallback anchor unavailable");
        frame.Root.SetParent(frame.Anchor,false);
        frame.Root.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
        frame.Root.localScale=Vector3.one;frame.RootObject.SetActive(true);
        frame.ParentedFallback=true;frame.Positioned=false;frame.TopologyValidatedEpoch=-1;frame.SceneValidatedEpoch=-1;frame.RootSelfActiveEpoch=-1;hierarchyEpoch++;activityEpoch++;sceneEpoch++;FreshReads();
        }
        catch(Exception error)
        {
            frame.IsolationFailed=true;frame.ParentedFallback=true;frame.Positioned=false;
            FreshReads();
            try{if(frame.RootObject!=null)frame.RootObject.SetActive(false);}
            catch(Exception disable){Compatibility.Error("ArmorActorIsolation","deactivate failed",disable);}
            foreach(var binding in frame.Bindings.ToArray())
                try{ArmorMotionBatch.Retire(binding,"isolation recovery failed");}
                catch(Exception retire){Compatibility.Error("ArmorActorIsolation","retire failed",retire);}
            Compatibility.Error("ArmorActorIsolation","retiring isolated frame: "+reason,error);
        }
    }
    internal static void BeforeArmorClone(IntPtr source)
    {
        if(cloneActorFrames.TryGetValue(source,out var affected))
            foreach(var frame in affected.ToArray())if(frame.Root!=null&&frame.Anchor!=null)ParentArmorFallback(frame,"clone ancestry restored",source);
        if(owners.TryGetValue(source,out var owner))
            foreach(var frame in owner.Frames)if(frame.Kind==Role.Armor&&!frame.ParentedFallback&&frame.Root!=null&&frame.Anchor!=null)ParentArmorFallback(frame,"clone owner restored",source);
    }
    internal static void RestoreArmorParents()
    {
        foreach(var frame in frames.Values)
            if(frame.Kind==Role.Armor&&!frame.ParentedFallback&&frame.Root!=null&&frame.Anchor!=null)ParentArmorFallback(frame);
    }
    internal static void RestoreArmorParent(Frame frame)
    {if(frame.Kind==Role.Armor&&!frame.ParentedFallback&&frame.Root!=null&&frame.Anchor!=null)ParentArmorFallback(frame);}
    private static void IsolateArmor(Frame frame)
    {
        frame.ParentedFallback=true;
        var scene=frame.AnchorObject.scene;
        if(!scene.IsValid()||!scene.isLoaded){return;} // Keep prefab hierarchies intact.
        // Complete query/clone/activity routes must exist before separation.
        if(!ArmorBatchNative.Ensure())return;
        try
        {
            frame.Anchor.GetPositionAndRotation(out var position,out var rotation);
            var scale=frame.Anchor.lossyScale;
            if(!ExactActorAffine(frame.Anchor.localToWorldMatrix,position,rotation,scale))
            {return;}
            // Logical damage owners must remain beneath the native Vehicle.
            // Only anonymous merged query geometry belongs to the detached actor.
            var logical=M4SplitHatch.Child("ERRFO logical armor carrier",frame.Anchor);
            frame.LogicalRoot=logical.transform;logical.layer=frame.AnchorObject.layer;
            var logicalBody=frame.LogicalBody=logical.AddComponent<Rigidbody>();frame.LogicalBodyId=logicalBody.Pointer;logicalBody.isKinematic=true;logicalBody.useGravity=false;
            logicalBody.interpolation=RigidbodyInterpolation.None;logicalBody.detectCollisions=true;
            IndexActivity(frame);
            frame.Root.SetParent(null,false);frame.Root.SetPositionAndRotation(position,rotation);frame.Root.localScale=scale;
            frame.Scale=scale;frame.ParentedFallback=false;
            frame.RootObject.SetActive(frame.AnchorObject.activeInHierarchy);frame.RootSelfActive=frame.AnchorObject.activeInHierarchy;frame.RootSelfActiveEpoch=activityEpoch;frame.TopologyValidatedEpoch=-1;frame.SceneValidatedEpoch=-1;        }
        catch(Exception e){ParentArmorFallback(frame,"isolation setup exception");Compatibility.Error("ArmorActorIsolation","parented fallback",e);}
    }
    private static void ValidateArmorIsolation(Frame frame,OwnerState owner,Vector3 position,Quaternion rotation,bool forceVerify,bool skipAliveWalk)
    {
        if(frame.Kind!=Role.Armor||frame.ParentedFallback)return;
        bool topoCached=!forceVerify&&skipAliveWalk&&frame.IsolationPath!=null&&ArmorBatchNative.TopologyHooksReady
            &&frame.TopologyValidatedEpoch==hierarchyEpoch&&frame.LifetimeValidatedEpoch==lifetimeEpoch&&frame.SceneValidatedEpoch==sceneEpoch;
        if(!topoCached&&!ValidateIsolationTopology(frame,owner,forceVerify,skipAliveWalk)){ParentArmorFallback(frame,"source topology or scene rejected");return;}
        Vector3 scale;
        if(!forceVerify&&skipAliveWalk&&frame.AffineReady&&frame.TopologyValidatedEpoch==hierarchyEpoch
            &&PhysicsValueMath.SamePosition(frame.AffinePosition,position)&&PhysicsValueMath.SameRotation(frame.AffineRotation,rotation))
        {
            scale=frame.AffineScale;
        }
        else
        {
            var matrix=Matrix(frame.AnchorRead,frame.Anchor,false,owner);
            if(frame.AffineReady&&ArmorAffineMath.Same(matrix,frame.AffineMatrix,position,frame.AffinePosition,rotation,frame.AffineRotation))
            {scale=frame.AffineScale;}
            else
            {
                if(!ArmorAffineMath.TryScale(matrix,position,rotation,out scale)){ParentArmorFallback(frame,"live affine rejected");return;}
                // Rotation of a chain of rigid transforms can perturb the
                // projected scale. Avoid dirtying all child shapes unless the
                // last submitted scale no longer fits this exact world pose.
                if(!PhysicsValueMath.SamePosition(scale,frame.Scale)&&ArmorAffineMath.ScaleNoise(frame.Scale,scale)
                    &&ExactActorAffine(matrix,position,rotation,frame.Scale))scale=frame.Scale;
                frame.AffineReady=true;frame.AffineMatrix=matrix;frame.AffinePosition=position;frame.AffineRotation=rotation;frame.AffineScale=scale;
            }
        }
        if(!PhysicsValueMath.SamePosition(scale,frame.Scale))
        {frame.Root.localScale=scale;frame.Scale=scale;FreshReads();}
    }
    private readonly struct IsolationNodeCheck:MotionAncestryCache<RelationNode>.INodeCheck
    {
        private readonly OwnerState owner;
        internal IsolationNodeCheck(OwnerState owner)=>this.owner=owner;
        public bool Check(in RelationNode node)=>Alive(node.Read,node.Transform)&&ParentId(node.Read,node.Transform,owner)==node.Parent;
    }
    private static bool ValidateIsolationNode(RelationNode node,OwnerState owner)
        =>Alive(node.Read,node.Transform)&&ParentId(node.Read,node.Transform,owner)==node.Parent;
    private static bool ValidateIsolationTopology(Frame frame,OwnerState owner,bool forceVerify,bool skipAliveWalk)
    {
        if(frame.IsolationPath==null)return false;
        bool useCache=ArmorBatchNative.TopologyHooksReady&&!forceVerify;
        if(useCache&&frame.TopologyValidatedEpoch==hierarchyEpoch)
        {
            if(!(skipAliveWalk&&frame.LifetimeValidatedEpoch==lifetimeEpoch))
            {
                var path=frame.ActivityPath;
                for(int i=0;i<path.Length;i++)
                    if(!Alive(path[i].Read,path[i].Transform))return false;
                if(IsLifetimeCacheValid())frame.LifetimeValidatedEpoch=lifetimeEpoch;
            }
        }
        else
        {
            if(!isolationAncestry.Validate(frame.IsolationPath,readEpoch,new IsolationNodeCheck(owner)))return false;
            if(ArmorBatchNative.TopologyHooksReady)frame.TopologyValidatedEpoch=hierarchyEpoch;
            if(IsLifetimeCacheValid())frame.LifetimeValidatedEpoch=lifetimeEpoch;
        }
        if(useCache&&frame.SceneValidatedEpoch==sceneEpoch)return true;
        // All verified ancestors belong to the terminal root's scene. Share
        // that source read within this operation, but retain the independent
        // owned actor's scene check (including unexpected external migration).
        var terminal=frame.ActivityPath[^1];var read=Read(terminal.Read);
        if(!read.SceneReady)
        {read.Scene=MotionPoseNative.SceneOf(read.Object,read.ObjectId);read.SceneLoaded=read.Scene.IsValid()&&read.Scene.isLoaded;read.SceneReady=true;}
        if(!read.SceneLoaded){return false;}
        if(MotionPoseNative.SceneOf(frame.RootObject,frame.RootObjectId).handle!=read.Scene.handle)
        {UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(frame.RootObject,read.Scene);sceneEpoch++;FreshReads();}
        if(ArmorBatchNative.TopologyHooksReady)frame.SceneValidatedEpoch=sceneEpoch;
        return true;
    }
    internal static void AuditArmorOwners(Vehicle owner)
    {
        foreach(var binding in ArmorBindings(owner))
        {
            if(binding.View==null)continue;
            foreach(var part in binding.View.GetComponentsInChildren<VehicleDamagablePart>(true))
            {
                if(part.rootVeh!=null&&part.rootVeh.Pointer==owner.Pointer)continue;
                ownershipFailures++;
                if(ownershipFailures<=8)Compatibility.Report("ArmorOwnership",owner.name_id,"OWNER_MISSING",part.name);
            }
        }
    }
    
}
