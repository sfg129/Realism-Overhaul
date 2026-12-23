using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

[HarmonyPatch(typeof(VirtualMagazineItem), nameof(VirtualMagazineItem.GetInventoryInteractions))]
internal static class GroundMagazineInventory
{
    // Recover old virtual items that still reference a hidden prefab. Native
    // menus then provide put-back, drop, unpack and refill actions normally.
    private static void Prefix(VirtualMagazineItem __instance) => SupplyInventoryIdentity.NormalizeVirtual(__instance);

    // Keep native transfers and network updates; cover aircraft supply as well.
    private static void Postfix(VirtualMagazineItem __instance, InventoryManager __0, InventoryManager __1,
        ref Il2CppSystem.Collections.Generic.List<Interaction> __result)
    {
        if (!RearSupplyItems.IsRear(__instance.item_id)
            || __0 == null || __1 == null || __0.Pointer == __1.Pointer
            || !__1.Contains(__instance) || !__0.IsInventoryNear(__1)) return;
        __result ??= new Il2CppSystem.Collections.Generic.List<Interaction>();
        foreach (var interaction in __result)
            if (interaction != null && interaction.method?.Name == nameof(InventoryManager.TakeIntoInventory)
                && interaction.classType?.Pointer == __0.Pointer) return;
        var method = Il2CppType.Of<InventoryManager>().GetMethod(nameof(InventoryManager.TakeIntoInventory));
        if (method == null) return;
        __result.Add(new Interaction(method, __0,
            new Il2CppReferenceArray<Il2CppSystem.Object>(new Il2CppSystem.Object[] { __instance, __1 }),
            Language.GetText("take_into_inventory")));
    }
}
