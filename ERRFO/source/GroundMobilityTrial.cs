using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class GroundMobilityTrial
{
    internal sealed record Entry(VehicleWithWheels Vehicle,float Speed,float? Response,float? AppliedResponse,float? Reverse);
    private static readonly Dictionary<IntPtr,Entry> entries=new();
    private static bool enabled;
    internal readonly record struct WaterState(bool Active,float Speed,float? Response,float? Torque=null);
    internal static void Initialize()
    {
        foreach(var hook in new[]{nameof(GroundMobilityTrialStart),nameof(GroundMobilityTrialTurn),nameof(GroundMobilityTrialReverse),nameof(GroundMobilityTrialSimpleReverse)})
            if(!Compatibility.HasHook(hook))throw new InvalidOperationException("Missing mobility trial hook: "+hook);
        enabled=true;
    }
    internal static Entry? Find(Vehicle? vehicle)=>vehicle!=null&&entries.TryGetValue(vehicle.Pointer,out var e)?e:null;
    internal static void Forget(IntPtr pointer)=>entries.Remove(pointer);
    internal static void Apply(Vehicle vehicle)
    {
        if(!enabled||entries.ContainsKey(vehicle.Pointer))return;
        if(vehicle.TryCast<LandingCraft>()!=null)return;
        var spec=GroundMobilityTrialPolicy.For(vehicle.name_id??"");if(spec==null)return;
        VehicleWithWheels? tank=null;Entry? before=null;
        try
        {
            tank=vehicle.TryCast<VehicleWithWheels>();
            if(tank==null||tank.rb==null)throw new InvalidOperationException("Ground chassis/body missing");
            if(tank.floatingObject!=null&&(!Compatibility.HasHook(nameof(GroundMobilityWaterWheels))||!Compatibility.HasHook(nameof(GroundMobilityWaterTank))))
                throw new InvalidOperationException("Amphibious land/water isolation hooks missing");
            before=new(tank,tank.maxKmhSpeed,spec.Response.HasValue?tank.accelerationSpeed:null,spec.Response,spec.Reverse);
            if(!float.IsFinite(before.Speed)||before.Speed<=0||!float.IsFinite(spec.Speed)||spec.Speed<=0)
                throw new InvalidOperationException("Invalid speed values");
            if(spec.Reverse is {} backwards&&(!float.IsFinite(backwards)||backwards<=0))
                throw new InvalidOperationException("Invalid reverse speed");
            if(spec.Response is {} response && (!float.IsFinite(response)||response<=0
                ||before.Response is not {} originalResponse||!float.IsFinite(originalResponse)||originalResponse<=0))
                throw new InvalidOperationException("Invalid acceleration values");
            tank.maxKmhSpeed=spec.Speed;
            if(spec.Response is {} requestedResponse)tank.accelerationSpeed=requestedResponse;
            entries.Add(tank.Pointer,before);
            Compatibility.Report("GroundMobilityTrial",vehicle.name_id??"","APPLIED",$"user table speed={before.Speed}->{spec.Speed}km/h;reverse={ReverseLimit(tank)}km/h;response="+(before.Response.HasValue?$"{before.Response}->{spec.Response}":"retained")+";native power,turn curve and water settings retained");
        }
        catch(Exception error)
        {
            if(tank!=null&&before!=null){tank.maxKmhSpeed=before.Speed;if(before.Response is {} response)tank.accelerationSpeed=response;}
            entries.Remove(vehicle.Pointer);Compatibility.Error("GroundMobilityTrial",vehicle.name_id??"",error);
        }
    }
    internal static void Clear()
    {
        enabled=false;
        foreach(var e in entries.Values)try{if(e.Vehicle!=null){e.Vehicle.maxKmhSpeed=e.Speed;
            if(e.Response is {} response && e.Vehicle.accelerationSpeed==e.AppliedResponse)e.Vehicle.accelerationSpeed=response;}}catch{}
        entries.Clear();
    }
    internal static void Reverse(VehicleWithWheels? vehicle,bool reverse,out float saved)
    {
        saved=float.NaN;
        if(!reverse||Find(vehicle)is not {} e||OnWater(vehicle!))return;
        // Native near and simple controllers both divide this field by three
        // for reverse; restore it after the call rather than patching a shared getter.
        saved=vehicle!.maxKmhSpeed;vehicle.maxKmhSpeed=(e.Reverse??e.Speed/3)*3;
    }
    internal static float ReverseLimit(VehicleWithWheels vehicle)
        =>Find(vehicle)is {} e?e.Reverse??e.Speed/3:vehicle.maxKmhSpeed/3;
    private static bool OnWater(VehicleWithWheels vehicle)
        =>vehicle.floatingObject is {} water&&(water.OnWater||water.IsEnteringWater());
    internal static void BeginWater(VehicleWithWheels vehicle,out WaterState state)
    {
        state=default;
        if(Find(vehicle)is not {} e||!OnWater(vehicle))return;
        bool acceleration=GroundAccelerationTrial.WaterOriginal(vehicle,out float torque,out float response);
        state=new(true,vehicle.maxKmhSpeed,e.Response.HasValue||acceleration?vehicle.accelerationSpeed:null,acceleration?vehicle.maxMotorTorque:null);
        vehicle.maxKmhSpeed=e.Speed;
        if(acceleration){vehicle.maxMotorTorque=torque;vehicle.accelerationSpeed=response;}
        else if(e.Response is {} nativeResponse)vehicle.accelerationSpeed=nativeResponse;
    }
    internal static void EndWater(VehicleWithWheels vehicle,WaterState state)
    {
        if(!state.Active)return;
        vehicle.maxKmhSpeed=state.Speed;
        if(state.Response is {} response)vehicle.accelerationSpeed=response;
        if(state.Torque is {} torque)vehicle.maxMotorTorque=torque;
    }
}

