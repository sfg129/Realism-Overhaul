using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using V=System.Numerics.Vector3;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private static bool installed;
    private static bool Diving(AIPlane ai)=>ai.planeState is FlightState.preparingDive or FlightState.doingDive;
    private static V N(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 U(V v)=>new(v.X,v.Y,v.Z);
    private static bool Local(VehiclePlane plane)=>plane!=null && plane.OwnDriverOrVehicle() && !plane.PlayerIsDriving();

    // Vanilla Update passes the search result directly into DoAttackTarget.
    // TargetIsPlane receives the current vehicle of each candidate crew member
    // after the native life and faction checks. Reuse those contacts only for
    // this search; never walk allVehicles or disturb the native air decision.
    private struct Search
    {
        internal IntPtr Owner,Plane;
        internal bool Ready,Stores;
        internal Vector3 Origin;
        internal string Side;
        internal float Best;
        internal Vehicle? Vehicle;
        internal Spottable? Foot;
        internal Search(AIPlane ai)
        {
            Ready=true;Stores=ai.HasBombsToDeliver() || HasRockets(ai);Owner=ai.Pointer;Plane=ai.veh.Pointer;Origin=ai.veh.transform.position;Side=ai.veh.GetVehicleFaction();
            Best=AIPlane.diveAlignDistance*AIPlane.diveAlignDistance;
            Vehicle=null;Foot=null;
        }
        internal void Consider(Spottable? contact,bool allowFoot)
        {
            if(contact==null)return;
            var v=GroundUnit(contact);
            if(v==null)
            {
                if(allowFoot && Foot==null && FootFailure(contact.TryCast<Soldier>(),Side)==null
                    && (contact.GetCenterOfUnit()-Origin).sqrMagnitude<Best)Foot=contact;
                return;
            }
            if(v.Pointer==Vehicle?.Pointer || !v.gameObject.activeInHierarchy || NativeVehicleViews.Is<VehicleParachute>(v))return;
            float d=(v.GetCenterOfUnit()-Origin).sqrMagnitude;
            if(d<Best && Hostile(Side,contact,v) && v.IsActive() && !v.IsEmpty() && StationBlock(v,Plane)==null){Best=d;Vehicle=v;}
        }
    }
    [ThreadStatic] private static Search search;

    private static bool HasRockets(AIPlane ai)
    {
        var gun=ai.GetPilotGun();
        if(gun==null)return false;
        foreach(var rack in P51Volley.ForGun(gun))
            if(rack.IsRocket && rack.Weapon.loadedAmmoCount>0)return true;
        var weapons=gun.weapons;
        if(weapons!=null)foreach(var w in weapons)
            if(w!=null && w.loadedAmmoCount>0 && w.BulletData?.shellType==ShellType.Rocket)return true;
        return false;
    }
    private static void BeginSearch(AIPlane __instance)
    {
        search=default;
        try
        {
            if(lookingForAir || current?.Pointer!=__instance.Pointer || WorkshopAiIsolation.Active)return;
            search.Owner=__instance.Pointer;
            if(Local(__instance.veh))search=new Search(__instance);
        }
        catch(Exception e){Warning(e);}
    }
    private static void SearchCandidate(AIPlane __instance,Spottable? __0,bool __result)
    {
        if(__result || !search.Ready || search.Owner!=__instance.Pointer)return;
        try
        {
            search.Consider(__0,true);
#if AIR_DECISIONS
            if(__0!=null && GroundUnit(__0) is {} v && v!=null && !NativeVehicleViews.Is<MovableVehicle>(v) && !v.IsAirVehicle() &&
               !NativeVehicleViews.Is<VehicleParachute>(v))
                StationEvent(__instance,search.Vehicle?.Pointer==v.Pointer?"candidate-best":"candidate-seen",v);
#endif
        }
        catch(Exception e){Warning(e);}
    }

    private static bool Parachute(Spottable target,Vehicle? v)
        => v!=null ? NativeVehicleViews.Is<VehicleParachute>(v)
            : target.TryCast<Soldier>() is {} s && s!=null && s.FallingWithParachute();

    // Reject at the search boundary, before vanilla commits an attack. Include
    // aircraft without stores, but leave all their valid native picks alone.
    private static void RejectChute(AIPlane __instance,ref Spottable? __result)
    {
        if(!search.Ready || search.Owner!=__instance.Pointer)return;
        // The stock radio test may have discarded the gunner of a valid AA mount.
        if(__result==null)
        {
            try
            {
                if(search.Vehicle is {} aa && aa!=null && IsStation(aa) && AntiAircraft(aa))
                    __result=aa.Cast<Spottable>();
            }
            catch(Exception e){Warning(e);}
            return;
        }
        try
        {
            var old=__result;
            var unit=GroundUnit(old);
            var blocked=unit!=null?StationBlock(unit,search.Plane):null;
            if(blocked==null && !Parachute(old,unit))return;
            if(blocked!=null)StationEvent(__instance,blocked,unit!);
            __result=null;
            search.Consider(__instance.veh.CurrentVisibleTarget,true);
            search.Consider(__instance.veh.GetDriver()?.CurrentVisibleTarget,true);
            __result=search.Vehicle!=null?search.Vehicle.Cast<Spottable>():search.Foot;
            // A high canopy is usually outside the infantry query radius.
            if(__result==null)
            {
                var below=unit!=null?unit.GetCenterOfUnit():old.GetCenterOfUnit();
                below.y=ResourcesManager.GetTerrainHeght(below);
                __result=NearbyFoot(search,null,below);
            }
            Choice(__instance,blocked??"chute-filter",old,__result,0,__result==null?"empty":"replace");
        }
        catch(Exception e){Warning(e);}
    }

    // DoAttackTarget accepts a live Soldier or an active MovableVehicle.
    // A stationary gun passes through its actual gunner for this call only.
    private sealed record Emplacement(Vehicle Weapon,Turret Seat,Soldier Gunner)
    {
        // A gunner is a native submission token only. Never read an empty
        // emplacement's transient crew faction as the identity of the target.
        internal string? Failure()
        {
            if(Weapon==null)return "weapon-gone";
            if(Weapon.life<=0)return "destroyed";
            if(Weapon.IsDisabled())return "disabled";
            return Weapon.IsActive() && Weapon.gameObject.activeInHierarchy?null:"inactive";
        }
        internal string? SubmissionFailure(string side)
        {
            if(Weapon==null)return "weapon-gone";
            if(Seat==null)return "seat-gone";
            if(Gunner==null)return "gunner-gone";
            if(!Gunner.IsAlive)return "gunner-dead";
            if(Gunner.GetCurrentVehicle()?.Pointer!=Weapon.Pointer)return "gunner-vehicle";
            var seated=Seat.GetSittedUnit(Weapon);
            if(seated==null)return "empty-seat";
            if(seated.Pointer!=Gunner.Pointer)return "gunner-replaced";
            if(!ResourcesManager.IsEnemyFaction(side,Gunner.faction))return "gunner-faction";
            return VehicleFailure(Weapon,side);
        }
    }
    private static Emplacement? Operator(AIPlane ai,Vehicle weapon,string side)
    {
        if(StationBlock(weapon,ai.veh.Pointer) is {} block)
        {
            StationEvent(ai,block,weapon);
            return null;
        }
        Emplacement? Check(Turret? seat)
        {
            if(seat==null){StationEvent(ai,"no-seat",weapon);return null;}
            if(seat.GetSittedUnit(weapon) is not Soldier s || s==null)
            {StationEvent(ai,"empty-seat",weapon,seat);return null;}
            var candidate=new Emplacement(weapon,seat,s);
            var reason=candidate.SubmissionFailure(side);
            StationEvent(ai,reason??"operator",weapon,seat,s);
            return reason==null?candidate:null;
        }
        var first=Check(weapon.GetMainTurret(false));
        if(first!=null)return first;
        var it=weapon.AllTurretGuns().GetEnumerator();
        try
        {
            var raw=it.Cast<Il2CppSystem.Collections.IEnumerator>();
            while(raw.MoveNext())if(Check(it.Current) is {} found)return found;
        }
        finally{it.Cast<Il2CppSystem.IDisposable>().Dispose();}
        return null;
    }
    private static bool PreferRocketTarget(AIPlane __instance,ref Spottable? __0,out Emplacement? __state)
    {
        __state=null;
        var fallback=search.Foot;
        try
        {
            // A repeated native submission must not reset the waypoint, dive
            // state, launch timer or weapon choice of an active approach.
            if(__0!=null && !WorkshopAiIsolation.Active && __instance.HasAIDriver && Diving(__instance)
               && FindPass(__instance) is {} active && Local(__instance.veh)
               && (__0.Pointer==active.Target.Pointer || (active.Station!=null && GroundUnit(__0)?.Pointer==active.Target.Pointer))
               && __instance.targetToAttack?.Pointer==active.Target.Pointer)
            {
                search=default;
                Observe(__instance,"plan-retained",active);
                return false;
            }
            ChooseContact(__instance,ref __0);
            if(__0==null || WorkshopAiIsolation.Active || !__instance.HasAIDriver || !Local(__instance.veh))return true;
            var weapon=GroundUnit(__0);
            if(weapon==null || NativeVehicleViews.Is<MovableVehicle>(weapon) || weapon.IsAirVehicle()
                || NativeVehicleViews.Is<VehicleParachute>(weapon))return true;
            StationEvent(__instance,"picked",weapon);
            var side=__instance.veh.GetVehicleFaction();
            var station=Operator(__instance,weapon,side);
            var submitted=station?.Gunner.Cast<Spottable>();
            if(submitted==null && fallback!=null && FootFailure(fallback.TryCast<Soldier>(),side)==null)
                submitted=fallback;
            Choice(__instance,"emplacement",weapon.Cast<Spottable>(),submitted,0,station==null?"no-gunner":"operator");
            StationEvent(__instance,station!=null?"submitted":submitted!=null?"fallback-foot":"no-operator",
                weapon,station?.Seat,station?.Gunner);
            __0=submitted;
            __state=station;
        }
        catch(Exception e){Warning(e);}
        return true;
    }

    private static void ChooseContact(AIPlane __instance,ref Spottable? __0)
    {
        var choices=search;
        search=default;
        try
        {
            var ai=__instance;
            if(WorkshopAiIsolation.Active || !ai.HasAIDriver || !Local(ai.veh))return;
            var plane=ai.veh;
            var original=__0;
            var selected=__0==null?null:GroundUnit(__0);
            bool chute=__0!=null && Parachute(__0,selected);
            var blocked=selected!=null?StationBlock(selected,plane.Pointer):null;
            if(chute || blocked!=null)
            {
                if(blocked!=null)StationEvent(ai,blocked,selected!);
                __0=null;selected=null;
            }
            // Let the stock pilot fight aircraft with guns only.
            if(__0!=null && (__0.IsAirVehicle() || (selected!=null && selected.IsAirVehicle())))
            {Choice(ai,"air",original,__0,0);return;}
            if(choices.Owner!=ai.Pointer)
            {
                choices=new Search(ai);
            }
            if(!choices.Ready || (!choices.Stores && blocked==null)){Choice(ai,"stock",original,__0,0,chute?"parachute":"no-stores");return;}
            if(__0!=null && (selected==null ? FootFailure(__0.TryCast<Soldier>(),choices.Side)==null
                : Hostile(choices.Side,__0,selected) && selected.IsActive() && !selected.IsEmpty()))
            {
                if(selected!=null)
                {
                    // Equal priority: keep a valid stock vehicle or gunner lock.
                    __0=selected.Cast<Spottable>();
                    Choice(ai,"vehicle",original,__0,0);
                    return;
                }
                choices.Foot=__0;
            }
            choices.Consider(plane.CurrentVisibleTarget,true);
            choices.Consider(plane.GetDriver()?.CurrentVisibleTarget,true);
            foreach(var p in passes.Values)
                if(p.Vehicle!=plane.Pointer && !p.Suspended &&
                   (p.Run?.ActiveContact(choices.Side)==true ||
                    (p.BombUnit!=null && p.BombSide==choices.Side)))
                    choices.Consider(p.Target,false);
            __0=choices.Vehicle!=null?choices.Vehicle.Cast<Spottable>():choices.Foot;
            if(__0==null && !chute && original!=null)__0=Alternative(choices,original,selected??GroundUnit(original));
            Choice(ai,"selection",original,__0,0,chute?"parachute":
                selected!=null?VehicleFailure(selected,choices.Side):
                original==null?"none":FootFailure(original.TryCast<Soldier>(),choices.Side));
        }
        catch(Exception error){Warning(error);}
    }

    // DoAttackTarget can reject a target. Replace the accepted staging point
    // before the first preparingDive rotation, without changing the prefab.
    private static void Accepted(AIPlane __instance,Emplacement? __state)
    {
        var ai=__instance;
        try
        {
            var existing=FindPass(ai);
            var target=ai.targetToAttack;
            if(__state is {} submission)
                StationEvent(ai,ai.planeState==FlightState.preparingDive && target?.Pointer==submission.Gunner.Pointer
                    ?"accepted":"rejected",submission.Weapon,submission.Seat,submission.Gunner);
            if(existing!=null && Diving(ai) && target!=null &&
                (target.Pointer==existing.Target.Pointer || (__state!=null &&
                __state.Weapon.Pointer==existing.Target.Pointer && target.Pointer==__state.Gunner.Pointer)))
            {
                if(__state!=null && target.Pointer==__state.Gunner.Pointer)
                {
                    existing.Station=__state;
                    ai.targetToAttack=existing.Target;
                }
                return;
            }
            if(existing!=null)EndPass(ai,existing,"plan-replaced");
            if(ai.planeState!=FlightState.preparingDive||!ai.HasAIDriver||!Local(ai.veh) || WorkshopAiIsolation.Active)
            {Observe(ai,"native-selection");return;}
            if(target==null)return;
            if(__state is {} station && target.Pointer==station.Gunner.Pointer)
            {
                if((station.Failure()??StationBlock(station.Weapon,ai.veh.Pointer)) is {} issue)
                {
                    StationEvent(ai,"invalid-"+issue,station.Weapon,station.Seat,station.Gunner);
                    ai.CancelAttackingTarget();return;
                }
                target=station.Weapon.Cast<Spottable>();
                ai.targetToAttack=target;
                ai.distanceTotarget=(target.GetCenterOfUnit()-ai.veh.transform.position).magnitude;
                Choice(ai,"emplacement-aim",station.Gunner.Cast<Spottable>(),target,0);
            }
            var pass=MakePass(ai,target,true);
            if(__state!=null && target.Pointer==__state.Weapon.Pointer)pass.Station=__state;
            if(pass.Mode!=DiveMode.BreakOff && !WorkshopAiIsolation.Active)
            {
                try{PrepareApproach(ai,target,pass);}
                catch(Exception e){Warning(e);}
            }
            Observe(ai,"selected",pass);
            if(pass.Mode==DiveMode.BreakOff){ai.CancelAttackingTarget();return;}
            passes[pass.Vehicle]=pass;
            PrepareFootLock(ai,pass);
        }
        catch(Exception e){Warning(e);}
    }

    // Native orders already underway when a pilot becomes local may have
    // skipped DoAttackTarget. Adopt the live goal once, including its seat.
    private static Pass RecoverPass(AIPlane ai,Spottable target)
    {
        var plane=ai.veh;
        if(passes.TryGetValue(plane.Pointer,out var held))return held;
        Emplacement? station=null;
        var v=GroundUnit(target);
        if(v!=null && !NativeVehicleViews.Is<MovableVehicle>(v) && !v.IsAirVehicle()
            && !NativeVehicleViews.Is<VehicleParachute>(v))
        {
            station=Operator(ai,v,plane.GetVehicleFaction());
            if(station==null)
            {
                StationEvent(ai,"late-no-operator",v);
                return passes[plane.Pointer]=new(target,plane.Pointer,DiveMode.BreakOff);
            }
            target=v.Cast<Spottable>();
            ai.targetToAttack=target;
            ai.distanceTotarget=(v.GetCenterOfUnit()-plane.transform.position).magnitude;
        }
        var pass=MakePass(ai,target,ai.planeState==FlightState.preparingDive);
        pass.Station=station;
        passes[pass.Vehicle]=pass;
        Observe(ai,"late-plan",pass);
        PrepareFootLock(ai,pass);
        return pass;
    }

    private static void DiveAngle(AIPlane __instance,ref float __result)
    {
        if(FindPass(__instance) is not {Suspended:false} p || !Diving(__instance))return;
        if(p.Run is {} run)__result=run.Plan.Angle;
        else if(p.Mode==DiveMode.Strafe)__result=Math.Min(__result,12f);
    }

    private static string? BombFailure(AIPlane ai,Pass pass,bool release)
    {
        if(!attackTarget.Matches(ai,pass.Target,static a=>a.targetToAttack) &&
            ai.targetToAttack?.Pointer!=pass.Target.Pointer)return "lock-changed";
        if(pass.BombUnit is {} unit)
        {
            return pass.Station is {} station ? station.Failure():VehicleFailure(unit,pass.BombSide);
        }
        // MaintainFootLock already validates the current soldier and swaps
        // invalid locks. Check again at release, including faction/visibility.
        return release || pass.Contacts==null
            ? FootFailure(pass.Target.TryCast<Soldier>(),pass.BombSide):null;
    }

    private static bool AllowBombs(VehiclePlane __instance)
    {
        if(current==null)return true;
        if(intercepts.ContainsKey(__instance.Pointer))return false;
        // Vanilla also invokes DropBombs outside the main release step.
        // Apply the same veto to subsequent AI drops, never to player input.
        if(!passes.TryGetValue(__instance.Pointer,out var p) || p.Suspended)
        {
            try
            {
                if(WorkshopAiIsolation.Active || current.veh?.Pointer!=__instance.Pointer || !Local(__instance))return true;
                var point=__instance.PredictBombImpactPosition();
                return FiniteImpact(point) && !FriendlyAt(__instance,__instance.GetVehicleFaction(),point);
            }
            catch(Exception e){Warning(e);return false;}
        }
        if(p.Mode!=DiveMode.Bomb){Observe(current,"bomb-blocked",p);return false;}
        // Native Update calls ExitDive immediately after DropBombs even if
        // the last-moment release check vetoes the drop.
        try
        {
            if(current.planeState!=FlightState.doingDive || current.veh?.Pointer!=p.Vehicle)return false;
            if(BombFailure(current,p,true) is {} reason)
            {
                Observe(current,"bomb-veto:"+reason,p);
                return false;
            }
            var impact=__instance.PredictBombImpactPosition();
            if(!FiniteImpact(impact) || FriendlyAt(__instance,p.BombSide,impact))
            {
                Observe(current,"bomb-veto:impact",p);
                return false;
            }
            Observe(current,"bomb-request",p);
            return true;
        }
        catch(Exception e){Warning(e);return false;}
    }

    private static Vehicle? GroundUnit(Spottable target)
    {
        if(target.TryCast<Vehicle>() is {} v)return v;
        return target.TryCast<Soldier>() is {} s && s!=null && s.IsOnVehicle()?s.GetCurrentVehicle():null;
    }

    private static bool Armor(Vehicle? v)=>v!=null && GroundCombatAI.Kind(v) is "tracked" or "armoured_wheeled" or "halftrack";
    // Use the fixed weapon rosters, not IsStatic (also true for unrelated props).
    // The ship itself is not a gun emplacement.
    private static bool FixedWeapon(string? name)
    {
        if(string.IsNullOrEmpty(name))return false;
        var id=ArmorThicknessPolicy.Normalize(name);
        return ArmorThicknessPolicy.FixedGuns.Contains(id)
            || (id!="Battleship USA 1" && ArtilleryDamagePolicy.Protected(id));
    }
    private static bool Hostile(string faction,Spottable target,Vehicle? v)
    {
        if(v is not null)return v!=null && v.life>0 && !v.IsDisabled() && !v.IsAirVehicle()
            && !NativeVehicleViews.Is<VehicleParachute>(v)
            && ResourcesManager.IsEnemyFaction(faction,v.GetVehicleFaction());
        var soldier=target.TryCast<Soldier>();
        return soldier!=null && soldier.IsAlive && !soldier.IsOnVehicle() && !soldier.FallingWithParachute()
            && ResourcesManager.IsEnemyFaction(faction,soldier.faction);
    }

    private static Pass MakePass(AIPlane ai,Spottable target,bool staging)
    {
        var plane=ai.veh;
        var unit=GroundUnit(target);
        var faction=plane.GetVehicleFaction();
        Pass Bomb()
        {
            var pass=new Pass(target,plane.Pointer,DiveMode.Bomb){BombUnit=unit,BombSide=faction};
            if(!WorkshopAiIsolation.Active && Local(plane) && plane.GetRigidbody() is {} body && body!=null)
            {
                float speed=body.GetPointVelocity(body.worldCenterOfMass).magnitude;
                pass.BombPower=AirDivePolicy.DivePower(speed);
                pass.BombSpeed=AirDivePolicy.DiveSpeed(speed,MathF.Sin(MathF.Abs(ai.GetCurrentAttackDiveAngle())*MathF.PI/180f),
                    (float)RebuiltBallistics.Gravity());
            }
            return pass;
        }
        bool bombs=ai.HasBombsToDeliver();
        var gun=ai.GetPilotGun();
        // ChooseContact resolves all eligible vehicle and emplacement
        // candidates before it falls back to a dismounted soldier.
        bool infantry=unit==null && target.TryCast<Soldier>() is {} foot && FootFailure(foot,faction)==null;
        bool stores=bombs || (infantry && HasRockets(ai));
        bool guns=infantry && stores && gun!=null && new PilotLoad(gun,false).Ready!=0;
        if(guns)
        {
            if(AirDivePolicy.InfantryStrafe(infantry,stores,guns,UnityEngine.Random.value))
            {
                var strafe=new Pass(target,plane.Pointer,DiveMode.Strafe);
                if(bombs && staging)
                {
                    // A loaded bomb bay would otherwise give this gun pass
                    // the bomber's steep staging waypoint and pullout height.
                    var goal=target.GetCenterOfUnit();
                    var radial=ai.flyTargetPosition-goal;
                    radial.y=0;
                    float angle=Math.Min(12f,plane.diveAlignAnge)*Mathf.Deg2Rad;
                    if(radial.sqrMagnitude>=1)
                        ai.flyTargetPosition=goal+(radial.normalized*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle))*AIPlane.diveAlignDistance;
                }
                Observe(ai,"infantry-strafe",strafe);
                return strafe;
            }
            Observe(ai,"infantry-stores");
        }
        if(gun!=null && Local(plane))
        {
            foreach(var rack in P51Volley.ForGun(gun))
            {
                if(!rack.IsRocket || rack.Weapon.loadedAmmoCount<=0)continue;
                var profile=Profile(rack);
                if(!Hostile(faction,target,unit))return new(target,plane.Pointer,DiveMode.BreakOff);
                var mode=AirDivePolicy.Choose(bombs,true,bombs?UnityEngine.Random.value:1f);
                if(mode==DiveMode.Bomb)return Bomb();
                if(mode==DiveMode.Rocket && profile!=null && RebuiltBallistics.Enabled)
                {
                    var run=RocketRun.Create(ai,target,unit,faction,rack,profile,staging);
                    if(run!=null)return new(target,plane.Pointer,mode,run);
                }
                Observe(ai,profile==null?"unknown-profile":
                    !RebuiltBallistics.Enabled?"ballistics-off":"no-plan");
                return bombs?Bomb():new(target,plane.Pointer,DiveMode.BreakOff);
            }
        }
        return bombs?Bomb():new(target,plane.Pointer,DiveMode.Strafe);
    }

    private static AirRocketProfile? Profile(P51VolleyState rack)
    {
        var data=rack.Weapon.BulletData;
        if(data==null||AircraftRocketData.AmmoName(data)==null)return null;
        return AirRocketProfile.For(FinalAmmoTables.BoundAmmoId(data));
    }

    private static int GunSlot(TurretGun gun,bool randomClass)
    {
        var weapons=gun.weapons;
        int machine=-1,cannon=-1;
        for(int i=0;i<weapons.Length;i++)
        {
            var w=weapons[i];
            if(w==null||w.loadedAmmoCount<=0||P51Volley.ForWeapon(w)?.IsRocket==true)continue;
            var round=w.BulletData;
            if(round==null||round.shellType==ShellType.Rocket||AircraftRocketData.AmmoName(round)!=null)continue;
            if(round.caliber<20)
            {
                if(!randomClass)return i;
                if(machine<0)machine=i;
            }
            else if(cannon<0)cannon=i;
        }
        return AirDivePolicy.StrafeSlot(machine,cannon,
            machine>=0 && cannon>=0 ? UnityEngine.Random.value : 0f);
    }

    private static void Select(TurretGun gun,int index)
    {
        if(!gun.combinedFireActive && gun.selectedWeapon_id==index)return;
        gun.pressTriggerRequest=false;
        gun.StopFire();
        gun.combinedFireActive=false;
        gun.selectedWeapon_id=(short)index;
        gun.selectedAmmo_id=gun.weapons[index].loadedAmmo_id;
    }

    private static void SelectGuns(TurretGun gun,ref bool pressed)
    {
        var weapon=gun.selectedWeapon;
        if(!gun.combinedFireActive && weapon!=null && P51Volley.ForWeapon(weapon)?.IsRocket!=true
            && weapon.loadedAmmoCount>0 && weapon.BulletData is {} round && round.shellType!=ShellType.Rocket
            && AircraftRocketData.AmmoName(round)==null)return;
        if(gun.combinedFireActive && !P51Volley.ForGun(gun).Any(w=>w.IsRocket))
        {
            bool rocket=false;
            foreach(var w in gun.weapons)if(w!=null && w.BulletData is {} data &&
                (data.shellType==ShellType.Rocket || AircraftRocketData.AmmoName(data)!=null)){rocket=true;break;}
            if(!rocket)return;
        }
        int index=GunSlot(gun,false);
        if(index>=0)Select(gun,index);else pressed=false;
    }

    // A strafe can now carry live stores. Never dispatch a stock rocket
    // through a gun request. Managed rockets use Authorize below.
    internal static bool AllowStockShot(TurretGun gun,TurretWeapon weapon,Soldier? shooter,bool fake)
    {
        if(fake || !installed || WorkshopAiIsolation.Active)return true;
        bool rocket=false;
        try
        {
            var root=gun.rootVehicle ?? gun.GetRootVehicle();
            if(root==null || !NativeVehicleViews.Is<VehiclePlane>(root))return true;
            var data=weapon.BulletData;
            if(data==null || (data.shellType!=ShellType.Rocket && AircraftRocketData.AmmoName(data)==null))
                return pursuits.Count==0 || AllowAirShot(root.Pointer,gun,weapon,shooter,Time.time,stock:true);
            rocket=true;
            if(WorkshopAiIsolation.Exempt(root) || (shooter!=null && !shooter.IsAI()))return true;
            var plane=NativeVehicleViews.As<VehiclePlane>(root);
            if(plane==null || !Local(plane))return true;
            return false;
        }
        catch(Exception e){Warning(e);return !rocket;}
    }

    // TurretGun.Update may dispatch after AIPlane.Update returns. Check the
    // actual controlling soldier, live target, rail and salvo at that boundary.
    internal static bool Authorize(P51VolleyState rack,Soldier? pilot,int[] active,out RocketRun? authorized)
    {
        authorized=null;
        if(!installed||WorkshopAiIsolation.Active)return true;
        try
        {
            if(WorkshopAiIsolation.Exempt(rack.Vehicle))return true;
            if(pilot==null)return rack.Vehicle==null || !rack.Vehicle.IsLocalAIDriving();
            if(!pilot.IsAI())return true;
            if(rack.Vehicle!=null && pursuits.TryGetValue(rack.Vehicle.Pointer,out var air) && air.Engaged)
                return CanAirLaunch(air,rack,pilot,active);
            foreach(var p in passes.Values)
                if(!p.Suspended && p.Run is {} run && run.Rack==rack && run.CanLaunch(pilot,active))
                {authorized=run;return true;}
        }
        catch(Exception e){Warning(e);}
        return false;
    }

    internal sealed partial class RocketRun
    {
        partial void Gate(string reason);
        partial void PathContact(Collider collider,Vector3 hit,Vector3 predicted,float offset,string verdict);
        private AIPlane ai;
        private readonly VehiclePlane plane;
        private readonly Soldier pilot;
        private Spottable target;
        private readonly Vehicle? unit;
        private readonly bool precision;
        private readonly string faction;
        internal readonly P51VolleyState Rack;
        private readonly AirRocketProfile profile;
        private readonly int slot;
        private readonly AirDivePolicy.Salvo salvo=new();
        private int strafeSlot=-2;
        private bool strafeCannon;
        internal readonly AirDivePolicy.Plan Plan;
        private readonly float radius;
        internal bool ActiveContact(string side)=>side==faction && !abort && !salvo.Done
            && ai!=null && plane!=null && Diving(ai) && unit!=null && ai.targetToAttack?.Pointer==target.Pointer;
        private float retryAt,nextGuide,started=-1,firstTime;
        private int firingGun=-1;
        private bool rocketRequested,stop,abort;
        private int request=-1,rail=-1,ammo;
        private Vector3 correction;
        private float miss=float.PositiveInfinity;
        private static Il2CppStructArray<RaycastHit>? hits;

        private RocketRun(AIPlane ai,Spottable target,Vehicle? unit,string faction,P51VolleyState rack,
            AirRocketProfile profile,AirDivePolicy.Plan plan,int slot,Soldier pilot)
        {
            this.ai=ai;plane=ai.veh;this.pilot=pilot;this.target=target;this.unit=unit;
            precision=Armor(unit) || (profile==AirRocketProfile.Rbs && unit!=null && FixedWeapon(
                string.IsNullOrEmpty(unit.name_id)?unit.gameObject.name:unit.name_id));
            this.faction=faction;Rack=rack;this.profile=profile;Plan=plan;this.slot=slot;
            radius=FinalAmmoTables.Definition(profile.Id).Radius;
            ammo=rack.Weapon.loadedAmmoCount;
        }

        internal static RocketRun? Create(AIPlane ai,Spottable target,Vehicle? unit,string faction,
            P51VolleyState rack,AirRocketProfile profile,bool staging)
        {
            var plane=ai.veh;
            var pilot=plane.GetDriver();
            var body=plane.GetRigidbody();
            if(pilot==null||!pilot.IsAI()||body==null){Observe(ai,"pilot-or-body-missing");return null;}
            var active=rack.Available(false);
            int first=AirDivePolicy.Peek(rack.Spec.Barrels,active,rack.NextBarrel);
            if(first<0){Observe(ai,"no-loaded-rail");return null;}
            int other=AirDivePolicy.Peek(rack.Spec.Barrels,active,first+1);
            int slot=-1;
            var weapons=rack.Gun.weapons;
            for(int i=0;i<weapons.Length;i++)if(weapons[i].Pointer==rack.Weapon.Pointer){slot=i;break;}
            if(slot<0){Observe(ai,"slot-missing");return null;}
            var tr=plane.transform;
            AirDivePolicy.Rail LocalRail(int index)
            {
                var rail=rack.Barrels[index];
                return new(N(tr.InverseTransformDirection(rail.position-tr.position)),N(tr.InverseTransformDirection(rail.forward)));
            }
            var plan=AirDivePolicy.Prepare(profile,LocalRail(first),LocalRail(other),
                body.GetPointVelocity(body.worldCenterOfMass).magnitude,plane.rotationSpeed,plane.diveAlignAnge,
                rack.Weapon.BulletData.ActualSpeed,(float)RebuiltBallistics.Gravity(),
                Armor(unit)?UnityEngine.Random.value:null);
            if(plan==null){Observe(ai,"no-ballistic-solution");return null;}
            var run=new RocketRun(ai,target,unit,faction,rack,profile,plan.Value,slot,pilot);
            if(staging)
            {
                var anchor=run.Point();
                var offset=ai.flyTargetPosition-anchor;
                offset.y=0;
                if(offset.sqrMagnitude<1){Observe(ai,"no-staging-direction");return null;}
                Observe(ai,"native-waypoint");
                float angle=plan.Value.Angle*Mathf.Deg2Rad;
                ai.flyTargetPosition=anchor+(offset.normalized*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle))*AIPlane.diveAlignDistance;
            }
            return run;
        }
        internal void BeginFrame(AIPlane owner)
        {
            ai=owner;
            request=-1;
            rocketRequested=false;
            if(!stop)return;
            stop=false;
            if(plane==null || pilot==null || plane.GetDriver()?.Pointer!=pilot.Pointer||!pilot.IsAI())return;
            Rack.Gun.pressTriggerRequest=false;
            Rack.Gun.StopFire();
        }

        internal bool PendingRelease=>!abort && !salvo.Done && Rack.Weapon.loadedAmmoCount>0;
        internal bool MaySwitch=>unit is null && !abort && !salvo.Done && salvo.Fired==0;
        internal void Retarget(Spottable next)
        {
            target=next;
            correction=default;miss=float.PositiveInfinity;retryAt=nextGuide=0;
            request=-1;rocketRequested=false;rail=-1;
            Gate("new-contact");
        }

        private string? InvalidReason()
        {
            if(abort)return "aborted";
            if(salvo.Done)return "salvo-complete";
            if(ai==null || plane==null || ai.veh?.Pointer!=plane.Pointer)return "lost-plane";
            if(ai.planeState!=FlightState.doingDive)return "left-dive";
            if(!Local(plane))return "not-local-ai";
            if(pilot==null || plane.GetDriver()?.Pointer!=pilot.Pointer || !pilot.IsAI())return "pilot-changed";
            if(!attackTarget.Matches(ai,target,static a=>a.targetToAttack) && ai.targetToAttack?.Pointer!=target.Pointer)
                return "lock-changed";
            if(FindPass(ai)?.Station is {} station)
            {
                if(station.Failure() is {} reason)return reason;
            }
            else if(!Hostile(faction,target,unit))
                return unit is null ? FootFailure(target.TryCast<Soldier>(),faction)??"invalid-foot"
                    : VehicleFailure(unit,faction)??"invalid-vehicle";
            if(plane.GetVehicleFaction()!=faction)return "pilot-faction";
            if(ammo<=0)return "empty-rack";
            if(Rack.Gun==null || P51Volley.ForWeapon(Rack.Weapon)!=Rack)return "rack-changed";
            if(ammo!=Rack.Weapon.loadedAmmoCount)return "ammo-changed";
            if(Profile(Rack)!=profile)return "profile-changed";
            return RebuiltBallistics.Enabled?null:"ballistics-off";
        }

        // Only the outbound waypoint is fixed. Both Guide and CanLaunch
        // sample the live center, even between the two shots of the pair.
        private Vector3 Point()=>unit!=null?unit.GetCenterOfUnit():target.GetCenterOfUnit();

        private bool Solve(int barrel,Vector3 goal,out AirDivePolicy.Solution solution,out Vector3 origin,out Vector3 dir)
        {
            var muzzle=Rack.Barrels[barrel];
            origin=muzzle.position;dir=muzzle.forward;
            AircraftLaunchSafety.CorrectLaunch(plane,ref origin,ref dir);
            var carrier=plane.GetRigidbody().GetPointVelocity(origin);
            var velocity=Vector3.zero;
            if(unit!=null)
            {
                if(NativeVehicleViews.Is<MovableVehicle>(unit) && unit.GetRigidbody() is {} body && body!=null)
                    velocity=body.GetPointVelocity(goal);
            }
            else if(target.TryCast<Soldier>() is {} foot && foot!=null)
                velocity=foot.GetCurrentVelocity();
            if(!float.IsFinite(velocity.sqrMagnitude))velocity=Vector3.zero;
            return AirDivePolicy.Predict(profile,N(dir)*Rack.Weapon.BulletData.ActualSpeed,N(carrier),
                (float)RebuiltBallistics.Gravity(),N(goal-origin),N(velocity),out solution);
        }

        internal void Abort(ref Quaternion rotation)
        {
            abort=true;
            rotation=ai.RotationParallelToground(rotation);
            if(ai.planeState==FlightState.doingDive)ExitAndStop(ai,"rocket abort");
        }

        // Fixed emplacements use the same RBS aim tolerance, with no moving-body lead.
        private float Tolerance=>precision?3.5f:Math.Clamp(radius*.65f,4,6);

        internal void Guide(ref Quaternion rotation,ref DiveAlignment alignment)
        {
            float now=Time.time;
            if(started<0)started=now;
            var invalid=InvalidReason();
            if(invalid!=null||now-started>24 || (salvo.Fired>0 && now-firstTime>1.1f))
            {if(!abort)Gate(invalid??(now-started>24?"dive-timeout":"pair-timeout"));Abort(ref rotation);return;}
            var tr=plane.transform;
            var goal=Point();
            var delta=goal-tr.position;
            var rb=plane.GetRigidbody();
            var v=rb.GetPointVelocity(rb.worldCenterOfMass);
            float descent=-v.y;
            float height=-delta.y;
            float range=delta.magnitude;
            float floor=Plan.Floor+Math.Max(15,descent*.45f);
            if(height<=floor||range<150||!float.IsFinite(range))
            {Gate(height<=floor?"pullout-height":"too-close");Abort(ref rotation);return;}
            plane.SetMoveDir(new Vector2(0,AirDivePolicy.DiveCommand(Plan.Throttle,Plan.Speed,v.magnitude)));
            float until=descent>1?(height-Plan.Height)/descent:float.PositiveInfinity;
            if(now>=nextGuide)
            {
                nextGuide=now+(until>2?.12f:.04f);
                rail=AirDivePolicy.Peek(Rack.Spec.Barrels,Rack.Available(false),Rack.NextBarrel);
                if(rail<0){Gate("no-rail");Abort(ref rotation);return;}
                if(Solve(rail,goal,out var sol,out var origin,out var axis))
                {
                    miss=sol.Miss.Length();
                    // Aim by rotating the airframe. Subtract the inherited motion from
                    // the lever arm, since the velocity vector lags the nose in a turn.
                    float lever=Math.Max(range*.5f,range-Vector3.Dot(v,axis)*sol.Time);
                    var turn=Quaternion.FromToRotation(axis,axis+U(sol.Miss)/lever);
                    correction=turn*tr.forward-delta.normalized;
                    if(correction.sqrMagnitude>.04f)correction=correction.normalized*.2f;
                }
                else{miss=float.PositiveInfinity;correction=default;}
            }
            rotation=ai.RotationTo(goal+correction*range);
            if(until>0)
            {
                bool stable=alignment.Update(now,N(tr.forward),N(v),N(delta));
                if(salvo.Fired==0 && until<=1.5f && stable)
                {
                    // Commit once per approach, even while waiting for the shorter cannon window.
                    if(strafeSlot==-2)
                    {
                        strafeSlot=GunSlot(Rack.Gun,true);
                        strafeCannon=strafeSlot>=0 && Rack.Gun.weapons[strafeSlot].BulletData.caliber>=20;
                    }
                    if(strafeSlot>=0 && salvo.Guns(now,until,strafeCannon))
                    {
                        if(FriendlyAhead(plane,faction))
                        {
                            if(firingGun>=0)SilencePilot(ai);
                            Gate("strafe-friendly");return;
                        }
                        request=strafeSlot;
                    }
                }
                Gate(descent<=1?"not-descending":request>=0?"guns":until>1.5f?"approach":"pre-release");
                return;
            }
            // Guidance, timeouts and the pull-out floor remain active while waiting.
            if(now<retryAt)return;
            Gate(now<salvo.Next||now<Rack.Weapon.nextAvailableShot?"cooldown":range>Plan.Range*1.25f?"range":
                !float.IsFinite(miss)?"no-solution":miss>Tolerance?"aim-error":"waiting-rack");
            if(!float.IsFinite(until)||now<salvo.Next||now<Rack.Weapon.nextAvailableShot||
                range>Plan.Range*1.25f||miss>Tolerance||Rack.Weapon.IsReloading())return;
            request=slot;
            Gate("request");
        }

        // The stock controller clears the trigger at the beginning of Update.
        // Make one positive request at its end, even when the stock center-ray
        // angle test never requested fire. Native gun update still owns the shot.
        internal void Request()
        {
            var gun=Rack.Gun;
            if(firingGun>=0 && firingGun!=request)
            {
                // Stop the pending stagger wave at the end of the strafe window.
                if(P51Volley.ForWeapon(gun.weapons[firingGun]) is {} firing)
                    P51Volley.CancelStagger(firing);
                firingGun=-1;
            }
            if(request<0||abort||salvo.Done)return;
            if(request!=slot)firingGun=request;
            Select(gun,request);
            rocketRequested=request==slot;
            gun.SetGunTriggerPressed(true,pilot);
#if AIR_DECISIONS
            if(!rocketRequested && FindPass(ai) is {Station:not null} pass)StationTrigger(ai,pass,true);
#endif
        }

        internal bool CanLaunch(Soldier who,int[] active)
        {
            if(InvalidReason() is {} problem){if(!abort)Gate(problem);return false;}
            if(!rocketRequested || who.Pointer!=pilot.Pointer || Time.time<salvo.Next ||
               AirDivePolicy.Peek(Rack.Spec.Barrels,active,Rack.NextBarrel)!=rail || Rack.Gun.combinedFireActive ||
               Rack.Gun.selectedWeapon_id!=slot){Gate("dispatch-mismatch");return false;}
            rocketRequested=false;
            var goal=Point();
            if(!Solve(rail,goal,out var sol,out var origin,out _)||sol.Miss.Length()>Tolerance)
            {Observe(ai,"release-aim-error");return false;}
            if(origin.y-goal.y<=Plan.Floor+12){Observe(ai,"release-too-low");return false;}
            if(Safe(origin,sol))return true;
            // Do not latch the trigger or spend a salvo slot on a vetoed launch.
            Rack.Gun.pressTriggerRequest=false;
            retryAt=Time.time+.08f;
            nextGuide=0;
            return false;
        }

        private static Vehicle? Owner(Collider c)
        {
            var part=c.GetComponent<VehicleDamagablePart>();
            return part!=null && part.rootVeh!=null?part.rootVeh:c.GetComponentInParent<Vehicle>();
        }

        // Only at a real release. A single center ray misses hills beneath a
        // curved path. Include the short distance from aim height to ground.
        private bool Safe(Vector3 origin,AirDivePolicy.Solution solution)
        {
            int mask=ResourcesManager.bulletMask;
            var buffer=hits??=new Il2CppStructArray<RaycastHit>(48);
            int steps=Math.Clamp((int)Math.Ceiling(solution.Time/.16f),4,24);
            var predicted=origin+U(solution.Impact);
            var impact=predicted;
            var from=origin;
            Collider? first=null;
            float offset=0;
            for(int i=1;i<=steps+1;i++)
            {
                var to=i==steps ? predicted : origin+U(AirDivePolicy.PathPoint(
                    i>steps ? solution.Time+.05f : solution.Time*i/steps));
                var segment=to-from;
                float length=segment.magnitude;
                int count=Physics.RaycastNonAlloc(new Ray(from,segment.normalized),buffer,length,mask,QueryTriggerInteraction.Ignore);
                if(count==buffer.Length){Gate("ray-overflow");return false;}
                float nearest=float.PositiveInfinity;
                Vector3 point=default;
                for(int j=0;j<count;j++)
                {
                    var hit=buffer[j];var c=hit.collider;
                    if(c==null||hit.distance>=nearest||Owner(c)?.Pointer==plane.Pointer)continue;
                    nearest=hit.distance;point=hit.point;first=c;
                }
                if(float.IsFinite(nearest))
                {
                    impact=point;
                    offset=(i>steps?1f:-1f)*(point-predicted).magnitude;
                    break;
                }
                from=to;
            }
            // Always check friends at the actual first impact, including the
            // short ground probe after crossing the predicted target plane.
            bool friendly=FriendlyAt(plane,faction,impact);
            bool blocked=AirDivePolicy.BlocksRocket(offset,radius);
            if(friendly||blocked)Gate(friendly?"friendly-near-impact":"path-obstructed");
            if(first!=null)PathContact(first,impact,predicted,offset,
                friendly?"friendly":blocked?"blocked":offset>0?"beyond":"near");
            return !friendly&&!blocked;
        }

        internal void Dispatched(int before,int cursor)
        {
            try
            {
                float now=Time.time;
                int left=Rack.Weapon.loadedAmmoCount;
                stop=true;
                Rack.Gun.pressTriggerRequest=false;
                if(!salvo.Confirm(now,before,left,Rack.Spec.Period,Rack.Weapon.nextAvailableShot))
                {
                    Observe(ai,"unconfirmed-shot");
                    if(left==before)Rack.NextBarrel=cursor;
                    else abort=true;
                    return;
                }
                ammo=left;
                nextGuide=0;
                if(salvo.Fired==1)firstTime=now;
                Observe(ai,salvo.Done?"last-shot":"first-shot");
                if(salvo.Done && ai!=null && ai.planeState==FlightState.doingDive)
                {
                    ai.ExitDive();
                    plane.Rotate(ai.RotationParallelToground(plane.transform.rotation));
                }
            }
            catch(Exception e){abort=true;Warning(e);}
        }
    }
}
