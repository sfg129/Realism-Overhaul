using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using NativeIterator = Il2CppSystem.Collections.IEnumerator;

namespace ERRFO;

// Native SwitchAnimAsyncCR yields a boxed bool instead of waiting for its
// separately started asset request. Cold loads can return length -1, completing
// a toolbox repair before its animation arrives. Restrict this fix to repairs.
[HarmonyPatch(typeof(OverrideControllerManager), nameof(OverrideControllerManager.SwitchAnimAsyncCR))]
internal static class RepairAnimationLoad
{
    internal static bool Matches(string name) => name is "Repair_Vehicle1" or "Repair_Vehicle1_Pistol";
    private static bool Prefix(AnimatorOverrideController __0, string __1, string __2,
        Il2CppSystem.Action<float> __3, ref NativeIterator __result)
    {
        if (!Matches(__2)) return true;
        __result = Run(__0, __1, __2, __3).WrapToIl2Cpp();
        return false;
    }

    internal static IEnumerator Run(AnimatorOverrideController controller, string slot, string name,
        Il2CppSystem.Action<float>? complete)
    {
        UnityEngine.Object? asset = null;
        NativeIterator? load = null;
        Exception? failure = null;
        try
        {
            if (controller != null)
                load = ItemsDatabase.LoadAsync(name, "er2animations", false,
                    DelegateSupport.ConvertDelegate<Il2CppSystem.Action<UnityEngine.Object>>(
                        (Action<UnityEngine.Object>)(value => asset = value)), null!);
        }
        catch (Exception e) { failure = e; }
        if (load != null)
        {
            try
            {
                while (true)
                {
                    bool more; object? current;
                    try { more = load.MoveNext(); current = more ? load.Current : null; }
                    catch (Exception e) { failure = e; break; }
                    if (!more) break;
                    yield return current;
                }
            }
            finally { load.TryCast<Il2CppSystem.IDisposable>()?.Dispose(); }
        }
        float length = 0;
        try
        {
            var clip = asset?.TryCast<OverrideControllerAnimationLink>()?.animation;
            if (failure == null && controller != null && clip != null && float.IsFinite(clip.length) && clip.length > 0)
            {
                OverrideControllerManager.OverrideAnimationInController(controller, slot, clip);
                length = clip.length;
            }
            else failure ??= new InvalidDataException("Repair animation or controller unavailable");
        }
        catch (Exception e) { failure = e; }
        if (failure != null) Compatibility.Error("RepairAnimation", name, failure);
        complete?.Invoke(length);
    }
}

// A genuinely missing resource must not turn a failed animation into a free,
// instant repair. Normal duration, native completion and toolbox use stay native.
[HarmonyPatch(typeof(Soldier), nameof(Soldier.PlayRepairAnimationTPS))]
internal static class RepairAnimationCompletion
{
    private static void Prefix(Soldier __instance, ref Il2CppSystem.Action<float> __0, ref Il2CppSystem.Action __1)
    {
        var lengthCallback = __0;
        var doneCallback = __1;
        var request = GroundRepairReturn.Current;
        GroundRepairReturn.Started(request);
        var facing = new RepairFacing.Session(__instance,__instance.IsAI() && !RepairFacing.PlayerControls(__instance));
        bool finished = false;
        bool valid = false;
        __0 = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<float>>((Action<float>)(length =>
        {
            if(finished)return;
            valid = facing.Lifetime.Begin(Time.time,length);
            if (!valid) return;
            var previous = RepairFacing.DuringRepair;
            RepairFacing.DuringRepair = facing;
            try { lengthCallback?.Invoke(length); }
            finally { RepairFacing.DuringRepair = previous; }
        }))!;
        __1 = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>((Action)(() =>
        {
            if (!valid || finished) return;
            finished = true;
            facing.Lifetime.Complete();
            doneCallback?.Invoke();
            GroundRepairReturn.Completed(request);
        }))!;
    }
}

[HarmonyPatch(typeof(Soldier), nameof(Soldier.ForceTurnToward))]
internal static class RepairFacing
{
    internal sealed class Session
    {
        internal readonly Soldier Unit;
        internal readonly RepairFacingLifetime Lifetime;
        internal Session(Soldier unit,bool ai){Unit=unit;Lifetime=new(ai);}
    }
    [ThreadStatic] internal static Session? DuringRepair;

    internal static bool PlayerControls(Soldier soldier) =>
        PlayerController.currentController?.ControlledCharacter?.Pointer == soldier.Pointer;

    private static void Postfix(Soldier __instance, ref NativeIterator __result)
    {
        if(__result==null)return;
        var session=DuringRepair;
        if(session?.Unit.Pointer==__instance.Pointer)
            __result=WhileRepairing(__instance,__result,session).WrapToIl2Cpp();
        else if(PlayerControls(__instance))
{}    }

    private static IEnumerator WhileRepairing(Soldier soldier,NativeIterator original,Session session)
    {
        try
        {
            while(true)
            {
                bool alive=soldier!=null&&soldier.IsAlive;
                string? reason=session.Lifetime.StopReason(Time.time,alive,
                    alive&&(soldier!.IsOnVehicle()||soldier.IsEnteringOnVehicle()||soldier.IsExitingFromVehicle()),
                    alive&&soldier!.IsAI(),alive&&PlayerControls(soldier!));
                if(reason!=null)
                {
                    yield break;
                }
                if(!original.MoveNext())break;
                yield return original.Current;
            }
        }
        finally
        {
            original.TryCast<Il2CppSystem.IDisposable>()?.Dispose();
        }
    }
}
