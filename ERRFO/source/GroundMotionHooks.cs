using HarmonyLib;
using System.Reflection;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class GroundMotionStartPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance) => GroundMotion.Register(__instance);
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class GroundMotionDestroyPatch
{ private static void Prefix(Vehicle __instance) => GroundMotion.Forget(__instance.Pointer); }

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.RegisterDamageablePart))]
internal static class GroundMotionRegisterPartPatch
{
    private static void Postfix(Vehicle __instance, VehicleDamagablePart __0)
    {
        var state = GroundMotion.FindVehicle(__instance);
        if (state == null) return;
        try { state.AddPart(__0); state.SyncPool(); }
        catch (Exception error) { GroundMotion.Fail(state, error); }
    }
}

[HarmonyPatch(typeof(VehicleWithWheels), nameof(VehicleWithWheels.FixedUpdate))]
internal static class GroundMotionPhysicsPatch
{
    private static bool Prefix(VehicleWithWheels __instance,out GroundMotion.State? __state)
    {
        var shared = GroundMotionTankRotationPatch.TakeDriverSnapshot(__instance);
        var state = __state = shared ?? GroundMotion.Find(__instance);
        if (state == null) return true;
        using var queries=GroundDriver.Query(state);
        try { GroundDriver.Observe(state);state.Observe();state.TrackReaction.Physics(Time.time,Time.fixedTime);return !GroundManagedDrive.Prepare(state); }
        catch (Exception error) { GroundMotion.Fail(state, error);return true; }
        finally { if(shared!=null)GroundDriver.Invalidate(shared); }
    }
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VehicleWithWheels __instance,GroundMotion.State? __state)
    {
        var state=__state;if(state==null||state.Failed||__instance==null||state.Seed!=__instance.randomSeed)return;
        if(state.Tank)GroundDriver.Invalidate(state);
        using var queries=GroundDriver.Query(state);
        if(!state.Tank)
        {
            GroundMotion.AfterPhysics(__instance,state);
            if(!state.Failed)try{GroundManagedDrive.AfterWheeled(state);}catch(Exception e){GroundMotion.Fail(state,e);}
        }
        if(!state.Failed)GroundDriver.Remember(state);
    }
}

[HarmonyPatch(typeof(VehicleTank), nameof(VehicleTank.FixedUpdate))]
internal static class GroundMotionTankRotationPatch
{
    [ThreadStatic] private static GroundMotion.State? pendingDriverSnapshot;
    private static bool shareDriverSnapshot;
    internal readonly record struct Step(GroundMotion.State? Motion,float Rotation,
        GroundMotion.State? Previous,GroundDriver.QueryScope? SharedQueries);

    internal static void VerifyDriverSnapshotHandoff()
    {
        // This body starts with a direct call to VehicleWithWheels.FixedUpdate.
        // A different entry sequence must continue to take independent snapshots.
        string path=Path.Combine(BepInEx.Paths.GameRootPath,"GameAssembly.dll");
        shareDriverSnapshot=NativeEntryContract.TankCallsWheelFirst(path);
        Plugin.Logger.LogInfo($"GROUND MOTION: tank driver snapshot handoff={shareDriverSnapshot}");
    }

    internal static GroundMotion.State? TakeDriverSnapshot(VehicleWithWheels chassis)
    {
        var state=pendingDriverSnapshot;
        if(state==null||state.Vehicle.Pointer!=chassis.Pointer)return null;
        pendingDriverSnapshot=null;
        if(state.Failed)return null;
        return state;
    }


