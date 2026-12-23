using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class M4DirectExit
{
    [ThreadStatic] internal static Soldier? Unit;
    internal static IEnumerator Run(Il2CppSystem.Collections.IEnumerator native,Soldier unit)
    {
        // Retain native exit placement, camera, controller and crew cleanup.
        // Suppress only the borrowed Scott seat's animated exit clip and wait.
        while(true)
        {
            bool next;var old=Unit;Unit=unit;
            try{next=native.MoveNext();}
            finally{Unit=old;}
            if(!next)yield break;
            yield return native.Current;
        }
    }
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.GetOffVehicleAnimation))]
internal static class M4DirectExitRoutine
{
    private static void Postfix(Soldier __instance,Transform __0,Vehicle __1,ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if(__result==null||!Compatibility.HasHook(nameof(M4DirectExitClip)))return;
        try
        {
            if(M4RoofGun.PrepareDirectExit(__instance,__0,__1))__result=M4DirectExit.Run(__result,__instance).WrapToIl2Cpp();
        }
        catch(Exception e){Compatibility.Error("M4 direct exit","native exit routine",e);}
    }
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.ForceAnimatorStateNow))]
internal static class M4DirectExitClip
{
    private static bool Prefix(Soldier __instance,string __0,ref float __result)
    {
        if(M4DirectExit.Unit?.Pointer!=__instance.Pointer||__0!="OnExitSeatOld")return true;
        __instance.m_Animator?.ResetTrigger("Exit");
        __result=.05f; // Native exit subtracts .05s before waiting.
        return false;
    }
}
