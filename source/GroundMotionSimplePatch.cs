using HarmonyLib;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(VehicleSimpleDrive), nameof(VehicleSimpleDrive.Tick))]
internal static class GroundMotionSimplePatch
{
    private static void Prefix(VehicleSimpleDrive __instance, ref float __0, ref float __1, ref float __2, out float __state)
    {
        __state=float.NaN;
        var vehicle = __instance.veh; var state = GroundMotion.Find(vehicle);
        if (state == null) return;
        using var queries=GroundDriver.Query(state);
        GroundDriver.Observe(state);
        state.TrackReaction.Physics(Time.time,Time.fixedTime);
        bool player=GroundMotion.PlayerDriving(state);
        bool powered = vehicle.engineStarted && (short)vehicle.engineLife > 0 && (short)vehicle.fueltankLife > 0 && (short)vehicle.life_total > 0 && state.Engine.Requested;
        if(state.DeathInputActive&&!GroundDriver.HasLiveControl(state)){__0=state.DeathInput.y;__1=state.DeathInput.x;__2=0;}
        __0*=state.DriveFactor;
        __1=Math.Clamp(__1*state.SteeringFactor+state.WheelPull,-1,1);
        if (!powered || (player?state.PlayerThrottleCut:state.AiThrottleBlocked) || !GroundDriver.HasControl(state))
        {
            __0 = 0; __1 = 0;
            if(!player&&(state.TiresImmobilizeAi||state.SingleBrokenTrack&&GroundCombatAI.Kind(state.Vehicle)=="tracked"))__2=1;
            /* Other chassis keep native coast/parking brake. */
        }
        else if(!player&&GroundDamagedAim.Command(state,out var pivot))
        {
            __0=.5f*pivot.x*(state.Left?.Broken==true?-1:1);
            __1=pivot.x*GroundMotionPolicy.DamagedTrackYawLimitScale;
            __2=0;
        }
        else if (state.BrokenTrack)
        {
            // The far-LOD path has no wheel contact solver. Approximate the same
            // damaged-side yaw; return to wheel physics when approaching it.
            bool left = state.Left?.Broken == true,right = state.Right?.Broken == true;
            if (left && right) { __0 = 0; __1 = 0; __2 = 1; }
            else
            {
                __0*=.5f;
                __1=(left?-Math.Sign(__0):Math.Sign(__0))*GroundMotionPolicy.DamagedTrackYawLimitScale;
            }
        }
        if(state.SingleBrokenTrack)
        {
            // The input already contains the single-track 0.5 scale. Lease twice
            // the near-physics limit so native throttle*maxSpeed reaches that
            // same limit, instead of halving it a second time.
            float original=vehicle.maxKmhSpeed;
            float limited=GroundMotionPolicy.SimpleTrackSpeedKmh(original,state.TrackSpacing,state.NativeRotationSpeed);
            if(float.IsFinite(limited)&&limited<original)
            {__state=original;vehicle.maxKmhSpeed=limited;}
        }
    }
    // Nest between the existing reverse-limit and acceleration-target leases.
    [HarmonyPriority(Priority.Normal)]
    private static Exception? Finalizer(VehicleSimpleDrive __instance,float __state,Exception? __exception)
    {if(float.IsFinite(__state)&&__instance.veh!=null)__instance.veh.maxKmhSpeed=__state;return __exception;}
}
