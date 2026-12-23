using HarmonyLib;

namespace ERRFO;

[HarmonyPatch(typeof(Magazine), nameof(Magazine.ToVirtualItem))]
internal static class SupplyInventoryIdentity
{
    // Native ToVirtualItem keeps the source Magazine as a physical instance.
    // Our hidden prefabs are templates, not physical items: the instance path
    // delegates menus to a child under an inactive root and yields no actions.
    internal static bool IsPrefabReference(string id, IntPtr instance, IntPtr prefab) =>
        RearSupplyItems.IsRear(id) && instance != IntPtr.Zero && instance == prefab;
    internal static void NormalizeVirtual(VirtualItem item)
    {
        if (!RearSupplyItems.IsRear(item.item_id) || item.instance == null) return;
        if (IsPrefabReference(item.item_id, item.instance.gameObject.Pointer, RearSupplyItems.PrefabPointer(item.item_id)))
            item.SetInstance(null!);
    }
    private static void Postfix(Magazine __instance, VirtualItem __result)
    { if (__result != null && RearSupplyItems.IsRear(__instance.item_id)) NormalizeVirtual(__result); }
}
