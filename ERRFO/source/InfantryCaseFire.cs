using System;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.EmptyBulletEject))]
internal static class InfantryM1919CaseFire
{
    // EmptyBulletEject also plays legacy bolt/slide animations and attachment
    // fire callbacks. The setting owns only ERRFO machine-gun debris: when
    // disabled leave the entire native flow and other mods' hooks untouched.
    // Suppress the optional native case only for a handled M1919 replacement.
    private static void Prefix(GenericGun __instance, Vector3 __0, out Transform? __state)
    {
        __state = null;
        try
        {
            if (!DebrisSettings.GenerationEnabled ||
                !MountedMachineGunCases.ReplaceInfantryCase(__instance, __0)) return;
            var outlet = __instance.bulletEjectPos;
            if (outlet == null) return;
            __state = outlet;
            __instance.bulletEjectPos = null;
        }
        catch (Exception error)
        {
            Compatibility.Error("Infantry casings", "ejection", error);
        }
    }

    // Per-invocation state preserves nested calls and restores the outlet even
    // when the original method or another patch throws. No config/prefab edit.
    private static void Finalizer(GenericGun __instance, Transform? __state)
    {
        if (__state == null || __instance == null || __instance.bulletEjectPos != null) return;
        // Another patch may have installed a new outlet during the call.
        // Restore our temporary null only; never overwrite that new value.
        __instance.bulletEjectPos = __state;
    }
}
