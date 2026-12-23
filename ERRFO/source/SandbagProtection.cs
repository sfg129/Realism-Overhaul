using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

internal sealed class BuildingShotContext
{
    internal BuildingShotContext? Previous;
    internal bool SmallArms;
}

internal static class SandbagProtection
{
    [ThreadStatic] internal static BuildingShotContext? Current;
    internal static string Name(DestructableBuilding building) => building.gameObject.name;

}

[HarmonyPatch(typeof(Bullet), nameof(Bullet.BulletDamage))]
internal static class SandbagShotPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(BulletData bulletData, out BuildingShotContext __state)
    {
        __state = new BuildingShotContext { Previous = SandbagProtection.Current,
            SmallArms = MobilityDamage.IsSmallArms(bulletData) };
        SandbagProtection.Current = __state;
    }
    private static Exception? Finalizer(Exception? __exception, BuildingShotContext __state)
    {
        SandbagProtection.Current = __state.Previous;
        return __exception;
    }
}

[HarmonyPatch(typeof(BuildingImpact), nameof(BuildingImpact.HitPart))]
internal static class SandbagHitPatch
{
    private static void Prefix(BuildingImpact __instance, ref float __0, HitType __4)
    {
        if (__4 != HitType.Projectile || SandbagProtection.Current?.SmallArms != true) return;
        var building = __instance.building;
        if (building is null) return;
        try
        {
            if (!SandbagPolicy.Block(SandbagProtection.Name(building), true, true)) return;
            __0 = 0; // Keep the original method, penetration parameter and destruction data intact.
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Sandbag identification fallback: {e.Message}"); }
    }
}


