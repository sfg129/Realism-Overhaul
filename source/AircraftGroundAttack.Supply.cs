using UnityEngine;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private sealed class Supply
    {
        internal IntPtr Station;
        internal AircraftSupplyPath Path;
        internal Vector3 Gate,Course;
        internal float Next;
    }
    private static readonly Dictionary<IntPtr,Supply> returns=new();
    private static bool Replenishing(FlightState state)=>state is FlightState.goingTorefill or FlightState.doingRefill;

    // Native HasAnyAmmo can still see rockets. Keep the AI on its station run
    // until the original station actually replenishes the forward guns.
    private static void CheckSupply(AIPlane __instance,ref bool __result)
    {
        if(current?.Pointer!=__instance.Pointer || WorkshopAiIsolation.Active)return;
        try
        {
            var phase=__instance.planeState;
            // Vanilla can request a refill here as soon as the pilot guns
            // run dry. Defer only while this pass still has a store to release.
            // An intercept exits the dive and removes the pass immediately.
            if(phase is FlightState.preparingDive or FlightState.doingDive)
            {
                if(__result && FindPass(__instance) is {Suspended:false,Stopped:false} pass &&
                   !intercepts.ContainsKey(pass.Vehicle) && Local(__instance.veh) &&
                   (pass.Mode==DiveMode.Bomb && __instance.HasBombsToDeliver() ||
                    pass.Mode==DiveMode.Rocket && pass.Run?.PendingRelease==true))
                {
                    __result=false;
                    Observe(__instance,"refill-deferred",pass);
                }
                return;
            }
            if(!Replenishing(phase) && phase is not (FlightState.targetingPlane or FlightState.flyingAroundArea))return;
            var plane=__instance.veh;
            if(!Local(plane) || plane.isGrounded)return;
            var gun=__instance.GetPilotGun();
            if(gun==null)return;
            var load=new PilotLoad(gun,false);
            if(load.Dry)__result=true;
            else if(returns.ContainsKey(plane.Pointer) && load.Ready!=0)__result=false;
        }
        catch(Exception e){Warning(e);}
    }

    private static Vector3 SupplyGate(AircraftRepairStation station)
    {
        var gate=station.transform.position+Vector3.up*9;
        var volume=station.GetComponent<Collider>();
        if(volume!=null && volume.isTrigger && volume.enabled)
        {
            var bounds=volume.bounds;
            var centre=bounds.center;
            // Keep the pass well inside the actual interaction volume, on
            // its high side when the station is mounted low on a runway.
            var top=centre+Vector3.up*(bounds.extents.y*.58f);
            if(volume.TryCast<BoxCollider>()!=null || volume.TryCast<SphereCollider>()!=null)
                gate=(volume.ClosestPoint(top)-top).sqrMagnitude<.01f?top:centre;
        }
        return gate;
    }

    private static void GuideSupply(AIPlane ai,VehiclePlane plane,ref Quaternion rotation)
    {
        if(WorkshopAiIsolation.Active || !Local(plane) || plane.isGrounded)return;
        var station=ai.nearestRepairStation;
        if(station==null)
        {
            if(returns.Remove(plane.Pointer))
            {
                ai.SetFlyAroundObjectiveArea();
                ai.nextUpdateCheck=Time.time;
                rotation=ai.RotationParallelToground(rotation);
            }
            return;
        }
        if(!returns.TryGetValue(plane.Pointer,out var run) || run.Station!=station.Pointer)
        {
            var gun=ai.GetPilotGun();
            if(gun==null || !new PilotLoad(gun,false).Dry)return;
            returns[plane.Pointer]=run=new Supply{Station=station.Pointer,Gate=SupplyGate(station)};
            Observe(ai,"air-guns-empty");
        }
        // Bypass the direction-constrained 50 m approach waypoint. State 9
        // still calls NeedRefill and exits normally after OnTriggerEnter.
        ai.planeState=FlightState.doingRefill;
        ai.flyTargetPosition=run.Gate;
        plane.SetMoveDir(new Vector2(0,1));
        var pos=plane.transform.position;
        float now=Time.time;
        if(now>=run.Next)
        {
            var body=plane.GetRigidbody();
            if(body==null)return;
            var velocity=body.GetPointVelocity(body.worldCenterOfMass);
            run.Next=now+.15f;
            bool was=run.Path.Extending;
            run.Course=U(run.Path.Step(N(pos),N(velocity),N(run.Gate),static v=>ResourcesManager.GetTerrainHeght(U(v))));
            if(was!=run.Path.Extending)Observe(ai,was?"air-refill-inbound":"air-refill-extend");
        }
        rotation=ai.RotationTo(pos+run.Course*500);
    }

    private static void FinishSupply(AIPlane ai)
    {
        if(WorkshopAiIsolation.Active)return;
        var plane=ai.veh;
        if(plane==null)return;
        if(!Replenishing(ai.planeState))
        {
            returns.Remove(plane.Pointer);
            if(ai.planeState!=FlightState.targetingPlane || !pursuits.TryGetValue(plane.Pointer,out var pursuit) ||
               !pursuit.Dry || !Local(plane) || plane.isGrounded)return;
            ai.CancelAttackingTarget();
            ai.SetGoToRefill();
            if(Replenishing(ai.planeState))plane.SetMoveDir(new Vector2(0,1));
        }
    }
}
