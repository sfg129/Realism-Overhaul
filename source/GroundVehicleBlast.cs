using N = System.Numerics;
using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class GroundVehicleBlast
{
    internal sealed class Context
    {
        internal Vector3 Origin;
        internal float Penetration,Damage,NearRadius,Radius;
        internal int RayMask;
        internal Soldier? Responsible;
        internal GameObject? Ignored;
        internal HitType HitType;
        internal bool Scanned,Forwarding,ArmorSynced;
        internal Il2CppReferenceArray<Collider>? Overlaps;
        internal Il2CppStructArray<RaycastHit>? RayHits;
        internal readonly Dictionary<IntPtr,bool> ArmorHits=new();
        internal readonly Dictionary<IntPtr, List<Plate>> Plates = new();
        internal readonly Stack<List<Plate>> Lists = new();
        internal readonly HashSet<IntPtr> Handled = new();
        internal readonly Dictionary<ArmorMotionBatch.Group,N.Matrix4x4> Poses=new();
        internal N.Vector3[] Scratch = Array.Empty<N.Vector3>();
    }

    internal readonly record struct Plate(VehicleDamagablePart Part, Collider Collider, Bounds Bounds, float Thickness,
        N.Matrix4x4 Matrix=default, float[][]? Vertices=null, int[][]? Faces=null);
    [ThreadStatic] private static Context? current;
    [ThreadStatic] private static Stack<Context>? pool;
    private static bool enabled,warned;

    internal static void Initialize()
    {
        if (!Compatibility.HasHook(nameof(GroundVehicleBlastScope)) || !Compatibility.HasHook(nameof(GroundVehicleBlastArmor))
            || !Compatibility.HasHook(nameof(GroundVehicleBlastWheel)))
            throw new MissingMethodException("Ground vehicle blast hooks");
        enabled = true;
    }

    internal static void Shutdown() => enabled = false;

    internal static float EffectiveRadius(float radius)
    {
        var difficulty = MatchData.Difficulty;
        return difficulty != null ? radius * (float)difficulty.explosionRadiusMultiplier : radius;
    }

    internal static Context? Begin(Vector3 origin, float damage, float penetration, float radius,
        Soldier? responsible, GameObject? ignored, HitType hitType, bool canDamage)
    {
        if (!enabled || !canDamage || !(damage > 0 && penetration >= 0 && radius > 0)
            || !float.IsFinite(damage) || !float.IsFinite(penetration)) return null;
        float nearRadius = .5f * EffectiveRadius(radius);
        if (!float.IsFinite(nearRadius) || nearRadius <= 0) return null;
        pool ??= new();
        var frame = pool.Count > 0 ? pool.Pop() : new Context();
        frame.Origin = origin;
        frame.Damage = damage;
        frame.Penetration = penetration;
        frame.NearRadius = nearRadius;
        frame.RayMask = Physics.DefaultRaycastLayers | (int)ResourcesManager.bulletMask;
        frame.Responsible = responsible;
        frame.Ignored = ignored;
        frame.HitType = hitType;
        frame.Radius=2f*nearRadius;
        // Candidate discovery cost exceeded the saved maintenance in battle.
        // Synchronize directly before the first native explosion query.
        ArmorSyncQueries.FullBlastSync();frame.ArmorSynced=true;
        current = frame;
        return frame;
    }

    internal static void End(Context? frame, Context? previous)
    {
        current = previous;
        if (frame == null) return;
        foreach (var list in frame.Plates.Values)
        {
            list.Clear();
            frame.Lists.Push(list);
        }
        frame.Plates.Clear();
        frame.Handled.Clear();
        frame.Poses.Clear();
        frame.ArmorHits.Clear();
        frame.Scanned = frame.Forwarding = frame.ArmorSynced = false;
        frame.Responsible = null;
        frame.Ignored = null;
        pool!.Push(frame);
    }

    internal static Context? Pause() { var previous = current; current = null; return previous; }

    private static bool HullArmor(VehicleDamagablePart part) =>
        !GroundLayeredArmor.IsSkirt(part) && !RoofGunArmor.Isolated(part);

    private static bool SelectionArmor(VehicleDamagablePart part)
    {
        if(!HullArmor(part))return false;
        if(!GroundLayeredArmor.AllowsDirectWeaponDamage(part))return false;
        return GroundVehicleBlastPolicy.MainArmor(GroundArmorOverlap.OuterSupport(part),
            part.TryCast<VehicleDamageableTrackPart>()!=null,part.TryCast<VehicleDamageableWheelPart>()!=null,
            part.TryCast<VehicleDamagableDetachablePart>()!=null);
    }

    private static void Scan(Context frame)
    {
        if (frame.Scanned) return;
        if(!frame.ArmorSynced)
        {
            ArmorSyncQueries.FullBlastSync();
            frame.ArmorSynced=true;
        }
        frame.Scanned = true;
        int mask = ResourcesManager.bulletMask;
        var overlaps = frame.Overlaps ??= new Il2CppReferenceArray<Collider>(128);
        int count = Physics.OverlapSphereNonAlloc(frame.Origin, frame.Radius, overlaps, mask, QueryTriggerInteraction.Ignore);
        if (count == overlaps.Length)
        {
            for (int i = 0; i < count; i++) overlaps[i] = null!;
            overlaps = Physics.OverlapSphere(frame.Origin, frame.Radius, mask, QueryTriggerInteraction.Ignore);
            count = overlaps.Length;
        }
        for (int i = 0; i < count; i++)
        {
            var collider = overlaps[i];
            overlaps[i] = null!;
            if (collider == null || collider.gameObject.GetComponent<VehicleDamagablePart>() is not { } part
                || part == null || part.rootVeh is not { } vehicle || vehicle == null || !SelectionArmor(part)
                || part.ExplosionDamageCloseLayer() != 1
                || (frame.Ignored != null && (frame.Ignored == vehicle.gameObject || frame.Ignored == collider.gameObject))
                || !GroundCrewBlast.IsGroundVehicle(vehicle) || !float.IsFinite(part.armorThickness) || part.armorThickness < 0)
                continue;
            if (!frame.Plates.TryGetValue(vehicle.Pointer, out var list))
                frame.Plates.Add(vehicle.Pointer, list = frame.Lists.Count > 0 ? frame.Lists.Pop() : new());
            if(GroundArmorQueryBatch.BoundsFor(collider,out var indexed))
            {
                // Batched shapes follow the physics carrier. Its interpolated
                // render pose can differ, so use the same pose as the BVH rays.
                N.Matrix4x4 matrix;
                if(ArmorMotionBatch.Logical(collider.Pointer,out var group,out int member))
                {
                    if(!frame.Poses.TryGetValue(group,out var carrier))
                        frame.Poses.Add(group,carrier=ArmorBatchPose.Read(group));
                    matrix=group.Members[member].Local*carrier;
                }
                else matrix=ArmorMotionBatch.M(indexed.Transform.localToWorldMatrix);
                var relative=matrix;
                relative.Translation-=ToNumerics(frame.Origin);
                for(int j=0;j<indexed.Pieces.Length;j++)
                {
                    var shape=indexed.Geometry[j];
                    list.Add(new Plate(part,collider,ArmorBatchPose.Bounds(matrix,indexed.Pieces[j]),
                        part.armorThickness,relative,shape.V,shape.T));
                }
            }
            else list.Add(new Plate(part, collider, collider.bounds, part.armorThickness));
        }
    }

    private static N.Vector3 ToNumerics(Vector3 p)=>new(p.x,p.y,p.z);
    private static Vector3 World(Context frame,N.Vector3 p)=>frame.Origin+new Vector3(p.X,p.Y,p.Z);

    // Search the actual query triangles. Bounds are only a cheap lower bound,
    // never an armor contact (especially around hatches and concave plates).
    private static float Nearest(Context frame,in Plate plate,bool near,out Vector3 point)
    {
        float near2=frame.NearRadius*frame.NearRadius;
        float best=float.PositiveInfinity;
        point=default;
        if(plate.Vertices is not {} vertices || plate.Faces is not {} faces)
        {
            var col=plate.Collider;
            if(col.TryCast<MeshCollider>() is {convex:false})
            {
                // Unindexed vanilla nonconvex meshes do not support ClosestPoint.
                // Query this collider alone so an exterior plate cannot mask mid hits.
                var box=plate.Bounds;
                for(int i=-2;i<8;i++)
                {
                    var e=box.extents;
                    var sample=i==-2?box.ClosestPoint(frame.Origin):i==-1?box.center:
                        box.center+.8f*new Vector3((i&1)==0?e.x:-e.x,(i&2)==0?e.y:-e.y,(i&4)==0?e.z:-e.z);
                    var delta=sample-frame.Origin;
                    if(delta.sqrMagnitude<1e-10f)continue;
                    if(!col.Raycast(new Ray(frame.Origin,delta),out var hit,frame.Radius))continue;
                    float d=(hit.point-frame.Origin).sqrMagnitude;
                    if((d<=near2)==near && d<best){point=hit.point;best=d;}
                }
                return best;
            }
            point=col.ClosestPoint(frame.Origin);
            float distance=(point-frame.Origin).sqrMagnitude;
            return (distance<=near2)==near?distance:float.PositiveInfinity;
        }
        if(frame.Scratch.Length<vertices.Length)frame.Scratch=new N.Vector3[vertices.Length];
        var v=frame.Scratch;
        for(int i=0;i<vertices.Length;i++)
        {
            var p=vertices[i];
            v[i]=N.Vector3.Transform(new N.Vector3(p[0],p[1],p[2]),plate.Matrix);
        }
        N.Vector3 closest=default;
        foreach(var f in faces)
        {
            var a=v[f[0]];var b=v[f[1]];var c=v[f[2]];
            var q=GroundVehicleBlastPolicy.Closest(a,b,c);
            float d=q.LengthSquared();
            if(!near && d<=near2)
            {
                var end=a.LengthSquared()>near2?a:b.LengthSquared()>near2?b:c;
                if(end.LengthSquared()<=near2)continue;
                closest=GroundVehicleBlastPolicy.OuterPoint(q,end,near2);
                best=closest.LengthSquared();
                break;
            }
            if(d<best){best=d;closest=q;}
        }
        point=World(frame,closest);
        return best;
    }

    private static bool Visible(Context frame,in Plate plate,Vector3 nearest,out Vector3 point)
    {
        var bounds=plate.Bounds;
        if (RayTo(frame,plate,nearest,out point) || RayTo(frame,plate,bounds.center,out point)) return true;
        // Nearest just populated Scratch. Spread extra samples over real faces
        // instead of aiming exclusively at empty space inside a mesh's bounds.
        if(plate.Faces is {} faces)
        {
            var v=frame.Scratch;
            int probes=0;
            int stride=(faces.Length+15)/16;
            for(int offset=0;offset<stride && probes<16;offset++)
            for(int j=offset;j<faces.Length && probes<16;j+=stride)
            {
                var f=faces[j];
                var mid=(v[f[0]]+v[f[1]]+v[f[2]])/3;
                if(mid.LengthSquared()>frame.NearRadius*frame.NearRadius)continue;
                probes++;
                if(RayTo(frame,plate,World(frame,mid),out point))return true;
            }
        }
        if ((nearest - frame.Origin).sqrMagnitude < .000025f && ContactRay(frame, plate, out point)) return true;
        var delta = bounds.center - frame.Origin;
        Vector3 side1,side2;
        if (Mathf.Abs(delta.y) >= Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.z)))
        {
            side1 = Vector3.right * bounds.extents.x;
            side2 = Vector3.forward * bounds.extents.z;
        }
        else if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.z))
        {
            side1 = Vector3.up * bounds.extents.y;
            side2 = Vector3.forward * bounds.extents.z;
        }
        else
        {
            side1 = Vector3.right * bounds.extents.x;
            side2 = Vector3.up * bounds.extents.y;
        }
        for (int a = -1; a <= 1; a++)
        for (int b = -1; b <= 1; b++)
        {
            if (a == 0 && b == 0) continue;
            if (RayTo(frame, plate, bounds.center + .65f * (side1 * a + side2 * b), out point)) return true;
        }
        return false;
    }

    private static bool ContactRay(Context frame, Plate plate, out Vector3 point)
    {
        const float depth = .012f;
        var origin = frame.Origin;
        return RayTo(frame, plate, origin - Vector3.up * depth, out point)
            || RayTo(frame, plate, origin + Vector3.up * depth, out point)
            || RayTo(frame, plate, origin - Vector3.forward * depth, out point)
            || RayTo(frame, plate, origin + Vector3.forward * depth, out point)
            || RayTo(frame, plate, origin - Vector3.right * depth, out point)
            || RayTo(frame, plate, origin + Vector3.right * depth, out point);
    }

    private static bool RayTo(Context frame, Plate plate, Vector3 sample, out Vector3 point)
    {
        point = default;
        var delta = sample - frame.Origin;
        float distance = delta.magnitude;
        if (distance < .001f) return false;
        var direction = delta / distance;
        // A short retreat allows a charge resting directly on a surface to
        // see that surface. Back-facing and obscured samples remain excluded.
        float offset = distance < .02f ? .005f : 0;
        var start = frame.Origin - direction * offset;
        float range=Mathf.Min(frame.NearRadius,distance+.01f)+offset;
        if(!Physics.Raycast(start,direction,out var hit,range,frame.RayMask,QueryTriggerInteraction.Ignore)
            || hit.collider is not {} first || first==null)return false;
        if(first.Pointer!=plate.Collider.Pointer)
        {
            if(ArmorHit(frame,first))return false;
            // A soldier or another non-armor collider does not count as armor.
            // The nonallocating query is unordered, so find the first armor hit.
            var ray=new Ray(start,direction);
            var hits=frame.RayHits??=new Il2CppStructArray<RaycastHit>(16);
            int count;
            while((count=Physics.RaycastNonAlloc(ray,hits,range,frame.RayMask,QueryTriggerInteraction.Ignore))>=hits.Length)
            {
                if(hits.Length>=1024)return false;
                hits=frame.RayHits=new Il2CppStructArray<RaycastHit>(2*hits.Length);
            }
            float best=float.PositiveInfinity;
            bool visible=false;
            for(int i=0;i<count;i++)
            {
                var candidate=hits[i];
                float d=(candidate.point-start).sqrMagnitude;
                if(d>=best || candidate.collider is not {} col || col==null || !ArmorHit(frame,col))continue;
                best=d;
                hit=candidate;
                visible=col.Pointer==plate.Collider.Pointer;
            }
            if(!visible)return false;
        }
        point=hit.point;
        return (point-frame.Origin).sqrMagnitude<=frame.NearRadius*frame.NearRadius;
    }

    private static bool ArmorHit(Context frame,Collider collider)
    {
        if(!frame.ArmorHits.TryGetValue(collider.Pointer,out bool armor))
        {
            armor=collider.GetComponentInParent<VehicleDamagablePart>()!=null;
            frame.ArmorHits.Add(collider.Pointer,armor);
        }
        return armor;
    }

    // A distinct method lets the probe report both choices, including a failed
    // search, without a logging or allocation cost when the probe is absent.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static VehicleDamagablePart? Choose(Vehicle vehicle, VehicleDamagablePart? native, out Vector3 point)
    {
        point = default;
        var frame = current!;
        Scan(frame);
        if (!frame.Plates.TryGetValue(vehicle.Pointer, out var list)) return null;
        // First visible plate in thickness order wins, even if it stops the blast.
        // Never use the native bounds winner as a thickness cap or fallback.
        list.Sort(static (a,b)=>a.Thickness.CompareTo(b.Thickness));
        float near2=frame.NearRadius*frame.NearRadius;
        foreach(var plate in list)
        {
            if((plate.Bounds.ClosestPoint(frame.Origin)-frame.Origin).sqrMagnitude>near2+.0001f || !Live(plate))continue;
            if(Nearest(frame,plate,true,out var nearest)<=near2 && Visible(frame,plate,nearest,out point))
                return plate.Part;
        }
        float best=frame.Radius*frame.Radius;
        VehicleDamagablePart? selected=null;
        foreach(var plate in list)
        {
            if((plate.Bounds.ClosestPoint(frame.Origin)-frame.Origin).sqrMagnitude>best+.0001f || !Live(plate))continue;
            float d=Nearest(frame,plate,false,out var nearest);
            if(!(d>near2 && d<=best) || (d==best && selected!=null))continue;
            best=d;
            selected=plate.Part;
            point=nearest;
        }
        return selected;
    }

    private static bool Live(in Plate plate)=>plate.Part!=null && plate.Collider!=null
        && plate.Collider.enabled && plate.Collider.gameObject.activeInHierarchy;

    internal static bool WheelInRange(VehicleDamageableWheelPart part,Vector3 contact)
        => current is not {} frame || part==null || part.rootVeh is not {} vehicle ||
           vehicle==null || !GroundCrewBlast.IsGroundVehicle(vehicle) ||
           (contact-frame.Origin).sqrMagnitude<=frame.Radius*frame.Radius;

    private static void Apply(Context frame, VehicleDamagablePart selected, Vector3 point)
    {
        frame.Forwarding = true;
        try { selected.TryDamageWithExplosion(frame.Penetration, frame.Damage, point, frame.Responsible, frame.HitType); }
        finally { frame.Forwarding = false; }
    }

    internal static bool OnNativeArmor(VehicleDamagablePart part)
    {
        if (current is not { Forwarding: false } frame || part == null || part.rootVeh is not { } vehicle
            || vehicle == null || !GroundCrewBlast.IsGroundVehicle(vehicle) || part.ExplosionDamageCloseLayer() != 1)
            return true;
        if (!frame.Handled.Add(vehicle.Pointer)) return false;
        var selected = Choose(vehicle, part, out var point);
        if (selected == null) return false;
        // The stock damage method is still used for eligibility, the strict
        // penetration threshold, component damage and ordinary feedback.
        try { Apply(frame, selected, point); }
        catch (Exception error) { Warn(error); }
        return false;
    }

    internal static bool Finish(Context frame)
    {
        Scan(frame);
        bool applied = false;
        foreach (var pair in frame.Plates)
        {
            if (!frame.Handled.Add(pair.Key)) continue;
            var part = pair.Value[0].Part;
            if (part == null) {  continue; }
            var vehicle = part.rootVeh;
            if (vehicle == null) {  continue; }
            if (Choose(vehicle, null, out var point) is not { } selected || selected == null) continue;
            try { Apply(frame, selected, point); applied = true; }
            catch (Exception error) {  Warn(error); }
        }
        return applied;
    }

    internal static void Warn(Exception error)
    {
        if (warned) return;
        warned = true;
        Compatibility.Error("GroundVehicleBlast", "blast armor selection", error);
    }
}

