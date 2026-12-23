using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class GroundWheelRoles
{
    // Steering comes from the actual wheel updater, not left/right array order.
    // Native ER2 supplies every wheel with torque. These rear-drive chassis
    // need a separate role assignment; preserve total undamaged drive torque.
    private static readonly string[] RearDrive = { "BA20", "BA10", "BA11", "TYPE93ARMOUREDCAR",
        "BEDFORDMW", "FIAT626", "TYPE94TRUCK", "OPELBLITZ", "CITROEN23R", "ZISTRUCK", "KUBELWAGEN",
        "VOLKSWAGENBEETLE", "HORCH853", "VICKERSCROSSLEY", "SKHTZ1530", "FRENCHTRAKTOR" };
    internal static void Prepare(GroundMotion.State state)
    {
        var name=GroundWeaponPolicy.Normalize(state.Vehicle.name_id);
        bool rear=RearDrive.Any(n=>name.StartsWith(n,StringComparison.Ordinal))||name=="BM13";
        foreach(var row in state.Wheels)
        {
            var updater=row.Collider.GetComponent<WheelColliderUpdater>();
            row.SteerAngle=updater?.steer_angle??0;
            row.Steering=Math.Abs(row.SteerAngle)>.001f;
            row.Driven=state.Left!=null?(row.Tire==null||state.PoweredFront):(!rear||!row.Steering);
        }
        int driven=state.Wheels.Count(w=>w.Driven&&w.NativeSupport);
        state.DriveDistribution=driven==0?1:(float)state.Wheels.Count(w=>w.NativeSupport)/driven;
        state.RefreshWheelFactors();
    }
    private struct Side
    {
        internal int Total,Destroyed,Wheels;
    }

    internal static (float Overall, float Left, float Right, float Imbalance) Factors(GroundMotion.State state, bool steering)
    {
        bool halftrack = state.Left != null;
        Side left = default,right = default;
        foreach (var row in state.Wheels)
        {
            bool hasRole = steering ? row.Steering : row.Driven;
            if (hasRole)
            {
                if (row.Side == 0) left.Wheels++;
                else right.Wheels++;
            }
            if (row.Tire == null || !halftrack && !hasRole) continue;
            if (row.Tires.Count == 0) Count(row.Tire);
            else foreach (var tire in row.Tires) Count(tire);
        }
        float overall = GroundMotionPolicy.TireMobility(left.Destroyed + right.Destroyed, left.Total + right.Total, halftrack, steering);
        float leftBalance = GroundMotionPolicy.TireSideBalance(left.Destroyed, left.Total, halftrack, steering);
        float rightBalance = GroundMotionPolicy.TireSideBalance(right.Destroyed, right.Total, halftrack, steering);
        var (leftFactor, rightFactor) = GroundMotionPolicy.DistributeWheelMobility(overall, leftBalance, rightBalance, left.Wheels, right.Wheels);
        return (overall, leftFactor, rightFactor, leftBalance - rightBalance);

        void Count(GroundPartHealth tire)
        {
            ref Side side = ref (tire.Side == 0 ? ref left : ref right);
            side.Total++;
            if (tire.Broken) side.Destroyed++;
        }
    }
    internal static GroundMotion.Wheel? FindWheel(GroundMotion.State state,WheelCollider? wheel)
    {
        if(wheel==null)return null;
        foreach(var row in state.Wheels)if(row.Collider.Pointer==wheel.Pointer)return row;
        return null;
    }
    internal static float Steer(GroundMotion.State state,GroundMotion.Wheel row,float command)
        =>GroundMotionPolicy.WheelSteer(command,row.SteerAngle,row.SteeringFactor,state.WheelPull);

}

// The updater can run before or after vehicle physics. Scale its input for
// this call only, so it cannot overwrite the damaged steering result or
// compound the multiplier each frame. The far-LOD path scales its own input.
[HarmonyPatch(typeof(WheelColliderUpdater),nameof(WheelColliderUpdater.TickFull))]
internal static class GroundWheelSteeringPatch
{
    internal readonly record struct Step(float Original,GroundMotion.State? Motion,IntPtr Owner,long Revision);
    private static void Prefix(WheelColliderUpdater __instance,out Step __state)
    {
        __state=new(float.NaN,null,IntPtr.Zero,GroundMotion.RegistryRevision);
        var vehicle=__instance.vehicleWW;
        var state=GroundMotion.Find(vehicle);
        __state=new(float.NaN,state,vehicle?.Pointer??IntPtr.Zero,GroundMotion.RegistryRevision);
        if(state==null||state.SteeringFactor>=1)return;
        var row=GroundWheelRoles.FindWheel(state,__instance.wheel);
        if(row==null||row.SteeringFactor>=1)return;
        float original=__instance.steer_angle;__state=__state with{Original=original};
        __instance.steer_angle=original*row.SteeringFactor;
    }
    private static Exception? Finalizer(WheelColliderUpdater __instance,Step __state,Exception? __exception)
    {
        if(float.IsFinite(__state.Original))__instance.steer_angle=__state.Original;
        try
        {
            var vehicle=__instance.vehicleWW;
            if(GroundLookupPolicy.SkipUnmanagedWheel(__state.Revision,GroundMotion.RegistryRevision,__state.Owner,vehicle?.Pointer??IntPtr.Zero,__state.Motion?.ManagedNative==true))
            {return __exception;}
            var state=GroundMotion.Find(vehicle);
            if(state is {ManagedNative:true}&&GroundManagedDrive.OwnsPhysics(state))
            {
                var wheel=__instance.wheel;if(wheel==null)return __exception;var pointer=wheel.Pointer;
                // Native TickFull obtains steering from GetMovingDir after other
                // Update callbacks. Finish with this physics step's accepted input.
                foreach(var row in state.Wheels)if(row.Collider.Pointer==pointer)
                {if(row.Steering)row.Collider.steerAngle=GroundWheelRoles.Steer(state,row,state.ManagedCommand.x);break;}
            }
        }
        catch(Exception error){Compatibility.Error("GroundMotion","wheel-steering-finalize",error);}
        return __exception;
    }
}

