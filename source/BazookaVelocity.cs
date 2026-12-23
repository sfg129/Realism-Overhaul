using HarmonyLib;

namespace ERRFO;

internal static class InfantryMuzzleVelocity
{
    internal static void Apply(ItemObject? item)
    {
        if (item == null) return;
        int speed = item.item_id switch {
            "type11_lmg" => 736,
            "bazooka" or "bazooka_m9a1" => 89,
            _ => 0
        };
        if (speed == 0) return;
        var gun = item.TryCast<GenericGun>();
        if (gun != null) gun.muzzleVelocity = speed;
    }
}
[HarmonyPatch(typeof(GenericGun),nameof(GenericGun.Awake))]
internal static class BazookaAwakePatch { private static void Prefix(GenericGun __instance) => InfantryMuzzleVelocity.Apply(__instance); }
[HarmonyPatch(typeof(GenericGun),nameof(GenericGun.ActualMuzzleVelocity),MethodType.Getter)]
internal static class BazookaSpeedPatch { private static void Prefix(GenericGun __instance) => InfantryMuzzleVelocity.Apply(__instance); }
[HarmonyPatch(typeof(ItemsDatabase),nameof(ItemsDatabase.GetItemObject))]
internal static class BazookaDatabasePatch { private static void Postfix(ItemObject __result) => InfantryMuzzleVelocity.Apply(__result); }
[HarmonyPatch(typeof(VirtualItem),nameof(VirtualItem.GetItemPrefab))]
internal static class BazookaVirtualPatch { private static void Postfix(ItemObject __result) => InfantryMuzzleVelocity.Apply(__result); }
