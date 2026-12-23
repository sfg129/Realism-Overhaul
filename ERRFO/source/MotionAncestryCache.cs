namespace ERRFO;

// Shared immutable topology contracts. Only the validation result is memoized,
// and only for one caller-supplied operation epoch. No Unity discovery or timers.
internal sealed class MotionAncestryCache<T>
{
    internal sealed class Node
    {
        internal readonly IntPtr Id,Parent;
        internal readonly T Value;
        internal readonly Node? Tail;
        internal int Users;
        internal long Epoch;
        internal bool Ready,Valid;
        internal Node(IntPtr id,IntPtr parent,T value,Node? tail)
        {Id=id;Parent=parent;Value=value;Tail=tail;}
    }
    private readonly Dictionary<(IntPtr,IntPtr,Node?),Node> nodes=new();
    internal int Count=>nodes.Count;
    internal Node Acquire(IntPtr id,IntPtr parent,T value,Node? tail)
    {
        var key=(id,parent,tail);
        if(!nodes.TryGetValue(key,out var node))nodes.Add(key,node=new(id,parent,value,tail));
        node.Users++;return node;
    }
    internal void Release(Node? path)
    {
        for(var node=path;node!=null;node=node.Tail)
            if(node.Users>0&&--node.Users==0)nodes.Remove((node.Id,node.Parent,node.Tail));
    }
    internal bool Validate(Node? node,long epoch,Func<T,bool> check)
    {
        if(node==null)return true;
        if(node.Ready&&node.Epoch==epoch){return node.Valid;}
        // Do not publish a successful suffix before its entire ancestry passes.
        bool valid=check(node.Value)&&Validate(node.Tail,epoch,check);
        node.Epoch=epoch;node.Ready=true;node.Valid=valid;
        return valid;
    }
    internal interface INodeCheck
    {
        bool Check(in T value);
    }
    internal bool Validate<TCheck>(Node? node,long epoch,TCheck check) where TCheck:struct,INodeCheck
    {
        if(node==null)return true;
        if(node.Ready&&node.Epoch==epoch)return node.Valid;
        bool valid=true;
        Node? cur=node;
        for(;cur!=null;cur=cur.Tail)
        {
            if(cur.Ready&&cur.Epoch==epoch){valid=cur.Valid;break;}
            if(!check.Check(in cur.Value)){valid=false;break;}
        }
        for(var mark=node;mark!=null&&!ReferenceEquals(mark,cur);mark=mark.Tail)
        {mark.Epoch=epoch;mark.Ready=true;mark.Valid=valid;}
        if(cur!=null&&!valid&&(!cur.Ready||cur.Epoch!=epoch))
        {cur.Epoch=epoch;cur.Ready=true;cur.Valid=false;}
        return valid;
    }
}
