using UnityEngine;
using FlightState=AIPlane.PlaneAIState;
using Guns=ERRFO.AircraftPursuitPolicy.Guns;
using Roll=UnityEngine.Random;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private sealed class Pursuit
    {
        internal IntPtr Gun,Pilot,Target;
        internal AircraftOrbitPolicy.Watch Orbit;
        internal Departure? Exit;
        internal AircraftSeparation.Pass Avoid;
        internal float AvoidCheck,AvoidFloor;
        internal bool Reassess;
        internal AircraftPursuitPolicy.Burst Cycle;
        internal bool Dry,Prepared,Aligned,HasMg,HasCannon,Engaged,Pressed,PreferCannon,Combined;
        internal int Slot;
        internal float Range;
        internal Guns Plan;
        internal AircraftPursuitPolicy.Choice Choice;
        internal IntPtr Rocket;
        internal int Rail;
        internal bool RocketReady;
        internal float RocketTime;
    }

    private struct PilotLoad
    {
        internal Guns Ready,Group;
        internal int Mg,Cannon,Lead,Rocket;
        internal bool Equipped,Stored,Combine;
        internal PilotLoad(TurretGun gun,bool grouping,bool spent=false)
        {
            this=default;
            Mg=Cannon=Lead=Rocket=-1;
            float largest=-1;
            var slots=gun.weapons;
            if(slots==null)return;
            var indices=grouping?gun.combinedFireWeapons:null;
            int count=0;
            bool clean=true;
            for(int i=0;i<slots.Length;i++)
            {
                bool member=false;
                if(indices!=null)
                    for(int j=0;j<indices.Length;j++)if(indices[j]==i){member=true;break;}
                var w=slots[i];
                var data=w==null?null:w.BulletData;
                var state=w==null?null:P51Volley.ForWeapon(w);
                if(grouping && state?.IsRocket==true && w!.loadedAmmoCount>0 && Profile(state)==AirRocketProfile.Ros)
                    Rocket=i;
                if(data==null || data.shellType==ShellType.Rocket || state?.IsRocket==true ||
                   AircraftRocketData.AmmoName(data)!=null)
                {
                    if(member)clean=false;
                    continue;
                }
                Equipped=true;
                if(member)count++;
                if(w!.loadedAmmoCount<=0)
                {
                    // A reloadable belt in reserve is not exhaustion. Integral
                    // guns store the whole supply in loadedAmmoCount.
                    if(state?.Spec.Integral!=true && w.ammos is {} spare)
                        for(int j=0;j<spare.Length;j++)if(spare[j]?.totalStoredAmmo>0){Stored=true;break;}
                    continue;
                }
                Guns type=data.caliber<20?Guns.Mg:Guns.Cannon;
                Ready|=type;
                if(type==Guns.Mg && (Mg<0 || member))Mg=i;
                if(type==Guns.Cannon && (Cannon<0 || member))Cannon=i;
                if(member)
                {
                    Group|=type;
                    if(data.caliber>largest && !(spent && AircraftPursuitPolicy.Single(state?.Spec.Weapon)))
                    {largest=data.caliber;Lead=i;}
                }
            }
            Combine=clean && count>1 && count==indices?.Length;
        }
        internal readonly bool Dry=>Equipped && !Stored && Ready==Guns.None;
    }
    private static readonly Dictionary<IntPtr,Pursuit> pursuits=new();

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
        p.Prepared=p.Dry=p.RocketReady=false;
        var contact=ai.targetToAttack;
        var target=contact==null?null:GroundUnit(contact)?.TryCast<VehiclePlane>();
        if(target==null || target.Pointer==plane.Pointer || target.isGrounded || target.life<=0 ||
           target.IsDisabled() || !ResourcesManager.IsEnemyFaction(plane.GetVehicleFaction(),target.GetVehicleFaction()))
        {
            p.Target=IntPtr.Zero;
            return;
        }
        if(p.Target!=contact!.Pointer)
        {
            p.Choice=default;
            if(p.Target!=IntPtr.Zero)p.Cycle.Cancel();
        }

        var tr=plane.transform;
        var origin=tr.position;
        var centre=target.GetCenterOfUnit();
        float range=p.Range=Vector3.Distance(origin,centre);
        bool live=p.Cycle.Allows(Time.time);
        var load=new PilotLoad(gun,true,live && p.Cycle.SingleSpent);
        p.Dry=load.Dry;
        p.HasMg=(load.Ready&Guns.Mg)!=0;
        p.HasCannon=(load.Ready&Guns.Cannon)!=0;
        var slots=gun.weapons;
        if(slots==null || slots.Length==0){p.Target=IntPtr.Zero;return;}
        if(!live)
        {
            p.Plan=AircraftPursuitPolicy.Choose(range,load.Ready,p.PreferCannon);
            p.Combined=load.Combine && load.Group==p.Plan;
            if(!p.Combined && p.Plan==Guns.Both)p.Plan=Guns.Cannon;
            p.Slot=p.Combined?load.Lead:(p.Plan&Guns.Cannon)!=0?load.Cannon:load.Mg;
        }
        int lead=p.Combined && load.Lead>=0?load.Lead:p.Slot;
        if(lead<0 || lead>=slots.Length || (live && p.Plan==Guns.Ros))
            lead=load.Lead>=0?load.Lead:Math.Max(load.Cannon,load.Mg);
        var reference=lead>=0?slots[lead]:null;
        if(AvoidCollision(ai,plane,target,p,origin,tr.forward,centre,ref rotation))
        {
            p.Target=contact!.Pointer;
            p.Prepared=true;
            p.Aligned=false;
            p.Orbit=default;
            p.Exit=null;
            p.Reassess=false;
            return;
        }
        if(!RocketAim(plane,target,gun,p,load,origin,tr.forward,centre,live,out var point))
            point=RebuiltBallistics.PilotLead(plane,gun,reference,target,range);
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
        float now=Time.time;
        if(!chasing && !p.Engaged && !p.Cycle.Busy(now))
        {
            pursuits.Remove(plane.Pointer);
            return;
        }
        p.Engaged=chasing;
        bool valid=chasing && p.Target!=IntPtr.Zero && ai.targetToAttack?.Pointer==p.Target;
        if(!valid){p.Target=IntPtr.Zero;p.Avoid=default;p.Cycle.Cancel();}
        bool was=p.Pressed;
        if(valid && prepared && p.Aligned && !p.Cycle.Busy(now) && p.Plan!=Guns.None && p.Slot>=0)
        {
            p.Cycle.Start(now,p.Range,p.Plan,Roll.Range);
            p.Choice=default;
            if(p.Range is >400 and <=800)p.PreferCannon=p.Plan==Guns.Mg;
        }
        p.Pressed=valid && p.Cycle.Allows(now) && (p.Cycle.Mode!=Guns.Ros ||
            (prepared && p.RocketReady && !p.Cycle.SingleSpent));
        if(was && !p.Pressed)
        {
            if(chasing || Replenishing(ai.planeState))
            {
                gun.pressTriggerRequest=false;
                gun.StopFire();
            }
            foreach(var state in P51Volley.ForGun(gun))
                if((!state.IsRocket || state.Weapon.Pointer==p.Rocket) && (state.TriggerActive || state.ReleasePending))
                    P51Volley.CancelStagger(state);
        }
        if(p.Pressed && p.Slot>=0 && p.Slot<gun.weapons.Length)
        {
            if(!p.Combined)Select(gun,p.Slot);
            else if(!gun.combinedFireActive || gun.selectedWeapon_id!=p.Slot)
            {
                Select(gun,p.Slot);
                gun.combinedFireActive=true;
            }
            gun.SetGunTriggerPressed(true,pilot);
        }
        FinishDeparture(ai,p,valid,now);
    }

    // Combined fire has one shared trigger. Check individual weapons at both
    // the native shot and RO's independent wing/cadence dispatch boundary.
    internal static bool AllowAirShot(IntPtr plane,TurretGun gun,TurretWeapon weapon,Soldier? actor,double now,bool stock=false)
    {
        if(!pursuits.TryGetValue(plane,out var p) || !p.Engaged || p.Gun!=gun.Pointer ||
           (actor is not null && actor.Pointer!=p.Pilot) || WorkshopAiIsolation.Active)return true;
        if(p.Target==IntPtr.Zero || !p.Pressed || !p.Cycle.Allows(now))return false;
        var data=weapon.BulletData;
        if(data==null || data.shellType==ShellType.Rocket ||
           (p.Cycle.Mode & (data.caliber<20?Guns.Mg:Guns.Cannon))==0)return false;
        if((p.Cycle.SingleSpent || stock) &&
           AircraftPursuitPolicy.Single(P51Volley.ForWeapon(weapon)?.Spec.Weapon ?? weapon.data?.name))
        {
            if(p.Cycle.SingleSpent)return false;
            // Native fallback has no FireBatch callback to report consumption.
            if(stock)p.Cycle.SingleSpent=true;
        }
        return true;
    }
}
