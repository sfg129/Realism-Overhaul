using UnityEngine;
namespace ERRFO;

internal static partial class VehicleMotionFrames
{
    internal readonly record struct RelationNode(Transform Transform,PoseRead Read,IntPtr Parent);
    internal sealed class RelativePath
    {
        internal readonly IntPtr Model,Anchor;
        internal readonly RelationNode[] Nodes;
        internal readonly MotionAncestryCache<RelationNode>.Node? Topology;
        private bool released;
        internal long ProductVersion;
        internal long AcceptedProduct=-1,AcceptedMarker=-1,TopologyValidatedEpoch=-1;
        internal Matrix4x4 Product;
        internal RelativePath(IntPtr model,IntPtr anchor,RelationNode[] nodes)
        {
            Model=model;Anchor=anchor;Nodes=nodes;
            for(int i=nodes.Length-1;i>=0;i--)
            {var node=nodes[i];Topology=relationAncestry.Acquire(node.Read.Id,node.Parent,node,Topology);}
                    }
        internal void Release()
        {
            if(released)return;released=true;
            relationAncestry.Release(Topology);
            foreach(var node in Nodes)VehicleMotionFrames.Release(node.Read);
        }
    }
    private const int RelativeDepthLimit=64;
    private static readonly MotionAncestryCache<RelationNode> relationAncestry=new();
    // Cold construction captures the true ancestry, not the detached query
    // actor. Every live check validates parents; only operation-local TRS
    // snapshots are reused. No world-coordinate subtraction is involved.
    private static RelativePath? CreateRelation(Transform model,Transform anchor)
    {
        if(model.Pointer==anchor.Pointer)return new(model.Pointer,anchor.Pointer,Array.Empty<RelationNode>());
        var pending=new List<(Transform Transform,IntPtr Parent)>();
        var current=model;
        while(current!=null&&current.Pointer!=anchor.Pointer)
        {
            if(pending.Count>=RelativeDepthLimit)return null;
            var parent=current.parent;if(parent==null)return null;
            pending.Add((current,parent.Pointer));current=parent;
        }
        if(current==null)return null;
        var nodes=new RelationNode[pending.Count];int acquired=0;
        try
        {
            for(int i=0;i<nodes.Length;i++)
            {var n=pending[i];nodes[i]=new(n.Transform,AcquireSource(n.Transform,n.Transform.gameObject),n.Parent);acquired++;}
            return new(model.Pointer,anchor.Pointer,nodes);
        }
        catch{for(int i=0;i<acquired;i++)Release(nodes[i].Read);throw;}
    }
    private static bool RelationParents(RelativePath relation,OwnerState owner,bool forceVerify=false)
    {
        if(ArmorBatchNative.TopologyHooksReady&&!forceVerify&&relation.TopologyValidatedEpoch==hierarchyEpoch)
        {
            var nodes=relation.Nodes;
            for(int i=0;i<nodes.Length;i++)
                if(!Alive(nodes[i].Read,nodes[i].Transform))return false;
            return true;
        }
        if(!relationAncestry.Validate(relation.Topology,readEpoch,new IsolationNodeCheck(owner)))return false;
        if(ArmorBatchNative.TopologyHooksReady)relation.TopologyValidatedEpoch=hierarchyEpoch;
        return true;
    }
    private static bool ValidateRelationNode(RelationNode node,OwnerState owner)
        =>Alive(node.Read,node.Transform)&&ParentId(node.Read,node.Transform,owner)==node.Parent;
    private static Matrix4x4 EvaluateRelation(RelativePath relation,OwnerState owner)
    {
        var nodes=relation.Nodes;
        if(nodes.Length==0)return SupportPoseMath.Identity;
        var value=Local(nodes[0].Read,nodes[0].Transform,owner);
        if(nodes.Length==1){relation.ProductVersion=nodes[0].Read.LocalVersion;return value;}
        // Versions increase globally on any changed TRS. A new path always starts
        // cold. Shared nodes may have been refreshed by another path this step.
        long newest=nodes[0].Read.LocalVersion;
        for(int i=1;i<nodes.Length;i++)
        {
            ref readonly var node=ref nodes[i];
            Local(node.Read,node.Transform,owner);
            newest=Math.Max(newest,node.Read.LocalVersion);
        }
        if(relation.ProductVersion==newest)return relation.Product;
        for(int i=1;i<nodes.Length;i++)
            value=MotionFrameMath.Multiply(nodes[i].Read.Local,value);
        relation.Product=value;
        relation.ProductVersion=newest;
        return value;
    }
    private static bool PrepareRelation(Binding binding,OwnerState owner,bool forceVerify,out bool changed)
    {
        changed=false;var model=binding.Basis?.Model??binding.Source;
        var modelId=binding.Basis?.ModelRead.Id??binding.SourceId;
        if(binding.Relation is {} old&&old.Model==modelId&&old.Anchor==binding.Frame.AnchorId&&RelationParents(old,owner,forceVerify))return true;
        changed=true;binding.Rigid=false;binding.Revision=-1;
        binding.Relation?.Release();binding.Relation=null;
        var next=CreateRelation(model,binding.Frame.Anchor);        if(next==null)return false;
        binding.Relation=next;return RelationParents(next,owner,true);
    }
    private static bool MatchesBinding(Binding binding,OwnerState owner,out Matrix4x4 relative)
    {
        // Parent validation and live local TRS reads still run on every sync.
        // Cache successful comparisons only. A split creates a new path.
        var path=binding.Relation!;
        relative=EvaluateRelation(path,owner);
        long marker=0;
        if(binding.Basis!=null)
        {
            Local(binding.SourceRead,binding.Source,owner);
            marker=binding.SourceRead.LocalVersion;
        }
        if(path.AcceptedProduct==path.ProductVersion&&path.AcceptedMarker==marker)return true;
        if(binding.Basis!=null)relative=MotionFrameMath.Multiply(relative,binding.SourceRead.Local);
        if(!MotionFrameMath.Near(relative,binding.Relative))return false;
        path.AcceptedProduct=path.ProductVersion;
        path.AcceptedMarker=marker;
        return true;
    }
    private static void ResetRelation(Binding binding)
    {
        binding.Relation?.Release();binding.Relation=null;
        binding.Relation=CreateRelation(binding.Basis?.Model??binding.Source,binding.Frame.Anchor);
    }
    
}
