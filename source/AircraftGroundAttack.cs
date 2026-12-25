using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Separate detour owner; a failure here must not remove earlier mod features.
internal static partial class AircraftGroundAttack
{
    private const string Owner = Plugin.Id + ".groundattack";
    private static Harmony? harmony;
    [ThreadStatic] private static AIPlane? current;
    internal static AIPlane? IsolationCurrent {get=>current;set=>current=value;}
    private static readonly LiveReference<AIPlane,Spottable> attackTarget=new(nameof(AIPlane.targetToAttack));
    private sealed class Pass
    {
        internal Spottable Target;
        internal FootContacts? Contacts;
        internal Emplacement? Station;
        internal float BombPower,BombSpeed;
        internal Vehicle? BombUnit;
        internal string BombSide="";
        internal int AimSlot=-2,AimAmmo=-1; // -2 unchosen, -1 no usable gun
        internal readonly float StrafePower;
        internal DiveAlignment Alignment;
        internal bool ReadyToFire,Stopped;
        internal float NextAirCheck=Time.time+.8f;
        internal bool Suspended;
#if AIR_DECISIONS
        internal readonly int Serial=++nextPass;
        internal bool Firing;
#endif
        internal Vector3? StrafePoint;
        internal readonly IntPtr Vehicle;
        internal readonly AircraftBurstPolicy Schedule;
        internal readonly DiveMode Mode;
        internal readonly RocketRun? Run;
        internal Pass(Spottable target,IntPtr vehicle,DiveMode mode,RocketRun? run=null)
        {
            Target = target; Vehicle = vehicle;
            Mode=mode; Run=run;
            bool bombing=mode!=DiveMode.Strafe;
            Schedule = new(bombing, bombing ? 2 : UnityEngine.Random.Range(2, 8));
            if(!bombing)StrafePower=UnityEngine.Random.Range(.75f,.85f);
        }
    }
    private static readonly Dictionary<IntPtr, Pass> passes = new();
    // Calls (including argument evaluation) disappear in ordinary builds.
    static partial void Observe(AIPlane ai,string? decision=null,Pass? pass=null,string? stationData=null);
    static partial void StationEvent(AIPlane ai,string action,Vehicle weapon,Turret? seat=null,Soldier? gunner=null);
    static partial void StationTrigger(AIPlane ai,Pass p,bool pressed);
    static partial void ForgetAircraft(IntPtr vehicle);
    private static bool warned;
    internal static void Initialize()
    {
        harmony = new Harmony(Owner);
        try
        {
            Patch(typeof(AIPlane), "Update", nameof(Begin), null, nameof(End));
            Patch(typeof(AIPlane), "NeedRefill", null, nameof(CheckSupply));
            Patch(typeof(AIPlane), "GetBestAircraftVisibleEnemy", nameof(BeginSearch), nameof(RejectChute));
            Patch(typeof(AIPlane), "TargetIsPlane", null, nameof(SearchCandidate));
            Patch(typeof(AIPlane), "DoAttackTarget", nameof(PreferRocketTarget), nameof(Accepted));
            Patch(typeof(AIPlane), "GetCurrentAttackDiveAngle", null, nameof(DiveAngle));
            Patch(typeof(AIPlane), "IsRotatedTowardPos", nameof(StrafeAlignment));
            Patch(typeof(VehiclePlane), "DropBombs", nameof(AllowBombs), nameof(StopAfterBombs));
            Patch(typeof(AIPlane), "CancelAttackingTarget", null, nameof(Reset));
            // AIPlane.OnDestroy is an empty native body folded together with
            // 555 unrelated callbacks/Dispose methods. Detouring it redirects
            // all those callers. Vehicle.OnDestroy has its own real body.
            Patch(typeof(Vehicle), "OnDestroy", nameof(DestroyVehicle));
            Patch(typeof(AIPlane), "SelectBestAmmoCheck", nameof(ExposePools), null, nameof(RestorePools));
            Patch(typeof(TurretGun), "SetGunTriggerPressed", nameof(Trigger));
            Patch(typeof(VehiclePlane), "Rotate", nameof(Rotate));
            installed=true;
        }
        catch { harmony.UnpatchSelf(); passes.Clear(); throw; }
#if AIR_DECISIONS
        StartDecisionTrace();
#endif
    }
    private static void Patch(Type type, string name, string? prefix = null, string? postfix = null, string? finalizer = null)
    {
        harmony!.Patch(AccessTools.Method(type, name),
            prefix: prefix == null ? null : new HarmonyMethod(typeof(AircraftGroundAttack), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(AircraftGroundAttack), postfix),
            finalizer: finalizer == null ? null : new HarmonyMethod(typeof(AircraftGroundAttack), finalizer));
    }
    private static void Warning(Exception error)
    {
        if (warned) return;
        warned = true;
        Plugin.Logger.LogWarning("Ground attack AI fallback to original behavior: " + error);
    }
    private static void Begin(AIPlane __instance, out AIPlane? __state)
    {
        __state = current;
        current = null;
        try
        {
            if (__instance.HasAIDriver) current = __instance;
            if(intercepts.Count>0 && __instance.veh is {} aircraft && aircraft!=null)
                FinishIntercept(__instance,aircraft,current!=null);
            var p=FindPass(__instance);
            if(p==null && current!=null && !WorkshopAiIsolation.Active && Diving(__instance)
               && Local(__instance.veh) && __instance.targetToAttack is {} late)
                p=RecoverPass(__instance,late);
            if(p!=null)
            {
                if(!Diving(__instance))EndPass(__instance,p,"plan-left");
                else if(current==null || WorkshopAiIsolation.Active || !Local(__instance.veh))
                {
                    if(!p.Suspended)Observe(__instance,"plan-suspended",p);
                    p.Alignment=default;
                    p.Suspended=true;
                }
                else
                {
                    bool resumed=p.Suspended;
                    if(resumed)Observe(__instance,"plan-resumed",p);
                    p.Suspended=false;
                    p.Run?.BeginFrame(__instance);
                    p.StrafePoint=null;
                    p.ReadyToFire=false;
                    if(p.Station is {} station && (station.Failure()??(resumed?StationBlock(station.Weapon,p.Vehicle):null)) is {} why)
                    {
                        Observe(__instance,"emplacement-lost:"+why,p);
                        if(__instance.planeState==AIPlane.PlaneAIState.doingDive)ExitAndStop(__instance,"weapon-lost");
                        else __instance.CancelAttackingTarget();
                        EndPass(__instance,p,"plan-invalid");
                    }
                    else if(!BeginIntercept(__instance,__instance.veh,p))
                    {
                        if(p.Contacts!=null)MaintainFootLock(__instance,p);
                        if(p.Mode==DiveMode.Bomb && Diving(__instance) &&
                           BombFailure(__instance,p,false) is {} problem)
                        {
                            Observe(__instance,"bomb-target-lost:"+problem,p);
                            if(__instance.planeState==AIPlane.PlaneAIState.doingDive)
                                ExitAndStop(__instance,"bomb-abort");
                            else __instance.CancelAttackingTarget();
                            EndPass(__instance,p,"plan-invalid");
                        }
                    }
                }
            }
            UpdateTraffic(__instance,current!=null);
        }
        catch (Exception error) { Warning(error); }
    }
    private static Exception? End(AIPlane __instance, AIPlane? __state, Exception? __exception)
    {
        bool controlled=current is not null;
        search=default;
        current = __state;
        try
        {
            if(pursuits.Count!=0 && __instance!=null)FinishAir(__instance,controlled && __exception==null);
            if(controlled && __instance!=null && __exception==null)FinishSupply(__instance);
            if(controlled && __instance!=null)Observe(__instance,__exception==null?null:"update-exception");
            if(__instance!=null && FindPass(__instance) is {} p)
            {
                if(!Diving(__instance))EndPass(__instance,p,"plan-end");
                else if(controlled && !p.Suspended && __exception==null && p.Run is {} run && __instance.planeState==AIPlane.PlaneAIState.doingDive)
                    run.Request();
#if AIR_DECISIONS
                if(p.Firing && controlled && !p.Suspended && __instance.planeState==AIPlane.PlaneAIState.doingDive
                    && __instance.GetPilotGun() is {} gun && !gun.pressTriggerRequest)
                    StationTrigger(__instance,p,false);
#endif
            }
        }
        catch (Exception error) { Warning(error); }
        return __exception;
    }
    private static void Reset(AIPlane __instance)
    {
        try
        {
            if(FindPass(__instance) is {} p && !Diving(__instance))EndPass(__instance,p,"plan-cancel");
            if(intercepts.Count>0 && __instance.veh is {} plane)intercepts.Remove(plane.Pointer);
        }
        catch(Exception e){Warning(e);}
    }
    private static void DestroyVehicle(Vehicle __instance)
    {
        ForgetAircraft(__instance.Pointer);
        pursuits.Remove(__instance.Pointer);
        departures.Remove(__instance.Pointer);
        traffic.Remove(__instance.Pointer);
        returns.Remove(__instance.Pointer);
        intercepts.Remove(__instance.Pointer);
        passes.Remove(__instance.Pointer);
    }
    private static Pass? GetPass(AIPlane ai)
    {
        if (ai.planeState != AIPlane.PlaneAIState.doingDive) return null;
        var id=ai.veh.Pointer;
        passes.TryGetValue(id,out var pass);
        if(pass is {Suspended:true} || WorkshopAiIsolation.Active)return null;
        if(pass?.Mode==DiveMode.BreakOff)return pass;
        var target=pass!=null&&attackTarget.Matches(ai,pass.Target,static p=>p.targetToAttack)
            ?pass.Target:ai.targetToAttack;
        if(pass!=null && (target==null||target.Pointer!=pass.Target.Pointer))
        {
            Observe(ai,"target-changed",pass);
            return passes[id]=new(pass.Target,pass.Vehicle,DiveMode.BreakOff);
        }
        if(target==null)return null;
        return pass??(Local(ai.veh)?RecoverPass(ai,target):null);
    }
    private static void Trigger(TurretGun __instance, ref bool __0)
    {
        // Stock Update first requests false, then true when aligned. Change
        // the final true request; do not StopFire on the initial false request.
        if (!__0 || current == null) return;
        try
        {
            var ai = current;
            var pilot = ai.GetPilotGun();
            if (pilot == null || pilot.Pointer != __instance.Pointer) return;
            if (ai.planeState != AIPlane.PlaneAIState.doingDive)
            {
                // The Rotate hook may have exited the dive earlier this frame.
                if (FindPass(ai)!=null || intercepts.ContainsKey(ai.veh.Pointer)) __0 = false;
                else if(ai.planeState==AIPlane.PlaneAIState.targetingPlane)
                {
                    if(Local(ai.veh) && !WorkshopAiIsolation.Active)__0=false; // FinishAir owns the request.
                    else SelectGuns(__instance,ref __0);
                }
                return;
            }
            var pass = GetPass(ai);
            if (pass == null) return;
            if(pass.Mode is not (DiveMode.Strafe or DiveMode.Bomb)){__0=false;return;}
            if(!pass.ReadyToFire || pass.Stopped || !SameWeapon(pass,__instance))
            {
                __0=false;
                return;
            }
            __0=false;
            if(!pass.Schedule.Firing && !pass.Schedule.Holding)HoldStrafe(ai,pass);
            __0 = pass.Schedule.Allow(Time.time, true, UnityEngine.Random.Range);
            if(pass.Station!=null)StationTrigger(ai,pass,__0);
        }
        catch (Exception error) { Warning(error); }
    }
    private static bool SameWeapon(Pass pass,TurretGun gun)
        => !gun.combinedFireActive && pass.AimSlot>=0 &&
           pass.AimSlot==gun.selectedWeapon_id && pass.AimAmmo==gun.selectedAmmo_id;

