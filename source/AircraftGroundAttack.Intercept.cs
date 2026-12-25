using UnityEngine;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    // A sortie can outlive a driver handoff. The plane owns the pass, while
    // control and permission to shoot must be checked against the live pilot.
    private static Pass? FindPass(AIPlane ai)
    {
        if(passes.Count==0)return null;
        var plane=ai.veh;
        return plane!=null && passes.TryGetValue(plane.Pointer,out var p)?p:null;
    }

    private static void EndPass(AIPlane ai,Pass p,string reason)
    {
        if(!passes.Remove(p.Vehicle))return;
        if(!p.Suspended && p.Mode is DiveMode.Strafe or DiveMode.Bomb &&
           ai.planeState==FlightState.exitDive && ai.HasAIDriver && !WorkshopAiIsolation.Active && Local(ai.veh))
            StopGroundFire(ai,p);
        Observe(ai,reason,p);
    }

    [ThreadStatic] private static bool lookingForAir;
    private sealed record Intercept(VehiclePlane Enemy,IntPtr Pilot,float Until);
    private static readonly Dictionary<IntPtr,Intercept> intercepts=new();

    // The stock visible contact selector already checks the spotting list,
    // hostile crew and its own range and bomber priority. Do not run ground
    // selection, parachute replacement or DoAttackTarget on its ground results.
    private static VehiclePlane? VisibleEnemy(AIPlane ai)
    {
        var saved=search;
        lookingForAir=true;
        try
        {
            var target=ai.GetBestAircraftVisibleEnemy();
            return target==null?null:GroundUnit(target)?.TryCast<VehiclePlane>();
        }
        finally{lookingForAir=false;search=saved;}
    }

    private static bool CombatReady(AIPlane ai,VehiclePlane plane,VehiclePlane? enemy)
    {
        if(enemy==null || enemy.Pointer==plane.Pointer || enemy.isGrounded || !enemy.IsActive() ||
           enemy.life<=0 || enemy.IsDisabled() || enemy.IsEmpty() ||
           !ResourcesManager.IsEnemyFaction(plane.GetVehicleFaction(),enemy.GetVehicleFaction()))return false;
        var gun=ai.GetPilotGun();
        return gun!=null && new PilotLoad(gun,false).Ready!=0;
    }

    private static bool BeginIntercept(AIPlane ai,VehiclePlane plane,Pass p)
    {
        float now=Time.time;
        if(now<p.NextAirCheck || lookingForAir)return false;
        p.NextAirCheck=now+.8f;
        if(plane.isGrounded || plane.life<=0 || plane.IsDisabled())return false;
        var enemy=VisibleEnemy(ai);
        if(!CombatReady(ai,plane,enemy))return false;
        var pilot=plane.GetDriver();
        if(pilot==null || !pilot.IsAI())return false;
        Choice(ai,"intercept",p.Target,enemy!.Cast<Spottable>(),0);
        ExitAndStop(ai,"intercept-pull-up");
        if(ai.planeState!=FlightState.exitDive)return false;
        EndPass(ai,p,"plan-interrupted");
        intercepts[plane.Pointer]=new(enemy,pilot.Pointer,ai.exitDiveEndTime);
        return true;
    }

    // Wait for the native pull-out. An order, a player takeover or a refill
    // during the climb wins. Never re-submit a stale ground target.
    private static void FinishIntercept(AIPlane ai,VehiclePlane plane,bool controlled)
    {
        if(!intercepts.TryGetValue(plane.Pointer,out var pending))return;
        if(!controlled || WorkshopAiIsolation.Active || !Local(plane) ||
            ai.planeState is not (FlightState.exitDive or FlightState.flyingAroundArea) ||
            plane.isGrounded || plane.life<=0 || plane.IsDisabled() ||
            plane.GetDriver()?.Pointer!=pending.Pilot)
        {
            intercepts.Remove(plane.Pointer);
            Observe(ai,"intercept-superseded");
            return;
        }
        if(Time.time<pending.Until && ai.planeState==FlightState.exitDive)return;
        intercepts.Remove(plane.Pointer);
        var enemy=pending.Enemy;
        if(!CombatReady(ai,plane,enemy))
        {
            Observe(ai,"intercept-lost");
            ai.nextUpdateCheck=Time.time-.01f;
            return;
        }
        var target=enemy.Cast<Spottable>();
        ai.DoAttackTarget(target);
        bool engaged=ai.planeState==FlightState.targetingPlane && ai.targetToAttack?.Pointer==enemy.Pointer;
        Choice(ai,engaged?"intercept-engaged":"intercept-rejected",target,ai.targetToAttack,0);
        if(!engaged && Diving(ai))ai.CancelAttackingTarget();
    }
}
