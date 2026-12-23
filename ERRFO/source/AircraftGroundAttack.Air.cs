using UnityEngine;
using FlightState=AIPlane.PlaneAIState;
using Roll=UnityEngine.Random;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private sealed class Pursuit
    {
        internal IntPtr Gun,Pilot,Target;
        internal AircraftOrbitPolicy.Watch Orbit;
        internal Departure? Exit;
        internal bool Reassess;
        internal AircraftPursuitPolicy.Burst Mg,Cannon;
        internal bool Prepared,Aligned,HasMg,HasCannon,Engaged,MgPressed,CannonPressed;
    }
    private static readonly Dictionary<IntPtr,Pursuit> pursuits=new();
    internal static bool AirEngaged(IntPtr plane,IntPtr gun)
        => pursuits.TryGetValue(plane,out var p) && p.Gun==gun && p.Target!=IntPtr.Zero;

    // Both stock followTarget branches (including the close pass) call Rotate.
    // Never change the target's transform, pilot view, or actual shot direction.
    private static void GuideAir(AIPlane ai,VehiclePlane plane,ref Quaternion rotation)
    {
        if(WorkshopAiIsolation.Active || !Local(plane))return;
        var gun=ai.GetPilotGun();
        var pilot=plane.GetDriver();
        if(gun==null || pilot==null || !pilot.IsAI())return;
        if(!pursuits.TryGetValue(plane.Pointer,out var p)||p.Gun!=gun.Pointer||p.Pilot!=pilot.Pointer)
            pursuits[plane.Pointer]=p=new Pursuit{Gun=gun.Pointer,Pilot=pilot.Pointer};
        p.Prepared=false;
        var contact=ai.targetToAttack;
        var target=contact==null?null:GroundUnit(contact)?.TryCast<VehiclePlane>();
        if(target==null || target.Pointer==plane.Pointer || target.isGrounded || target.life<=0 ||
           target.IsDisabled() || !ResourcesManager.IsEnemyFaction(plane.GetVehicleFaction(),target.GetVehicleFaction()))return;

        // Stock checks after Rotate, and only when following. Do it before
        // prediction using the same timer, so the speed matches the selection.
        if(Time.time>ai.nextSwitchAmmoCheck)ai.SelectBestAmmoCheck();
        bool usable=true;
        SelectGuns(gun,ref usable);
        p.HasMg=p.HasCannon=false;
        TurretWeapon? reference=null;
        var primary=gun.selectedWeapon;
        void Include(TurretWeapon w)
        {
            if(w==null || w.loadedAmmoCount<=0 || P51Volley.ForWeapon(w)?.IsRocket==true)return;
            var data=w.BulletData;
            if(data==null || data.shellType==ShellType.Rocket || AircraftRocketData.AmmoName(data)!=null)return;
            if(data.caliber<20)p.HasMg=true;else p.HasCannon=true;
            if(reference is null || primary?.Pointer==w.Pointer)reference=w;
        }
        if(usable && gun.combinedFireActive)
        {
            var selected=gun.combinedFireWeapons;
            var slots=gun.weapons;
            if(selected!=null && slots!=null)
                foreach(int index in selected)if(index<slots.Length)Include(slots[index]);
        }
        else if(usable)Include(primary);

        var tr=plane.transform;
        var origin=tr.position;
        float range=Vector3.Distance(origin,target.GetCenterOfUnit());
        var point=RebuiltBallistics.PilotLead(gun,reference,target,range);
        var delta=point-origin;
        if(!float.IsFinite(delta.sqrMagnitude)||delta.sqrMagnitude<.0001f)return;
        SteerAir(ai,plane,p,target.Pointer,origin,tr.forward,point,range,ref rotation);
        p.Target=contact!.Pointer;
        p.Prepared=true;
    }

    // Commit only after the last native trigger request and only for the
    // contact that supplied this update's turn. Discard unfinished waves too.
    private static void FinishAir(AIPlane ai,bool controlled)
    {
        var plane=ai.veh;
        if(plane==null || !pursuits.TryGetValue(plane.Pointer,out var p))return;
        bool prepared=p.Prepared;
        p.Prepared=false;
        if(!controlled || !Local(plane) || WorkshopAiIsolation.Active)
        {
            pursuits.Remove(plane.Pointer);
            return;
        }
        var pilot=plane.GetDriver();
        var gun=ai.GetPilotGun();
        if(pilot==null || pilot.Pointer!=p.Pilot || gun==null || gun.Pointer!=p.Gun)
        {
            pursuits.Remove(plane.Pointer);
            return;
        }
        bool chasing=ai.planeState==FlightState.targetingPlane;
        if(!chasing && !p.Engaged && !p.Mg.Cooling(Time.time) && !p.Cannon.Cooling(Time.time))
        {
            pursuits.Remove(plane.Pointer);
            return;
        }
        p.Engaged=chasing;
        bool valid=chasing && prepared && ai.targetToAttack?.Pointer==p.Target;
        if(!valid)p.Target=IntPtr.Zero;
        bool request=valid && p.Aligned;
        float now=Time.time;
        bool mg=p.Mg.Update(now,request && p.HasMg,false,Roll.Range);
        bool cannon=p.Cannon.Update(now,request && p.HasCannon,true,Roll.Range);
        if((p.MgPressed && !mg) || (p.CannonPressed && !cannon))
        {
            if(!mg && !cannon && chasing)
            {
                gun.pressTriggerRequest=false;
                gun.StopFire();
            }
            foreach(var state in P51Volley.ForGun(gun))
                if(!state.IsRocket && (state.TriggerActive || state.ReleasePending) &&
                   !(state.Weapon.BulletData.caliber<20?mg:cannon))
                    P51Volley.CancelStagger(state);
        }
        p.MgPressed=mg;
        p.CannonPressed=cannon;
        if(mg || cannon)gun.SetGunTriggerPressed(true,pilot);
        FinishDeparture(ai,p,valid,now);
    }

    // Combined fire has one shared trigger. Check individual weapons at both
    // the native shot and RO's independent wing/cadence dispatch boundary.
    internal static bool AllowAirShot(IntPtr plane,TurretGun gun,TurretWeapon weapon,Soldier? actor,double now)
    {
        if(!pursuits.TryGetValue(plane,out var p) || !p.Engaged || p.Gun!=gun.Pointer ||
           (actor is not null && actor.Pointer!=p.Pilot) || WorkshopAiIsolation.Active)return true;
        if(p.Target==IntPtr.Zero || !(p.MgPressed || p.CannonPressed))return false;
        var data=weapon.BulletData;
        return data!=null && (data.caliber<20?p.Mg.Allows(now):p.Cannon.Allows(now));
    }
}
