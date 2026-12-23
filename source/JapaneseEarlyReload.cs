using HarmonyLib;

namespace ERRFO;

[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.Reload))]
internal static class JapaneseEarlyReload
{
    private static bool Prefix(TurretWeapon __instance, short __0, InventoryManager __1,
        ref bool __result, out JapaneseEarlyMachineGuns.ReloadScope? __state)
    {
        __state = null;
        return JapaneseEarlyMachineGuns.BeginReload(__instance, __0, __1, ref __result, out __state);
    }
    // A finalizer also restores the real ammo identity when the native call throws.
    private static Exception? Finalizer(TurretWeapon __instance, bool __result,
        JapaneseEarlyMachineGuns.ReloadScope? __state, Exception? __exception)
    {
        JapaneseEarlyMachineGuns.EndReload(__instance, __state, __result, __exception);
        return __exception;
    }
}