[HarmonyPatch(typeof(Explosion), nameof(Explosion.CreateExplosion))]
internal static class GroundVehicleBlastScope
{
    private static void Prefix(Vector3 __0, float __1, float __2, float __3, Soldier? __4,
        GameObject? __5, HitType __6, bool __7, out (GroundVehicleBlast.Context? Frame, GroundVehicleBlast.Context? Previous) __state)
    {
        __state = (null, GroundVehicleBlast.Pause());
        try { __state.Frame = GroundVehicleBlast.Begin(__0, __1, __2, __3, __4, __5, __6, __7); }
        catch (Exception error) { GroundVehicleBlast.Warn(error); }
    }

    private static void Postfix(ref bool __result, (GroundVehicleBlast.Context? Frame, GroundVehicleBlast.Context? Previous) __state)
    {
        try { if (__state.Frame is { } frame && GroundVehicleBlast.Finish(frame)) __result = true; }
        catch (Exception error) { GroundVehicleBlast.Warn(error); }
    }

    private static Exception? Finalizer(Exception? __exception,
        (GroundVehicleBlast.Context? Frame, GroundVehicleBlast.Context? Previous) __state)
    {
        GroundVehicleBlast.End(__state.Frame, __state.Previous);
        return __exception;
    }
}

[HarmonyPatch(typeof(VehicleDamagablePart), nameof(VehicleDamagablePart.TryDamageWithExplosion))]
internal static class GroundVehicleBlastArmor
{
    [HarmonyPriority(Priority.First + 20)]
    private static bool Prefix(VehicleDamagablePart __instance)
    {
        try { return GroundVehicleBlast.OnNativeArmor(__instance); }
        catch (Exception error) { GroundVehicleBlast.Warn(error); return false; }
    }
}

// The native track callback keeps its own layer and table cutoff. Wheeled
// vehicles have a separate override which may only run inside the full radius.
[HarmonyPatch(typeof(VehicleDamageableWheelPart), nameof(VehicleDamageableWheelPart.TryDamageWithExplosion))]
internal static class GroundVehicleBlastWheel
{
    [HarmonyPriority(Priority.First + 20)]
    private static bool Prefix(VehicleDamageableWheelPart __instance,Vector3 __2)
        => GroundVehicleBlast.WheelInRange(__instance,__2);
}
