using HarmonyLib;
namespace ERRFO;

[HarmonyPatch(typeof(Turret),nameof(Turret.ApplyRotation))]
internal static class GermanRoofTraverse
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Turret __instance)=>M4RoofGun.LimitGerman(__instance);
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Turret __instance)=>M4RoofGun.UpdateGermanRail(__instance);
}

[HarmonyPatch(typeof(Turret),nameof(Turret.GetStrafeValue))]
internal static class GermanRoofStrafe
{
    private static void Postfix(Turret __instance,ref float __result)=>M4RoofGun.GermanStrafe(__instance,ref __result);
}
