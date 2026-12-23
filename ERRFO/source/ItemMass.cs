using HarmonyLib;

namespace ERRFO;

internal static class ItemMass
{
    private static readonly HashSet<(string,bool)> logged = new();
    internal static void Apply(ItemObject? item)
    {
        if(item is null)return;
        string id=item.item_id;
        if(string.IsNullOrEmpty(id)||!ItemMassPolicy.Rules.TryGetValue(id,out var rule))return;
        float before=item.mass;
        // Repeated prefab reads or clones of an already adjusted item do not
        // reclassify our own absolute target as a new native source value.
        if(before==rule.TargetMass)return;
        bool apply=rule.TryTarget(before,out float mass);
        if(apply)item.mass=mass;
        if(logged.Add((id,apply)))Compatibility.Report("ItemMass",id,
            apply?"LEGACY_CHANGED_APPLIED":"NATIVE_VALUE_RETAINED",
            "observed="+before+";legacy="+rule.LegacyMass+";target="+rule.TargetMass);
    }
}

// Covers both physical objects (Awake) and cached/virtual inventory references.
// Applying on retrieval also covers asset-bundle reloads without a per-frame scan.
[HarmonyPatch(typeof(ItemObject), nameof(ItemObject.Awake))]
internal static class ItemMassAwakePatch
{
    private static void Prefix(ItemObject __instance)
    {
        ItemMass.Apply(__instance);
        ThrowableData.Apply(__instance);
    }
}
[HarmonyPatch(typeof(ItemsDatabase), nameof(ItemsDatabase.GetItemObject))]
internal static class ItemMassDatabasePatch
{
    private static void Postfix(ItemObject __result)
    {
        ItemMass.Apply(__result);
        ThrowableData.Apply(__result, fromPrefabLookup: true);
    }
}
[HarmonyPatch(typeof(VirtualItem), nameof(VirtualItem.GetItemPrefab))]
internal static class ItemMassVirtualPatch
{
    private static void Postfix(ItemObject __result)
    {
        ItemMass.Apply(__result);
        ThrowableData.Apply(__result, fromPrefabLookup: true);
    }
}