    // Pick one loaded weapon for the entire run, including retargets.
    private static bool PrepareGun(Pass pass,TurretGun? gun)
    {
        if(gun==null || pass.Stopped)return false;
        if(pass.AimSlot==-2)
        {
            pass.AimSlot=GunSlot(gun,true);
            if(pass.AimSlot>=0)
                pass.Schedule.Cannon=gun.weapons[pass.AimSlot].BulletData.caliber>=20;
        }
        int slot=pass.AimSlot;
        if(slot<0 || slot>=gun.weapons.Length || gun.weapons[slot] is not {} weapon ||
            weapon==null || weapon.loadedAmmoCount<=0)return false;
        Select(gun,slot);
        pass.AimAmmo=gun.selectedAmmo_id;
        return true;
    }

    private static void CheckLine(Pass pass,VehiclePlane plane,Vector3 point)
    {
        var tr=plane.transform;
        var body=plane.GetRigidbody();
        pass.ReadyToFire=body!=null && pass.Alignment.Update(Time.time,N(tr.forward),
            N(body.velocity),N(point-tr.position));
    }

    private static void StrafeAlignment(AIPlane __instance,ref Vector3 __0)
    {
        if(current?.Pointer==__instance.Pointer && FindPass(__instance) is {} pass
            && pass.StrafePoint is {} point && __instance.planeState==AIPlane.PlaneAIState.doingDive)
        {
            var gun=__instance.GetPilotGun();
            if(gun!=null && SameWeapon(pass,gun))__0=point;
        }
    }
    private static void Rotate(VehiclePlane __instance, ref Quaternion __0)
    {
        if (current == null) return;
        try
        {
            var ai = current;
            if (ai.veh == null || ai.veh.Pointer != __instance.Pointer) return;
            if(ai.planeState==AIPlane.PlaneAIState.targetingPlane)
            {
                GuideAir(ai,__instance,ref __0);
                if(YieldToTraffic(ai,__instance,ref __0) && pursuits.TryGetValue(__instance.Pointer,out var chase))
                {
                    chase.Aligned=false;
                    chase.Orbit=default;
                    chase.Exit=null;
                    chase.Reassess=false;
                }
                return;
            }
            if(Replenishing(ai.planeState))GuideSupply(ai,__instance,ref __0);
            if(YieldToTraffic(ai,__instance,ref __0))
            {
                if(ai.planeState==AIPlane.PlaneAIState.doingDive)ExitAndStop(ai,"air-traffic-break");
                return;
            }
            if(ai.planeState==AIPlane.PlaneAIState.preparingDive && passes.TryGetValue(__instance.Pointer,out var prepared) && !prepared.Suspended
               && !WorkshopAiIsolation.Active && Local(__instance))
            {
                var waypoint=ai.flyTargetPosition;
                if((waypoint-__instance.transform.position).sqrMagnitude>1)
                    __0=ai.RotationTo(waypoint);
                return;
            }
            var pass = GetPass(ai);
            if (pass == null) return;
            if(pass.Mode==DiveMode.BreakOff)
            {
                __0=ai.RotationParallelToground(__0);
                ExitAndStop(ai,"no eligible store");
                return;
            }
            if(pass.Run!=null)
            {
                try{pass.Run.Guide(ref __0,ref pass.Alignment);}
                catch(Exception e){Warning(e);pass.Run.Abort(ref __0);}
                return;
            }
            // Advance even when aim is lost and native Update never requests
            // true. The final burst ends at its deadline, not at next alignment.
            if(pass.Schedule.Holding || pass.Schedule.Firing)
                HoldStrafe(ai,pass);
            pass.Schedule.Tick(Time.time, UnityEngine.Random.Range);
            bool loaded=PrepareGun(pass,ai.GetPilotGun());
            if (pass.Schedule.Bombing)
            {
                if(loaded)CheckLine(pass,__instance,pass.Target.GetCenterOfUnit());
                // Native AIPlane.Update already calls RotationTo on the live
                // target center on every dive step and eases out near release.
                // Keep that steering: no gun lead or rocket offset for bombs.
                if(pass.Mode==DiveMode.Bomb && pass.BombPower>0 && Local(__instance) &&
                    !WorkshopAiIsolation.Active && __instance.GetRigidbody() is {} body && body!=null)
                    __instance.SetMoveDir(new Vector2(0,AirDivePolicy.DiveCommand(pass.BombPower,pass.BombSpeed,
                        body.GetPointVelocity(body.worldCenterOfMass).magnitude)));
                return;
            }
            if (pass.Schedule.Finished || !loaded)
            {
                __0 = ai.RotationParallelToground(__0);
                ExitAndStop(ai, loaded?"burst budget":"strafe-empty");
                return;
            }
            __instance.SetMoveDir(new Vector2(0,pass.StrafePower));
            var center=pass.Target.GetCenterOfUnit();
            float height = ai.transform.position.y - center.y;
            float threshold = AircraftBurstPolicy.ExitHeight(ai.GetCurrentAttackDiveAngle(), __instance.rotationSpeed);
            // Only a gun-only dive steers for gun lead. Bomb and rocket
            // approaches continue to steer for their primary store.
            if (height >= threshold + 65f)
            {
                if(!WorkshopAiIsolation.Active && Local(__instance) &&
                    RebuiltBallistics.StrafeLead(ai,__instance,pass.Target,center,out var point))
                {
                    __0=ai.RotationTo(point);
                    pass.StrafePoint=point;
                }
                CheckLine(pass,__instance,pass.StrafePoint??center);
                return;
            }
            // Update inlines BOTH original height calculations. Override its
            // final dive rotation and call native ExitDive here, rather than
            // patching GetDiveData or altering a shared angle/speed field.
            var aim = ai.RotationTo(center);
            var level = ai.RotationParallelToground(aim);
            __0 = Quaternion.Lerp(aim, level, AircraftBurstPolicy.LevelBlend(height, threshold));
            if (height <= threshold)ExitAndStop(ai, "height");
            else CheckLine(pass,__instance,center);
        }
        catch (Exception error) { Warning(error); }
    }
    private static void StopAfterBombs(VehiclePlane __instance)
    {
        try
        {
            if(current is {} ai && passes.TryGetValue(__instance.Pointer,out var p)
                && p.Mode==DiveMode.Bomb && !p.Suspended && ai.veh?.Pointer==p.Vehicle)
                StopGroundFire(ai,p);
        }
        catch(Exception e){Warning(e);}
    }
    private static void StopGroundFire(AIPlane ai,Pass? pass)
    {
        if(pass!=null)
        {
            if(pass.Stopped)return;
            pass.ReadyToFire=false;
            pass.Stopped=true;
        }
        SilencePilot(ai);
    }
    private static void SilencePilot(AIPlane ai)
    {
        var gun=ai.GetPilotGun();
        if(gun==null)return;
        gun.pressTriggerRequest=false;
        gun.StopFire();
        // Normal release may finish a staggered wing volley. A pullout must not.
        foreach(var rack in P51Volley.ForGun(gun))
            if(rack.TriggerActive || rack.ReleasePending || rack.PressLatched)
                P51Volley.CancelStagger(rack);
    }
    private static void ExitAndStop(AIPlane ai, string reason)
    {
        Observe(ai,reason);
        StopGroundFire(ai,FindPass(ai));
        ai.ExitDive();
    }
    internal sealed class PoolScope
    {
        internal readonly List<(TurretWeapon Weapon, int Index, int Before)> Saved = new();
    }
    private static bool ExposePools(AIPlane __instance, out PoolScope? __state)
    {
        __state = null;
        try
        {
            if(__instance.planeState==AIPlane.PlaneAIState.targetingPlane && current?.Pointer==__instance.Pointer &&
               !WorkshopAiIsolation.Active && Local(__instance.veh))return false;
            if(FindPass(__instance) is {Suspended:false} && Diving(__instance) &&
                current?.Pointer==__instance.Pointer && !WorkshopAiIsolation.Active)return false;
            if (!__instance.HasAIDriver || Time.time <= __instance.nextSwitchAmmoCheck) return true;
            var gun = __instance.GetPilotGun();
            if (gun == null) return true;
            foreach (var state in P51Volley.ForGun(gun))
            {
                if (!state.Spec.Integral || !state.AmmoInitialized) continue;
                var ammos = state.Weapon.ammos;
                if (ammos == null || ammos.Length != 1) continue;
                var ammo = ammos[0];
                (__state ??= new()).Saved.Add((state.Weapon, 0, ammo.totalStoredAmmo));
                ammo.totalStoredAmmo = state.Pools.Total;
                ammos[0] = ammo;
            }
        }
        catch (Exception error) { Warning(error); }
        return true;
    }
    private static Exception? RestorePools(PoolScope? __state, Exception? __exception)
    {
        // Native selection may refresh stock. Restore even on an exception;
        // expose only counts, never spare inventory or start_ammo_count.
        if (__state == null) return __exception;
        foreach (var saved in __state.Saved)
        {
            try
            {
                var ammo = saved.Weapon.ammos[saved.Index];
                ammo.totalStoredAmmo = saved.Before;
                saved.Weapon.ammos[saved.Index] = ammo;
            }
            catch (Exception error) { Warning(error); }
        }
        return __exception;
    }
}