    private static void Prefix(VehicleTank __instance, out Step __state)
    {
        var state = GroundMotion.Find(__instance);
        __state = new(state,float.NaN,null,null);
        if (state == null) return;
        var queries=GroundDriver.Query(state);
        try
        {
            GroundDriver.Observe(state);
            if(!state.BrokenTrack&&!state.DeathInputActive)return;
            if(!GroundManagedDrive.ShouldOwn(state))return;
            float rotation=__instance.rotationSpeed;
            __state=__state with{Rotation=rotation};state.NativeRotationSpeed=rotation; __instance.rotationSpeed = 0;
        }
        catch(Exception error){GroundMotion.Fail(state,error);}
        finally
        {
            if(shareDriverSnapshot&&!state.Failed)
            {
                __state=__state with{Previous=pendingDriverSnapshot,SharedQueries=queries};
                pendingDriverSnapshot=state;
            }
            else queries.Dispose();
        }
    }
    private static Exception? Finalizer(VehicleTank __instance, Step __state, Exception? __exception)
    {
        if(__state.SharedQueries is {} queries)
        {
            pendingDriverSnapshot=__state.Previous;
            queries.Dispose();
        }
        if(float.IsFinite(__state.Rotation))__instance.rotationSpeed=__state.Rotation;
        return __exception;
    }
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VehicleTank __instance,Step __state)
    {
        var state=__state.Motion;if(state==null||state.Failed||__instance==null||state.Seed!=__instance.randomSeed)return;
        if(__state.SharedQueries.HasValue)GroundDriver.Invalidate(state);
        using var queries=GroundDriver.Query(state);
        GroundMotion.AfterPhysics(__instance,state);
        if(state.Failed)return;
        try
        {
            GroundManagedDrive.AfterTank(__instance,float.IsFinite(__state.Rotation)?__state.Rotation:__instance.rotationSpeed,state);
            if(state.ManagedNative&&!state.Failed)__instance.RefreshWheelsRPM();
        }
        catch(Exception error){GroundMotion.Fail(state,error);}
    }
}

[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.Move))]
internal static class GroundMotionInputPatch
{
    private static void Prefix(VehicleWithWheels __instance,ref Vector2 __0)
    {
        var state=GroundMotion.Find(__instance);if(state==null)return;
        using var queries=GroundDriver.Query(state);
        GroundMotion.FilterInput(__instance,ref __0,true,state);
    }
}

// A separate typed entry removes Harmony's per-call MethodBase construction.
// Both targets still receive exactly the previous driverCommand value.
[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.SetMoveDir))]
internal static class GroundMotionSetDirectionPatch
{
    private static bool Prefix(VehicleWithWheels __instance,ref Vector2 __0)
    {
        var state=GroundMotion.Find(__instance);if(state==null)return true;
        using var queries=GroundDriver.Query(state);
        GroundMotion.FilterInput(__instance,ref __0,false,state);
        if(!state.ManagedNative||!GroundManagedDrive.OwnsPhysics(state))return true;
        __instance.movingDir=__0;return false;
    }
}

[HarmonyPatch]
internal static class GroundMotionPlayerInputPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(PlayerController), nameof(PlayerController.Update));
        yield return AccessTools.DeclaredMethod(typeof(PlayerController), nameof(PlayerController.FixedUpdate));
    }
    private static void Prefix(out int __state) { __state = GroundMotion.PlayerInputDepth; GroundMotion.PlayerInputDepth++; }
    private static Exception? Finalizer(int __state, Exception? __exception) { GroundMotion.PlayerInputDepth = __state; return __exception; }
}

[HarmonyPatch(typeof(VehicleWithWheels), nameof(VehicleWithWheels.HoldBrake))]
internal static class GroundMotionHoldBrakePatch
{
    private static void Prefix(VehicleWithWheels __instance)
    {
        if (GroundMotion.PlayerInputDepth <= 0) return;
        var state = GroundMotion.Find(__instance);
        if (state == null || !GroundMotion.PlayerDriving(state)) return;
        state.PlayerHoldBrakeFrame = Time.frameCount;
    }
}

[HarmonyPatch(typeof(VehicleWithWheels), nameof(VehicleWithWheels.BrakeNow))]
internal static class GroundMotionBrakeNowPatch
{
    private static bool Prefix(VehicleWithWheels __instance)
    {
        var state = GroundMotion.Find(__instance);
        if (state == null || state.NativeMenuDisable || Time.timeScale <= 0) return true;
        using var queries=GroundDriver.Query(state);
        try
        {
            if (!GroundMotion.OverrideBrake(state) || !__instance.IsPhysicsEnabled || __instance.drivingSimple
                || __instance.rb == null || __instance.rb.isKinematic
                || !GroundDriver.Owns(state)) return true;
            return GroundMotion.ManualBrake(state);
        }
        catch (Exception error) { GroundMotion.Fail(state, error); return true; }
    }
}

