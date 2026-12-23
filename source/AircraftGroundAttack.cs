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
        internal readonly Spottable Target;
        internal readonly IntPtr Vehicle;
        internal readonly AircraftBurstPolicy Schedule;
        internal readonly DiveMode Mode;
        internal readonly RocketRun? Run;
        internal Pass(Spottable target,IntPtr vehicle,DiveMode mode,RocketRun? run=null)
        {
            Target = target; Vehicle = vehicle;
            Mode=mode; Run=run;
            bool bombing=mode!=DiveMode.Strafe;
            Schedule = new(bombing, bombing ? 2 : UnityEngine.Random.Range(2, 6));
        }
    }
    private static readonly Dictionary<IntPtr, Pass> passes = new();
    // Calls (including argument evaluation) disappear in ordinary builds.
    static partial void Observe(AIPlane ai,string? decision=null,Pass? pass=null);
    static partial void ForgetAircraft(IntPtr vehicle);
    private static bool warned;
    internal static void Initialize()
    {
        harmony = new Harmony(Owner);
        try
        {
            Patch(typeof(AIPlane), "Update", nameof(Begin), null, nameof(End));
            Patch(typeof(AIPlane), "GetBestAircraftVisibleEnemy", nameof(BeginSearch), null);
            Patch(typeof(AIPlane), "TargetIsPlane", null, nameof(SearchCandidate));
            Patch(typeof(AIPlane), "DoAttackTarget", nameof(PreferRocketTarget), nameof(Accepted));
            Patch(typeof(AIPlane), "GetCurrentAttackDiveAngle", null, nameof(DiveAngle));
            Patch(typeof(VehiclePlane), "DropBombs", nameof(AllowBombs));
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
            if(current==null || !Diving(__instance))Reset(__instance);
            else if(passes.TryGetValue(__instance.Pointer,out var p)&&p.Run is {} run)
                run.BeginFrame();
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
            if(controlled && __instance!=null)Observe(__instance,__exception==null?null:"update-exception");
            if(__instance!=null && passes.TryGetValue(__instance.Pointer,out var p))
            {
                if(__exception!=null || !Diving(__instance))Reset(__instance);
                else if(p.Run is {} run && __instance.planeState==AIPlane.PlaneAIState.doingDive)
                    run.Request();
            }
        }
        catch (Exception error) { Warning(error); }
        return __exception;
    }
    private static void Reset(AIPlane __instance) => passes.Remove(__instance.Pointer);
    private static void DestroyVehicle(Vehicle __instance)
    {
        ForgetAircraft(__instance.Pointer);
        pursuits.Remove(__instance.Pointer);
        departures.Remove(__instance.Pointer);
        if (__instance == null || passes.Count == 0) return;
        // Only pointer bookkeeping; do not access a dying Unity component's
        // state/transform, or stop/modify any other vehicle subsystem.
        var vehicle = __instance.Pointer;
        foreach (var key in passes.Where(p => p.Value.Vehicle == vehicle).Select(p => p.Key).ToArray())
            passes.Remove(key);
    }
    private static Pass? GetPass(AIPlane ai)
    {
        if (ai.planeState != AIPlane.PlaneAIState.doingDive) return null;
        var id=ai.Pointer;
        passes.TryGetValue(id,out var pass);
        var target=pass!=null&&attackTarget.Matches(ai,pass.Target,static p=>p.targetToAttack)
            ?pass.Target:ai.targetToAttack;
        if(pass?.Run!=null && (target==null||target.Pointer!=pass.Target.Pointer))
        {
            Observe(ai,"target-changed",pass);
            return passes[id]=new(pass.Target,pass.Vehicle,DiveMode.BreakOff);
        }
        if(target==null)return null;
        var vehicle=ai.veh.Pointer;
        if(pass==null||pass.Vehicle!=vehicle||(!ReferenceEquals(target,pass.Target)&&pass.Target.Pointer!=target.Pointer))
        {
            passes[id]=pass=MakePass(ai,target,false);
            Observe(ai,"late-plan",pass);
        }
        return pass;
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
                if (passes.ContainsKey(ai.Pointer)) __0 = false;
                else if(ai.planeState==AIPlane.PlaneAIState.targetingPlane)
                {
                    if(Local(ai.veh) && !WorkshopAiIsolation.Active)__0=false; // FinishAir owns the request.
                    else SelectGuns(__instance,ref __0);
                }
                return;
            }
            var pass = GetPass(ai);
            if (pass == null) return;
            if(pass.Mode!=DiveMode.Strafe){__0=false;return;}
            SelectGuns(__instance,ref __0,ground:true);
            if(!__0)return;
            __0 = pass.Schedule.Allow(Time.time, true, UnityEngine.Random.Range);
        }
        catch (Exception error) { Warning(error); }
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
                try{pass.Run.Guide(ref __0);}
                catch(Exception e){Warning(e);pass.Run.Abort(ref __0);}
                return;
            }
            // Advance even when aim is lost and native Update never requests
            // true. The final burst ends at its deadline, not at next alignment.
            pass.Schedule.Tick(Time.time, UnityEngine.Random.Range);
            if (pass.Schedule.Bombing) return;
            if (pass.Schedule.Finished)
            {
                __0 = ai.RotationParallelToground(__0);
                ExitAndStop(ai, "burst budget");
                return;
            }
            float height = ai.transform.position.y - pass.Target.GetCenterOfUnit().y;
            float threshold = AircraftBurstPolicy.ExitHeight(ai.GetCurrentAttackDiveAngle(), __instance.rotationSpeed);
            if (height >= threshold + 65f) return;
            // Update inlines BOTH original height calculations. Override its
            // final dive rotation and call native ExitDive here, rather than
            // patching GetDiveData or altering a shared angle/speed field.
            var aim = ai.RotationTo(pass.Target.GetCenterOfUnit());
            var level = ai.RotationParallelToground(aim);
            __0 = Quaternion.Lerp(aim, level, AircraftBurstPolicy.LevelBlend(height, threshold));
            if (height < threshold)
            {
                ExitAndStop(ai, "height");
            }
        }
        catch (Exception error) { Warning(error); }
    }
    private static void ExitAndStop(AIPlane ai, string reason)
    {
        Observe(ai, reason);
        var gun = ai.GetPilotGun();
        if (gun != null)
        {
            gun.pressTriggerRequest = false;
            gun.StopFire(); // Also cancels queued stagger shots/audio immediately.
        }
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
            if(passes.TryGetValue(__instance.Pointer,out var pass)&&pass.Mode!=DiveMode.Strafe)return false;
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
