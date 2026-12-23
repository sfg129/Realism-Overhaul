using HarmonyLib;
using Corvostudio.Weapons;
using UnityEngine;

namespace ERRFO;

// Armor layers are independent of the one health/repair owner on each side.
// Only projectile queries use these convex planes; no Update or contact body.
internal static class GroundTrackLayers
{
    internal sealed class Surface
    {
        internal readonly VehicleDamageableTrackPart Part;
        internal readonly IntPtr Vehicle;
        internal readonly int Side,Layer;
        internal readonly bool EndWheel;
        internal readonly Vector4[] Planes;
        internal readonly Vector3 Min,Max;
        internal readonly Collider Collider;
        internal readonly int ColliderId;
        internal Surface(VehicleDamageableTrackPart part,int side,int layer,bool end,
            Vector4[] planes,Vector3 min,Vector3 max,Collider collider)
        {Part=part;Vehicle=part.rootVeh.Pointer;Side=side;Layer=layer;EndWheel=end;Min=min;Max=max;Collider=collider;ColliderId=collider.GetInstanceID();
            Planes=planes;}
        internal bool Ray(Vector3 origin,Vector3 direction,out float entry,out Vector3 normal)
        {
            entry=0;normal=default;float exit=12;
            // Cheap slab rejection before the detailed planes.
            float slabEntry=0,slabExit=12;
            for(int axis=0;axis<3;axis++)
            {
                float o=origin[axis],d=direction[axis];
                if(MathF.Abs(d)<1e-8f){if(o<Min[axis]-.0001f||o>Max[axis]+.0001f)return false;continue;}
                float a=(Min[axis]-o)/d,b=(Max[axis]-o)/d;
                if(a>b)(a,b)=(b,a);
                slabEntry=MathF.Max(slabEntry,a);slabExit=MathF.Min(slabExit,b);
                if(slabExit<slabEntry)return false;
            }
            foreach(var p in Planes)
            {
                float distance=p.x*origin.x+p.y*origin.y+p.z*origin.z+p.w;
                float dot=p.x*direction.x+p.y*direction.y+p.z*direction.z;
                if(MathF.Abs(dot)<1e-8f){if(distance>.0001f)return false;continue;}
                float t=-distance/dot;
                if(dot<0){if(t>entry){entry=t;normal=new(p.x,p.y,p.z);}}
                else exit=MathF.Min(exit,t);
                if(exit<entry-.0001f)return false;
            }
            return exit>=entry&&exit>.0001f&&entry<12;
        }
    }
    private sealed record Group(Transform Transform,Surface[] Surfaces)
    {internal readonly GameObject Object=Transform.gameObject;}
    private static readonly Dictionary<IntPtr,Group[]> vehicles=new();
    private static readonly Dictionary<IntPtr,Surface> colliders=new();
    private static readonly Dictionary<IntPtr,Group> owners=new();
    [ThreadStatic] internal static Surface? Hint;
    private static readonly Dictionary<int,Surface> trackIds=new();
    internal static Surface? FromHit(RaycastHit hit)
    {
        // Only reject definite misses. Verify positives via the live collider
        // as before, even when Unity has reused an old instance ID.
        if(hit.m_Collider!=0&&!trackIds.ContainsKey(hit.m_Collider))return null;
        return For(hit.collider);
    }
    internal static void Install(Vehicle vehicle,List<Surface> surfaces)
    {
        var groups=surfaces.GroupBy(s=>s.Part.Pointer).Select(g=>new Group(g.First().Part.transform,g.ToArray())).ToArray();
        vehicles[vehicle.Pointer]=groups;
        foreach(var group in groups)
        {owners[group.Surfaces[0].Part.Pointer]=group;foreach(var s in group.Surfaces){colliders[s.Collider.Pointer]=s;trackIds[s.ColliderId]=s;}}
    }
    internal static void Forget(Vehicle vehicle)
    {
        if(!vehicles.Remove(vehicle.Pointer,out var groups))return;
        foreach(var g in groups){owners.Remove(g.Surfaces[0].Part.Pointer);foreach(var s in g.Surfaces)
        {
            if(trackIds.TryGetValue(s.ColliderId,out var registered)&&ReferenceEquals(s,registered))trackIds.Remove(s.ColliderId);
            colliders.Remove(s.Collider.Pointer);
        }}
    }
    internal static bool Registered(VehicleDamagablePart part)=>owners.ContainsKey(part.Pointer);
    internal static bool Seen(GroundLayeredArmor.Frame? frame,Surface surface)
    {
        for(;frame!=null;frame=frame.Previous)
            if(frame.Track is {} s&&frame.Vehicle==surface.Vehicle&&s.Side==surface.Side&&s.Layer==surface.Layer)return true;
        return false;
    }
    internal static Surface? Locate(VehicleDamagablePart part,Vector3 point,Vector3 direction)
    {
        if(Hint is {} hint&&hint.Part.Pointer==part.Pointer)return hint;
        if(!owners.TryGetValue(part.Pointer,out var group)||direction.sqrMagnitude<1e-8f)return null;
        var matrix=group.Transform.worldToLocalMatrix;direction.Normalize();
        var origin=matrix.MultiplyPoint3x4(point-direction*.02f);var dir=matrix.MultiplyVector(direction);
        Surface? best=null;float nearest=float.PositiveInfinity;
        foreach(var s in group.Surfaces)
            if(s.Ray(origin,dir,out float entry,out _)&&MathF.Abs(entry-.02f)<nearest&&s.Collider.enabled)
            {best=s;nearest=MathF.Abs(entry-.02f);}
        return nearest<.025f?best:null;
    }
    internal static Surface? Next(GroundLayeredArmor.Frame frame,Vector3 point,Vector3 direction,
        ref float nearest,out Vector3 hitPoint,out Vector3 normal)
    {
        hitPoint=normal=default;Surface? found=null;
        if(!vehicles.TryGetValue(frame.Vehicle,out var groups))return null;
        foreach(var g in groups)
        {
            if(g.Transform==null||!g.Object.activeInHierarchy)continue;
            var matrix=g.Transform.worldToLocalMatrix;
            var origin=matrix.MultiplyPoint3x4(point);var dir=matrix.MultiplyVector(direction);
            foreach(var s in g.Surfaces)
            {
                if(Seen(frame,s)||
                    !s.Ray(origin,dir,out float entry,out var n)||entry>=nearest)continue;
                if(!s.Collider.enabled)continue;
                nearest=entry;found=s;hitPoint=point+direction*entry;
                normal=n.sqrMagnitude>1e-8f?matrix.transpose.MultiplyVector(n).normalized:-direction;
            }
        }
        return found;
    }
    internal static Surface? For(Collider? collider)=>collider!=null?colliders.GetValueOrDefault(collider.Pointer):null;

