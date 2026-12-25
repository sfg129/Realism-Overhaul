using UnityEngine;
using V=System.Numerics.Vector3;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    // Managed snapshots only. No retained Unity objects or scene-wide physics queries.
    private sealed class Traffic
    {
        internal V Centre,Velocity,Course;
        internal string Side="";
        internal float Stamp,Floor;
        internal AircraftSeparation.Pass Turn;
        internal IntPtr Hazard;
        internal bool Yield;
    }
    private static readonly Dictionary<IntPtr,Traffic> traffic=new();

    private static void UpdateTraffic(AIPlane ai,bool controlled)
    {
        if(WorkshopAiIsolation.Active)return;
        var plane=ai.veh;
        if(plane==null)return;
        var id=plane.Pointer;
        float now=Time.time;
        if(traffic.TryGetValue(id,out var self) && now-self.Stamp is >=0 and <.1f)return;
        if(plane.isGrounded || plane.life<=0 || plane.IsDisabled())
        {traffic.Remove(id);returns.Remove(id);return;}
        var body=plane.GetRigidbody();
        if(body==null)return;
        if(self==null)traffic[id]=self=new();
        var centre=body.worldCenterOfMass;
        self.Stamp=now;
        self.Centre=N(centre);
        self.Velocity=N(body.GetPointVelocity(centre));
        self.Side=plane.GetVehicleFaction();
        self.Yield=false;
        if(!controlled || !Local(plane) || string.IsNullOrEmpty(self.Side))return;
        float best=float.PositiveInfinity;
        IntPtr selected=IntPtr.Zero;
        V delta=default,relative=default;
        foreach(var (key,b) in traffic)
        {
            float age=now-b.Stamp;
            if(key==id || age is <0 or >.35f || string.IsNullOrEmpty(b.Side))continue;
            var offset=b.Centre+b.Velocity*age-self.Centre;
            if(offset.LengthSquared()>850*850)continue;
            var v=b.Velocity-self.Velocity;
            float risk=AircraftSeparation.Threat(offset,v);
            if(!float.IsFinite(risk) && key!=self.Hazard)continue;
            // Hold a chosen escape unless a more imminent encounter intervenes.
            float score=float.IsFinite(risk)?risk-(key==self.Hazard ? .3f : 0):3f;
            if(score>=best)continue;
            selected=key;delta=offset;relative=v;best=score;
        }
        var previous=self.Hazard;
        self.Hazard=selected;
        if(selected==IntPtr.Zero){self.Turn=default;return;}
        self.Yield=self.Turn.Guide(selected,now,N(plane.transform.forward),delta,relative,out self.Course,self.Velocity.Length(),true);
        if(self.Yield)
        {
            if(previous!=selected)Observe(ai,ResourcesManager.IsEnemyFaction(self.Side,traffic[selected].Side)
                ?"traffic-enemy":"traffic-friendly");
            var ahead=U(self.Course)*Math.Max(220,self.Velocity.Length()*2);
            self.Floor=Math.Max(ResourcesManager.GetTerrainHeght(centre),Math.Max(
                ResourcesManager.GetTerrainHeght(centre+ahead*.5f),ResourcesManager.GetTerrainHeght(centre+ahead)));
        }
        else self.Hazard=IntPtr.Zero;
    }

    private static bool YieldToTraffic(AIPlane ai,VehiclePlane plane,ref Quaternion rotation)
    {
        if(ai.planeState is not (FlightState.targetingPlane or FlightState.flyingAroundArea or
            FlightState.preparingDive or FlightState.doingDive or FlightState.exitDive or
            FlightState.goingTorefill or FlightState.doingRefill) ||
           !traffic.TryGetValue(plane.Pointer,out var t) || !t.Yield || Time.time-t.Stamp>.35f ||
           WorkshopAiIsolation.Active || !Local(plane))return false;
        var course=U(t.Course);
        course.y=Math.Max(course.y,Math.Clamp((t.Floor+80-t.Centre.Y)/180,0,1));
        rotation=ai.RotationTo(U(t.Centre)+course*500);
        plane.SetMoveDir(new Vector2(0,1));
        return true;
    }
}
