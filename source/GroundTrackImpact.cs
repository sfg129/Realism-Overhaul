using UnityEngine;

namespace ERRFO;

// Only end-wheel tags: no independent wheel health, layer traversal, extra
// collision bodies or per-frame work. Keep the reduced fitted geometry.
internal static class GroundTrackImpact
{
    private sealed record EndSurface(Collider Collider,Bounds LocalBounds);
    private sealed record Owner(Transform Transform,EndSurface[] Surfaces,IntPtr[] Aliases);
    private static readonly Dictionary<IntPtr,Owner> owners=new();
    private static readonly HashSet<IntPtr> endColliders=new();
    internal static void Register(VehicleDamageableTrackPart part,IEnumerable<Collider> ends,IEnumerable<Collider>? aliases=null)
    {
        Forget(part.Pointer);
        var surfaces=ends.Select(c=>new EndSurface(c,c.TryCast<MeshCollider>()!.sharedMesh.bounds)).ToArray();
        var aliasPtrs=aliases==null?Array.Empty<IntPtr>():aliases.Where(c=>c!=null).Select(c=>c.Pointer).ToArray();
        owners[part.Pointer]=new(part.transform,surfaces,aliasPtrs);
        foreach(var s in surfaces)endColliders.Add(s.Collider.Pointer);
        foreach(var p in aliasPtrs)endColliders.Add(p);
    }
    internal static void Forget(IntPtr part)
    {
        if(owners.Remove(part,out var owner))
        {
            foreach(var s in owner.Surfaces)endColliders.Remove(s.Collider.Pointer);
            foreach(var p in owner.Aliases)endColliders.Remove(p);
        }
    }
    internal static bool EndCollider(Collider collider)=>endColliders.Contains(collider.Pointer);
    internal static bool EndAt(VehicleDamagablePart part,Vector3 point)
    {
        if(!owners.TryGetValue(part.Pointer,out var owner))return false;
        var local=owner.Transform.InverseTransformPoint(point);
        foreach(var s in owner.Surfaces)
        {
            if(s.LocalBounds.SqrDistance(local)>.000025f)continue;
            if(s.Collider!=null&&s.Collider.enabled&&s.Collider.gameObject.activeInHierarchy
                &&(s.Collider.ClosestPoint(point)-point).sqrMagnitude<=.000025f)return true;
        }
        return false;
    }
    internal static float Debit(ShellType original)=>original==ShellType.AP?5f:10f;
    internal static short Damage(short amount,bool end)=>
        (short)Math.Clamp((int)amount*(end?2:1),0,short.MaxValue);
    internal static void MarkEnd(GroundLayeredArmor.Frame frame)
    {(GroundLayeredArmor.PreviousOwner(frame)??frame).TrackEndHit=true;}
    internal static bool Impact(GroundLayeredArmor.Frame frame,VehicleDamagablePart part,BulletData data,
        Vector3 fire,Vector3 point,Vector3 direction,float angle,Soldier shooter,short damage)
    {
        var vehicle=part.rootVeh?.TryCast<MovableVehicle>();
        if(vehicle==null||shooter==null||shooter.GetCurrentVehicle()?.Pointer==vehicle.Pointer
            ||!ResourcesManager.FactionCanDamageFaction(shooter,vehicle.GetVehicleFaction()))return false;
        bool pierced=data.CalculateMmPenetrationWithFallof(Vector3.Distance(fire,point))>10;
        frame.TrackEndHit=EndAt(part,point);
        short amount=damage>-1?damage:(short)Math.Clamp((int)data.PenetrationMaxDamage,0,short.MaxValue);
        try
        {
            // Match the native track's 0.8 downstream damage and 1.1m reach.
            // Repeated convex pieces on this owner never apply damage twice.
            short downstream=(short)Math.Clamp((int)(data.PenetrationMaxDamage*.8f),0,short.MaxValue);
            return pierced&&data.IsAp()
                ?GroundLayeredArmor.PassSkirt(frame,part,data,fire,point,direction,angle,shooter,downstream,true,1.1f)
                :pierced;
        }
        finally
        {
            if(pierced&&data.shellType!=ShellType.Fire)
            {
                vehicle.DamageTracks(Damage(amount,frame.TrackEndHit));
                // GroundMotion updates localized visuals itself. Retain native
                // destruction-state updates if its optional state is unavailable.
                if(GroundMotion.Find(vehicle)==null&&part.TryCast<VehicleDamageableTrackPart>() is {} track)
                    track.SetTracksDestroyed(vehicle.GetPercentageDamageFor(VehicleInternalPart.tracks)==0);
            }
        }
    }
}