    internal static bool Impact(GroundLayeredArmor.Frame frame,VehicleDamageableTrackPart part,BulletData data,
        Vector3 fire,Vector3 point,Vector3 direction,float angle,Soldier shooter,short damage)
    {
        var vehicle=part.rootVeh?.TryCast<MovableVehicle>();
        if(vehicle==null||shooter==null||shooter.GetCurrentVehicle()?.Pointer==vehicle.Pointer||
            !ResourcesManager.FactionCanDamageFaction(shooter,vehicle.GetVehicleFaction()))return false;
        var root=frame;
        for(var ancestor=frame.Previous;ancestor!=null;ancestor=ancestor.Previous)
            if(ancestor.Vehicle==frame.Vehicle&&ancestor.Ammo==frame.Ammo&&ancestor.Track?.Side==frame.Track!.Side)root=ancestor;
        bool pierced=data.CalculateMmPenetrationWithFallof(Vector3.Distance(fire,point))>10;
        root.TrackEndHit|=frame.Track!.EndWheel;
        if(pierced&&data.shellType!=ShellType.Fire&&!root.TrackDamageSet)
        {root.TrackDamageSet=true;root.TrackDamage=damage>-1?damage:(short)Math.Clamp((int)data.PenetrationMaxDamage,0,short.MaxValue);}
        try
        {
            // Stop at 10mm as native tracks do; only the downstream debit differs.
            // Retain native track-to-hull damage transfer. Independent wheel
            // plates do not repeatedly reduce damage on this same side.
            short downstream=ReferenceEquals(root,frame)
                ?(short)Math.Clamp((int)(data.PenetrationMaxDamage*.8f),0,short.MaxValue):damage;
            return pierced&&data.IsAp()?GroundLayeredArmor.PassSkirt(frame,part,data,fire,point,direction,angle,shooter,downstream):pierced;
        }
        finally
        {
            if(ReferenceEquals(root,frame)&&root.TrackDamageSet&&vehicle!=null)
            {
                short amount=(short)Math.Clamp((int)root.TrackDamage*(root.TrackEndHit?2:1),0,short.MaxValue);
                vehicle.DamageTracks(amount);
            }
        }
    }
}

[HarmonyPatch(typeof(BulletInstance),nameof(BulletInstance.OnHit))]
internal static class GroundTrackHitSurface
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(RaycastHit __3,out GroundTrackLayers.Surface? __state)
    {__state=GroundTrackLayers.Hint;GroundTrackLayers.Hint=GroundTrackLayers.FromHit(__3);}
    private static Exception? Finalizer(GroundTrackLayers.Surface? __state,Exception? __exception)
    {GroundTrackLayers.Hint=__state;return __exception;}
}
