using UnityEngine;
using Guns=ERRFO.AircraftPursuitPolicy.Guns;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private static bool RocketAim(VehiclePlane plane,VehiclePlane target,TurretGun gun,Pursuit p,
        PilotLoad load,Vector3 origin,Vector3 forward,Vector3 centre,bool live,out Vector3 point)
    {
        point=default;
        if(load.Rocket<0 || load.Ready==Guns.None || p.Range>400 || !RebuiltBallistics.Enabled)return false;
        if(live ? p.Cycle.Mode!=Guns.Ros || p.Cycle.SingleSpent : p.Cycle.Busy(Time.time) || p.Choice.GunsChosen)return false;
        var rack=P51Volley.ForWeapon(gun.weapons[load.Rocket]);
        if(rack==null || rack.Vehicle?.Pointer!=plane.Pointer || !rack.IsRocket ||
           Profile(rack)!=AirRocketProfile.Ros)return false;
        int rail=AirDivePolicy.Peek(rack.Spec.Barrels,rack.Available(false),rack.NextBarrel);
        if(rail<0 || (live && (p.Rocket!=rack.Weapon.Pointer || rail!=p.Rail)))return false;
        var body=plane.GetRigidbody();
        var other=target.GetRigidbody();
        if(body==null || other==null)return false;
        var muzzle=rack.Barrels[rail];
        var from=muzzle.position;
        var dir=muzzle.forward;
        AircraftLaunchSafety.CorrectLaunch(plane,ref from,ref dir);
        if(!AirRocketIntercept.Aim(N(from-origin),N(body.GetPointVelocity(from)),N(centre-from),
            N(other.GetPointVelocity(centre)),rack.Weapon.BulletData.ActualSpeed,(float)RebuiltBallistics.Gravity(),
            out var axis,out float flight,out float distance))return false;
        if(!live)
        {
            if(!p.Choice.Ros(static ()=>UnityEngine.Random.value))return false;
            p.Plan=Guns.Ros;
            p.Combined=false;
            p.Slot=load.Rocket;
            p.Rocket=rack.Weapon.Pointer;
            p.Rail=rail;
        }
        // Rotate the aircraft by the required correction for THIS rail.
        // Never rotate its projectile, change its initial speed or move the target.
        point=origin+(Quaternion.FromToRotation(dir,U(axis))*forward)*distance;
        p.RocketTime=flight;
        p.RocketReady=AircraftPursuitPolicy.InEnvelope(distance,Vector3.Angle(forward,point-origin));
        return true;
    }

    [ThreadStatic] private static AirRocketPath? airSafetyPath;
    private static bool CanAirLaunch(Pursuit p,P51VolleyState rack,Soldier pilot,int[] active)
    {
        if(p.Gun!=rack.Gun.Pointer || p.Pilot!=pilot.Pointer || p.Target==IntPtr.Zero ||
            p.Cycle.Mode!=Guns.Ros || !p.Cycle.Allows(Time.time) || !p.Pressed || !p.RocketReady ||
            p.Cycle.SingleSpent || rack.Weapon.Pointer!=p.Rocket || rack.Gun.combinedFireActive ||
            rack.Gun.selectedWeapon_id!=p.Slot || Profile(rack)!=AirRocketProfile.Ros ||
            AirDivePolicy.Peek(rack.Spec.Barrels,active,rack.NextBarrel)!=p.Rail)return false;
        // Evaluate the actual rail direction at dispatch, not the desired nose
        // direction. For an air shot the predicted encounter replaces terrain.
        if(rack.Vehicle==null || NativeVehicleViews.As<VehiclePlane>(rack.Vehicle) is not {} plane ||
            plane==null || !(p.RocketTime>0) || plane.GetRigidbody() is not {} body || body==null)return false;
        var muzzle=rack.Barrels[p.Rail];
        var from=muzzle.position;
        var dir=muzzle.forward;
        AircraftLaunchSafety.CorrectLaunch(plane,ref from,ref dir);
        var path=airSafetyPath??=new AirRocketPath();
        path.Reset(AirRocketProfile.Ros,N(dir)*rack.Weapon.BulletData.ActualSpeed,N(body.GetPointVelocity(from)),
            (float)RebuiltBallistics.Gravity(),false);
        var point=from+U(path.Sample(p.RocketTime).Offset);
        return FiniteImpact(point) && !FriendlyAt(plane,plane.GetVehicleFaction(),point);
    }

    // Called after an actual native ammunition debit, including any catch-up
    // shot. One alternating pair shares the same pilot cycle and budget.
    internal static void AirRoundSpent(P51VolleyState state,Soldier? pilot)
    {
        if(state.Vehicle==null || !pursuits.TryGetValue(state.Vehicle.Pointer,out var p) ||
           !p.Engaged || !p.Pressed || p.Gun!=state.Gun.Pointer || (pilot is not null && pilot.Pointer!=p.Pilot) ||
           WorkshopAiIsolation.Active)return;
        if(state.IsRocket && (p.Cycle.Mode!=Guns.Ros || state.Weapon.Pointer!=p.Rocket))return;
        p.Cycle.SingleSpent=true;
    }
}