[HarmonyPatch]
internal static class GroundMotionVisualStatePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamageableTrackPart), nameof(VehicleDamageableTrackPart.SetTracksDestroyed));
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamageableWheelPart), nameof(VehicleDamageableWheelPart.SetWheelDestroyed));
    }
    private static bool Prefix(VehicleDamagablePart __instance, ref bool __0)
    {
        var state = GroundMotion.FindVehicle(__instance.rootVeh);
        var vehicle = state?.Vehicle;
        if (state != null && vehicle != null && (short)vehicle.fueltankLife > 0 && state.DamageParts.TryGetValue(__instance.Pointer, out var health)) __0 = health.Broken;
        return !GroundTireRepairs.HandleVisual(__instance,__0);
    }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.StartEngine))]
internal static class GroundMotionEngineStartPatch
{
    private static bool Prefix(MovableVehicle __instance)
    {
        var state = GroundMotion.Find(__instance);
        if (state == null) return true;
        try { state.Observe(); return state.ForceEngineCall || state.Engine.Requested && !state.Engine.ForcedOff; }
        catch (Exception error) { GroundMotion.Fail(state, error); return true; }
    }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.StopEngine))]
internal static class GroundMotionEngineStopPatch
{
    private static bool Prefix(MovableVehicle __instance)
    {
        var state = GroundMotion.Find(__instance);
        if (state == null || state.ForceEngineCall || !__instance.gameObject.activeInHierarchy) return true;
        try
        {
            state.Engine.Observe((short)__instance.engineLife > 0, (short)__instance.fueltankLife > 0, (short)__instance.life_total > 0, Time.time);
            return !state.Engine.Requested || state.Engine.ForcedOff;
        }
        catch (Exception error) { GroundMotion.Fail(state, error); return true; }
    }
}

[HarmonyPatch]
internal static class GroundMotionMenuDisablePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(MovableVehicle), nameof(MovableVehicle.MenuDisable));
        yield return AccessTools.DeclaredMethod(typeof(VehicleWithWheels), nameof(VehicleWithWheels.MenuDisable));
    }
    private static void Prefix(MovableVehicle __instance, out (bool Force, bool Menu) __state)
    {
        var state = GroundMotion.Find(__instance); __state = (state?.ForceEngineCall ?? false, state?.NativeMenuDisable ?? false);
        if (state != null) { state.ForceEngineCall = true; state.NativeMenuDisable = true; }
    }
    private static Exception? Finalizer(MovableVehicle __instance, (bool Force, bool Menu) __state, Exception? __exception)
    { var state = GroundMotion.Find(__instance); if (state != null) { state.ForceEngineCall = __state.Force; state.NativeMenuDisable = __state.Menu; } return __exception; }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.CanStartEngine), MethodType.Getter)]
internal static class GroundMotionCanStartPatch
{
    private static void Postfix(MovableVehicle __instance, ref bool __result)
    {
        var state = GroundMotion.Find(__instance);
        if (state == null) return;
        __result = state.Engine.Requested && !__instance.vehicleDisabled && (short)__instance.life_total > 0 && (short)__instance.engineLife > 0 && (short)__instance.fueltankLife > 0;
    }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.DamageTracks))]
internal static class GroundMotionTrackDamagePatch
{
    // Run after the ammunition-specific 57.5/30/65% damage multiplier.
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(MovableVehicle __instance, short __0, ref bool __result)
    {
        var state = GroundMotion.Find(__instance);
        if (state == null || state.Parts.Count == 0 || !__instance.CanReceiveDamage) return true;
        try { __result = state.Damage(MobilityDamage.Current?.Part, __0); return false; }
        catch (Exception error) { GroundMotion.Fail(state, error); return true; }
    }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.OnRepaired))]
internal static class GroundMotionRepairPatch
{
    private static void Postfix(MovableVehicle __instance)
    {
        var state = GroundMotion.Find(__instance);
        if (state == null) return;
        try { GroundDriver.Invalidate(state);state.RepairAll(); state.Observe(); }
        catch (Exception error) { GroundMotion.Fail(state, error); }
    }
}

[HarmonyPatch(typeof(RepairStation), "Update")]
internal static class GroundStationRepairScope
{
    [ThreadStatic] private static bool active;

    internal static bool Active => active;

    private static void Prefix(RepairStation __instance, out bool __state)
    {
        __state = active;
        active = true;
        RepairGantryMeshes.Apply(__instance);
    }

