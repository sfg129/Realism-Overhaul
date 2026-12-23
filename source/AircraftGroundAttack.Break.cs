using UnityEngine;
using Roll=UnityEngine.Random;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private sealed class Departure
    {
        internal readonly Vector3 Course;
        internal readonly float Start,End;
        internal float Recheck;
        internal bool Dive;
        internal Departure(Vector3 forward,float now,bool dive)
        {
            Course=new Vector3(forward.x,0,forward.z).normalized;
            Start=now;
            End=now+Roll.Range(3f,5f);
            Dive=dive;
        }
    }

    // This history outlives an individual pursuit, not the plane. No Unity
    // objects or target locks are retained across native target selection.
    private static readonly Dictionary<IntPtr,(IntPtr Opponent,float Time)> departures=new();
    private static float LastDeparture(IntPtr plane,IntPtr target,float now)
        => departures.TryGetValue(plane,out var entry) && entry.Opponent==target &&
           now>=entry.Time && now-entry.Time<90 ? entry.Time : float.NegativeInfinity;

    private static bool TakeTurn(IntPtr plane,IntPtr target,Pursuit p,float now)
    {
        float own=LastDeparture(plane,target,now),other=LastDeparture(target,plane,now);
        if(now-Math.Max(own,other)<8)return false;
        if(!pursuits.TryGetValue(target,out var peer) || peer.Orbit.Opponent!=plane ||
           now-peer.Orbit.Last>.5f)return true;
        if(peer.Exit!=null)return false;
        // Only nominate an opponent when its own detector qualifies too.
        // Allow for different AI update order and slightly different turn rates.
        if(peer.Orbit.StalledSince==0)return now-p.Orbit.StalledSince>=1;
        if(p.Orbit.Nominated)return true;
        if(peer.Orbit.Nominated)return false;
        if(AircraftOrbitPolicy.ChooseSelf(p.Orbit.Angle,peer.Orbit.Angle,own,other,Roll.Range(0f,1f)))return true;
        peer.Orbit.Nominated=true;
        return false;
    }

    private static bool ClearBelow(VehiclePlane plane,Vector3 pos,Departure exit,float now)
    {
        var body=plane.GetRigidbody();
        if(body==null)return false;
        float speed=body.GetPointVelocity(body.worldCenterOfMass).magnitude;
        if(!float.IsFinite(speed))return false;
        float travel=Math.Max(70,speed)*(exit.End-now+1.5f);
        float terrain=ResourcesManager.GetTerrainHeght(pos);
        for(int i=1;i<=3;i++)
            terrain=Math.Max(terrain,ResourcesManager.GetTerrainHeght(pos+exit.Course*(travel*i/3)));
        return AircraftOrbitPolicy.DiveClear(pos.y,terrain,travel);
    }

    private static void SteerAir(AIPlane ai,VehiclePlane plane,Pursuit p,IntPtr target,
        Vector3 origin,Vector3 forward,Vector3 point,float range,ref Quaternion rotation)
    {
        float now=Time.time;
        float angle=Vector3.Angle(forward,point-origin);
        p.Aligned=AircraftPursuitPolicy.InEnvelope(range,angle);
        if(p.Orbit.Opponent!=target)p.Exit=null;
        if(p.Exit==null)
        {
            float yaw=MathF.Atan2(forward.x,forward.z)*(180f/MathF.PI);
            if(forward.x*forward.x+forward.z*forward.z<.04f || !(p.HasMg || p.HasCannon))
                p.Orbit=default;
            else if(p.Orbit.Sample(target,now,yaw,range,angle,p.Aligned) &&
                    TakeTurn(plane.Pointer,target,p,now))
            {
                p.Exit=new Departure(forward,now,Roll.Range(0f,1f)<.5f || (plane.maxFlyHeight>0 && origin.y>=plane.maxFlyHeight));
                departures[plane.Pointer]=(target,now);
                if(pursuits.TryGetValue(target,out var peer) && peer.Orbit.Opponent==plane.Pointer)
                    peer.Orbit=default;
            }
        }
        if(p.Exit is not {} exit)
        {
            rotation=ai.RotationTo(point);
            return;
        }

        // Retain a fixed horizontal tangent, even as the target banks away.
        // Terrain samples run only during a descending departure, at most 4 Hz.
        if(exit.Dive && now>=exit.Recheck)
        {
            exit.Recheck=now+.25f;
            if(!ClearBelow(plane,origin,exit,now))
            {
                exit.Dive=false;
                if(now>exit.Start)Observe(ai,"air-break-pull-up");
            }
        }
        if(exit.Start==now)Observe(ai,exit.Dive?"air-break-dive":"air-break-climb");
        if(now>=exit.Start+3 && p.Aligned)p.Reassess=true;
        p.Aligned=false;
        var course=exit.Course;
        course.y=exit.Dive?-.22f:.28f;
        rotation=ai.RotationTo(origin+course*500f);
        plane.SetMoveDir(new Vector2(0,1));
    }

    private static void FinishDeparture(AIPlane ai,Pursuit p,bool valid,float now)
    {
        if(!valid)
        {
            p.Orbit=default;
            p.Exit=null;
            p.Reassess=false;
            return;
        }
        if(p.Exit is not {} exit || (now<exit.End && !p.Reassess))return;
        p.Exit=null;
        p.Reassess=false;
        // Do not count the departing leg as another mutual circle.
        if(pursuits.TryGetValue(p.Orbit.Opponent,out var other) && other.Orbit.Opponent==ai.veh.Pointer)
            other.Orbit=default;
        p.Orbit=default;
        p.Target=IntPtr.Zero;
        Observe(ai,"air-break-reassess");
        // Cancel clears the lock and enters native patrol. Let Update perform
        // its normal refill/leash checks and GetBestAircraftVisibleEnemy next.
        ai.CancelAttackingTarget();
        ai.nextUpdateCheck=now-.01f;
    }
}


