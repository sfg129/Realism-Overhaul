using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using static ERRFO.PhysicsValueMath;

namespace ERRFO;

// A missed-contact guard for native rigidbodies, not a second motion solver.
// Query only actual debris proxies; never the solid stock opening caps or
// projectile-only armor. Resting bodies and normal native contacts skip it.
internal static class DebrisSurfaceSweep
{
    private static readonly Il2CppStructArray<RaycastHit> hits=new(32),overflow=new(128);
    private static readonly HashSet<IntPtr> reported=new();
    internal static void Seed(Rigidbody body,MachineGunDebrisSpace? space,ref Vector3 previous)
    {previous=space?.Owner!=null?DebrisStepCache.LocalPoint(space.OwnerTransform,body.position):body.position;}
    // Reject only when BOTH endpoints are outside the same face. Keep the
    // original segment test, native sweep and nearest valid contact for all others.
    internal static bool Outside(Vector3 a,Vector3 b,Vector3 lo,Vector3 hi)
        => a.x<lo.x&&b.x<lo.x || a.x>hi.x&&b.x>hi.x ||
           a.y<lo.y&&b.y<lo.y || a.y>hi.y&&b.y>hi.y ||
           a.z<lo.z&&b.z<lo.z || a.z>hi.z&&b.z>hi.z;
    internal static bool Recover(Rigidbody body,Collider shape,MachineGunDebrisSpace space,ref Vector3 previous)
    {
        var frame=space.OwnerTransform;
        var current=body.position;
        var local=DebrisStepCache.LocalPoint(frame,current);
        var localStart=previous;var delta=Sub(local,localStart);previous=local;
        if(!space.VehicleSurfaces.ContactsEnabled)
        {
            return false;
        }
        float distanceSquared=Square(delta);
        if(distanceSquared<.000036f||Outside(localStart,local,space.VehicleSurfaces.SweepMin,space.VehicleSurfaces.SweepMax)
            ||body.IsSleeping())return false;
        float localLength=MathF.Sqrt(distanceSquared);
        if(!space.VehicleSurfaces.LocalBounds.IntersectRay(new Ray(localStart,Scale(delta,1/localLength)),out float entry)||entry>localLength)return false;
        var start=DebrisStepCache.WorldPoint(frame,localStart);
        var travel=Sub(current,start);float length=MathF.Sqrt(Square(travel));
        if(length<.006f)return false;
        var ray=new Ray(start,Scale(travel,1/length));var buffer=hits;
        int count=Physics.RaycastNonAlloc(ray,buffer,length,1<<VehicleDebrisSurfaces.ProxyLayer,QueryTriggerInteraction.Ignore);
        if(count==buffer.Length){buffer=overflow;count=Physics.RaycastNonAlloc(ray,buffer,length,1<<VehicleDebrisSurfaces.ProxyLayer,QueryTriggerInteraction.Ignore);}
        float nearest=float.PositiveInfinity;RaycastHit best=default;
        for(int i=0;i<count;i++)
        {
            var hit=buffer[i];
            if(hit.distance>=nearest||!space.VehicleSurfaces.TrySupport(hit.m_Collider,out var collider)||
               collider==null||!DebrisStepCache.ValidSupport(collider)||space.IgnoresMount(collider))continue;
            if(Dot(hit.normal,travel)>=0)continue;
            nearest=hit.distance;best=hit;
        }
        if(!float.IsFinite(nearest))return false;
        var normal=Unit(best.normal);
        var extents=shape.bounds.extents;
        float clearance=Math.Clamp(MathF.Abs(normal.x)*extents.x+MathF.Abs(normal.y)*extents.y+MathF.Abs(normal.z)*extents.z,.003f,.065f)+.0015f;
        body.position=Add(best.point,Scale(normal,clearance));
        var carrier=space.CarrierBody;
        var inherited=carrier!=null?DebrisStepCache.PointVelocity(carrier,best.point):default;
        var relative=Sub(body.velocity,inherited);float into=Dot(relative,normal);
        if(into<0)body.velocity=Sub(Add(inherited,relative),Scale(normal,into*1.1f));
        body.WakeUp();Seed(body,space,ref previous);        if(reported.Add(space.Owner.Pointer))Plugin.Logger.LogInfo("DEBRIS CONTACT GUARD: vehicle="+space.Owner.name_id+"; missed crossing recovered against prepared visible support; native physics retained");
        return true;
    }
    internal static void Forget(IntPtr owner)=>reported.Remove(owner);
    internal static void Clear(){reported.Clear();}
}
