using HarmonyLib;
namespace ERRFO;

[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.Awake))]
internal static class InfantryTableSpread
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(GenericGun __instance)
    {
        if (TableDispersion.Infantry(__instance.item_id) is float spread)
            __instance.bulletDispersion = spread;
    }
}
