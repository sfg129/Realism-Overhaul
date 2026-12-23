using UnityEngine;

namespace ERRFO;

// Cases, loose links and detached belts share one oldest-first budget.
internal sealed class MachineGunDebrisBudget
{
    internal const int Layer = 15;
    // Keep cosmetic pieces below preserved vehicle-contact filters (>=1).
    // Otherwise their own layer overrides veto IgnoreRaycast contact hulls.
    internal const int ContactPriority = 0;
    internal static bool MutualCollisions=>DebrisSettings.Mutual;
    private readonly LinkedList<Ticket> items = new();
    internal int Count=>items.Count;
    internal static void ConfigureCollision(Collider collider)
    {
        int mask=1<<Layer;
        // Per-collider exclusion, not a global layer-matrix edit. Preserve
        // every other layer, including vehicle/deck support overrides.
        bool mutual=MutualCollisions;
        int beforeInclude=collider.includeLayers.value,beforeExclude=collider.excludeLayers.value;
        int include=beforeInclude&~mask,exclude=beforeExclude&~mask;
        if(collider.layerOverridePriority==ContactPriority)
        {
            if(beforeInclude==(mutual?include|mask:include)&&beforeExclude==(mutual?exclude:exclude|mask))return;
        }
        else collider.layerOverridePriority=ContactPriority;
        // Remove the opposing override before enabling the desired one. Never
        // transiently request both include and exclude for the same layer, and
        // apply masks after priority so a filter rebuild cannot erase them.
        if(mutual)
        {
            collider.excludeLayers=(LayerMask)exclude;
            collider.includeLayers=(LayerMask)(include|mask);
        }
        else
        {
            collider.includeLayers=(LayerMask)include;
            collider.excludeLayers=(LayerMask)(exclude|mask);
        }
    }

    internal sealed class Ticket
    {
        internal readonly LinkedListNode<Ticket> Node;
        internal readonly Action Retire;
        internal readonly Func<bool> Alive;
        internal float SpawnedAt;
        private Transform? spatial;
        private IntPtr spatialId;
        internal Transform? Spatial
        {
            set{spatial=value;spatialId=value?.Pointer??IntPtr.Zero;}
        }
        internal bool Within(Vector3 centre,int radius)
        {
            var source=spatial;
            if(!MotionObjectLife.Live(source,spatialId))return false;
            MotionPoseNative.Pose(source!,spatialId,false,out var position,out _);
            return DebrisSettings.Within(radius,PhysicsValueMath.Square(PhysicsValueMath.Sub(position,centre)));
        }
        internal Ticket(Action retire, Func<bool> alive)
        {
            Retire = retire;
            Alive = alive;
            Node = new LinkedListNode<Ticket>(this);
        }
    }

    internal void Add(Ticket item)
    {
        int limit=DebrisSettings.Limit;
        if(limit==0){item.Retire();return;}
        while(limit>0&&items.Count>=limit)Remove(items.First!.Value);
        item.SpawnedAt = Time.time;
        items.AddLast(item.Node);
    }

    internal void Remove(Ticket item)
    {
        var list = item.Node.List;
        if (list == null) return;
        list.Remove(item.Node);
        item.Retire();
    }

    internal void Expire(float time)
    {
        int limit=DebrisSettings.Limit;
        while(limit>=0&&items.Count>limit)Remove(items.First!.Value);
        int lifetime=DebrisSettings.Lifetime;
        while (lifetime>=0&&items.First is { } first && time-first.Value.SpawnedAt>=lifetime)
            Remove(first.Value);
    }

    internal void PruneDestroyed()
    {
        for (var node = items.First; node != null;)
        {
            var next = node.Next;
            if (!node.Value.Alive()) Remove(node.Value);
            node = next;
        }
    }

    internal void CullRadius(Vector3? centre)
    {
        int radius=DebrisSettings.Radius;
        if(radius<0)return;
        for(var node=items.First;node!=null;)
        {
            var next=node.Next;var ticket=node.Value;
            if(!centre.HasValue||!ticket.Within(centre.Value,radius))Remove(ticket);
            node=next;
        }
    }
    internal void Clear()
    {
        while (items.First is { } first) Remove(first.Value);
    }
}