    private static void Finalizer(bool __state) => active = __state;
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.RepairPart))]
internal static class GroundMotionPartRepairPatch
{
    private static bool Prefix(MovableVehicle __instance, VehicleInternalPart __0, ref int __1)
    {
        if (__0 is not VehicleInternalPart.tracks and not VehicleInternalPart.wheel) return true;
        if (GroundStationRepairScope.Active && __1 > 0)
            __1 = (int)Math.Min((long)__1 * 4, int.MaxValue);
        var state = GroundMotion.Find(__instance);
        if (state == null || state.Parts.Count == 0) return true;
        try
        {
            for (int i = 0; i < state.Parts.Count; i++) state.Parts[i].Repair(__1);
            state.SyncPool(); state.ApplyVisuals();
            return false;
        }
        catch (Exception error) { GroundMotion.Fail(state, error); return true; }
    }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.SetDamageFor))]
internal static class GroundMotionSetDamagePatch
{
    private static void Postfix(MovableVehicle __instance, VehicleInternalPart __0, short __1)
    {
        if (__0 is not VehicleInternalPart.tracks and not VehicleInternalPart.wheel) return;
        var state = GroundMotion.Find(__instance);
        if (state == null || state.Parts.Count == 0) return;
        try
        {
            double fraction = Math.Clamp((double)__1 / Math.Max(1, (int)__instance.MaxInternalPartLife), 0, 1);
            foreach (var part in state.Parts) part.Life = fraction * part.Maximum;
            state.SyncPool(); state.ApplyVisuals();
        }
        catch (Exception error) { GroundMotion.Fail(state, error); }
    }
}

[HarmonyPatch]
internal static class GroundMotionAiUnstuckPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string name in new[] { "TryUnstuck", "ExecuteUnstuckTeleport", "VehicleStuckCheck", "TankStuckCheck" })
            if (AccessTools.DeclaredMethod(typeof(AIVehicle), name) is { } method && method.ReturnType == typeof(void)) yield return method;
    }
    private static bool Prefix(AIVehicle __instance)
    {
        var state=GroundMotion.FindVehicle(__instance.veh);
        if(state==null||!state.AiMobilityLost)return true;
        __instance.placingInUnstuck=false;
        return false;
    }
}

[HarmonyPatch(typeof(AIVehicle), nameof(AIVehicle.TrySlideToNode))]
internal static class GroundMotionAiSlidePatch
{
    private static bool Prefix(AIVehicle __instance, ref bool __result)
    {
        var state=GroundMotion.FindVehicle(__instance.veh);
        if(state==null||!state.AiMobilityLost)return true;
        __result = false; return false;
    }
}

// The native track texture scroll reads GetWheelsRPM(Left/Right), even after
// SetTracksDestroyed has changed the mesh blendshape. Stop only that side's
// visual feed; keep the intact side and wheel contact solver untouched.
[HarmonyPatch(typeof(MovableVehicle),nameof(MovableVehicle.GetWheelsRPM))]
internal static class GroundBrokenTrackRpmPatch
{
    private static void Postfix(MovableVehicle __instance,WheelColliderSide __0,ref float __result)
    {
        var state=GroundMotion.Find(__instance);
        if(state==null)return;
        if((__0==WheelColliderSide.Left?state.Left:state.Right)?.Broken==true)__result=0;
    }
}

// The original AI Update uses this virtual query to choose repairing versus
// retreating when no mechanic/tools are available. Do not falsify tracksLife,
// engine status, ownership or the physical ability to move.
[HarmonyPatch(typeof(MovableVehicle),nameof(MovableVehicle.CanBeRepaired))]
internal static class GroundIndependentRepairPatch
{
    private static void Postfix(MovableVehicle __instance,ref bool __result)
    {
        if(__result)return;
        var motion=GroundMotion.Find(__instance);
        if(motion==null)return;
        bool automatic=GroundRepairAI.AiContext?.Vehicle.Pointer==__instance.Pointer;
        bool needsRepair=automatic
            ?motion.BrokenTrack||motion.TiresImmobilizeAi&&!GroundMotion.PlayerDriving(motion)
            :motion.AnyBroken;
        if(needsRepair&&__instance.IsActive())__result=true;
    }
}
