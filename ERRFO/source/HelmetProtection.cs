using HarmonyLib;
namespace ERRFO;
internal static class HelmetProtection
{
    internal static readonly HashSet<string> Targets = new(StringComparer.Ordinal) {
        "usa_marine_helmet_1", "usa_marine_helmet_1b", "usa_marine_helmet_2",
        "usa_marine_helmet_2b", "usa_marine_helmet_3", "us_infantry_helmet_w",
        "us_marine_helmet_1_hbt_cap", "us_marine_helmet_1_loose",
        "us_marine_helmet_1b_hbt_cap", "us_marine_helmet_1b_loose"
    };
    internal static void Apply(ItemObject? item)
    {
        if(item==null || !Targets.Contains(item.item_id))return;
        var helmet=item.TryCast<ItemHelmet>();if(helmet==null)return;
        var protection=helmet.protectionData;
        if(protection.penetrationProtection==34){Compatibility.Report("M1Helmet",item.item_id,"ALREADY_MATCHED","protection=34; current native value retained");return;}
        if(protection.penetrationProtection!=25){Compatibility.Report("M1Helmet",item.item_id,"CHANGED_BLOCKED","observed="+protection.penetrationProtection+";known erroneous=25;desired=34; unknown value retained");return;}
        protection.penetrationProtection=34;
        helmet.protectionData=protection;
    }
}
[HarmonyPatch(typeof(ItemObject),nameof(ItemObject.Awake))]
internal static class HelmetAwakePatch {private static void Prefix(ItemObject __instance)=>HelmetProtection.Apply(__instance);}
[HarmonyPatch(typeof(ItemsDatabase),nameof(ItemsDatabase.GetItemObject))]
internal static class HelmetDatabasePatch {private static void Postfix(ItemObject __result)=>HelmetProtection.Apply(__result);}
[HarmonyPatch(typeof(VirtualItem),nameof(VirtualItem.GetItemPrefab))]
internal static class HelmetVirtualPatch {private static void Postfix(ItemObject __result)=>HelmetProtection.Apply(__result);}
[HarmonyPatch(typeof(ItemHelmet),nameof(ItemHelmet.HitPart))]
internal static class HelmetImpactPatch {private static void Prefix(ItemHelmet __instance)=>HelmetProtection.Apply(__instance);}