// The native floating controller has its own propulsion. Restore the original
// ground values around its shoreline/wheel branches too, including nested calls.
[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.FixedUpdate))]
internal static class GroundMobilityWaterWheels
{
    [HarmonyPriority(Priority.First+100)]
    private static void Prefix(VehicleWithWheels __instance,out GroundMobilityTrial.WaterState __state)
        =>GroundMobilityTrial.BeginWater(__instance,out __state);
    [HarmonyPriority(Priority.Last-100)]
    private static Exception? Finalizer(VehicleWithWheels __instance,GroundMobilityTrial.WaterState __state,Exception? __exception)
    {GroundMobilityTrial.EndWater(__instance,__state);return __exception;}
}
[HarmonyPatch(typeof(VehicleTank),nameof(VehicleTank.FixedUpdate))]
internal static class GroundMobilityWaterTank
{
    [HarmonyPriority(Priority.First+100)]
    private static void Prefix(VehicleTank __instance,out GroundMobilityTrial.WaterState __state)
        =>GroundMobilityTrial.BeginWater(__instance,out __state);
    [HarmonyPriority(Priority.Last-100)]
    private static Exception? Finalizer(VehicleTank __instance,GroundMobilityTrial.WaterState __state,Exception? __exception)
    {GroundMobilityTrial.EndWater(__instance,__state);return __exception;}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class GroundMobilityTrialStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)=>GroundMobilityTrial.Apply(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundMobilityTrialDestroy
{private static void Prefix(Vehicle __instance)=>GroundMobilityTrial.Forget(__instance.Pointer);}

[HarmonyPatch(typeof(VehicleTank),nameof(VehicleTank.FixedUpdate))]
internal static class GroundMobilityTrialTurn
{
    // GroundMotion has already disabled native rotation for a broken track.
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(VehicleTank __instance,out float __state)
    {
        __state=float.NaN;
        if(GroundMobilityTrial.Find(__instance)is not {} e||__instance.rotationSpeed==0)return;
        float speed=__instance.GetCurrentEngineSpeedKmh();
        if(!float.IsFinite(speed))return;
        __state=__instance.rotationSpeed;
        __instance.rotationSpeed=__state*GroundMobilityTrialPolicy.TurnFactor(speed,e.Speed,__instance.maxKmhSpeed);
    }
    [HarmonyPriority(Priority.First)]
    private static Exception? Finalizer(VehicleTank __instance,float __state,Exception? __exception)
    {if(float.IsFinite(__state))__instance.rotationSpeed=__state;return __exception;}
}
[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.FixedUpdate))]
internal static class GroundMobilityTrialReverse
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(VehicleWithWheels __instance,out float __state)
        =>GroundMobilityTrial.Reverse(__instance,__instance.movingDir.y<0,out __state);
    [HarmonyPriority(Priority.Last)]
    private static Exception? Finalizer(VehicleWithWheels __instance,float __state,Exception? __exception)
    {if(float.IsFinite(__state))__instance.maxKmhSpeed=__state;return __exception;}
}
[HarmonyPatch(typeof(VehicleSimpleDrive),nameof(VehicleSimpleDrive.Tick))]
internal static class GroundMobilityTrialSimpleReverse
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(VehicleSimpleDrive __instance,float __0,out float __state)
        =>GroundMobilityTrial.Reverse(__instance.veh,__0<0,out __state);
    [HarmonyPriority(Priority.Last)]
    private static Exception? Finalizer(VehicleSimpleDrive __instance,float __state,Exception? __exception)
    {if(float.IsFinite(__state)&&__instance.veh!=null)__instance.veh.maxKmhSpeed=__state;return __exception;}
}
