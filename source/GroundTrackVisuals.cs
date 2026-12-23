using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Write the stored RPM as well: native IL2CPP callers can inline GetWheelsRPM.
[HarmonyPatch(typeof(VehicleTank),nameof(VehicleTank.RefreshWheelsRPM))]
internal static class GroundTrackStoredRpm
{
    private static void Postfix(VehicleTank __instance)
    {
        var state=GroundMotion.Find(__instance);
        if(state==null)return;
        if(state.Left?.Broken==true)__instance.leftRPM=0;
        if(state.Right?.Broken==true)__instance.rightRPM=0;
    }
}

// Preserve native suspension positioning; freeze only wheel spin.
[HarmonyPatch(typeof(WheelColliderUpdater),nameof(WheelColliderUpdater.UpdateWheelRotation))]
internal static class GroundTrackWheelSpin
{
    private static void Prefix(WheelColliderUpdater __instance)
    {
        var state=GroundMotion.FindVehicle(__instance.vehicle);
        if(state is not {Tank:true})return;
        bool broken=(__instance.side==WheelColliderSide.Left?state.Left:state.Right)?.Broken==true;
        var key=__instance.Pointer;
        if(!broken){state.FrozenWheelAngles.Remove(key);return;}
        if(!state.FrozenWheelAngles.TryGetValue(key,out var angle))
            state.FrozenWheelAngles[key]=angle=__instance.wheel_rot;
        __instance.wheel_rot=angle;
    }
}

// Some visual-only wheels use chassis speed instead of either track's RPM.
// Lists and transforms already belong to the native updater; no scene search.
[HarmonyPatch(typeof(SimpleWheelUpdater),nameof(SimpleWheelUpdater.FixedUpdate))]
internal static class GroundTrackSimpleWheelSpin
{
    private static void Prefix(SimpleWheelUpdater __instance)=>Apply(__instance,false);
    private static void Postfix(SimpleWheelUpdater __instance)=>Apply(__instance,true);
    private static void Apply(SimpleWheelUpdater updater,bool restore)
    {
        var state=GroundMotion.FindVehicle(updater.vehicle);
        if(state is not {Tank:true})return;
        if(!state.BrokenTrack){if(state.FrozenSimpleWheels.Count!=0)state.FrozenSimpleWheels.Clear();return;}
        if(updater.wheelsTransform_syncOnlyRot is not {} wheels)return;
        foreach(var wheel in wheels)
        {
            if(wheel==null)continue;
            var key=wheel.Pointer;
            if(restore)
            {if(state.FrozenSimpleWheels.TryGetValue(key,out var rotation)&&!PhysicsValueMath.ExactRotation(wheel.localRotation,rotation))wheel.localRotation=rotation;continue;}
            float x=state.Chassis.InverseTransformPoint(wheel.position).x;
            bool left=Math.Abs(x-state.LeftTrackCenter.x)<=Math.Abs(x-state.RightTrackCenter.x);
            if((left?state.Left:state.Right)?.Broken!=true){state.FrozenSimpleWheels.Remove(key);continue;}
            state.FrozenSimpleWheels[key]=wheel.localRotation;
        }
    }
}
