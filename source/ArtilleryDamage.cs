using System.Reflection;
using HarmonyLib;

namespace ERRFO;

internal sealed class ArtilleryShotContext
{
    internal ArtilleryShotContext? Previous;
    internal IntPtr Vehicle;
    internal double Multiplier = 1;
}

internal static class ArtilleryDamage
{
    [ThreadStatic] internal static ArtilleryShotContext? Current;
    private static readonly Dictionary<(IntPtr Vehicle, int Seed), double> remainders = new();
    private static IntPtr shotgun;
    internal static void Initialize() => shotgun = OptionalAmmoDefinitions.TryGet("gauge12", "artillery shotgun classification", out var data) ? data.Pointer : IntPtr.Zero;
    internal static MobilityAmmo Category(BulletData? bullet) => bullet is not null && shotgun != IntPtr.Zero
        && bullet.Pointer == shotgun ? MobilityAmmo.SmallArms : MobilityDamage.Category(bullet);
    internal static ArtilleryShotContext Enter(VehicleDamagablePart part, BulletData? bullet)
    {
        var context = new ArtilleryShotContext { Previous = Current };
        Current = context; // Nested excluded hits/explosions must mask the outer projectile.
        var vehicle = part.rootVeh;
        if (vehicle is null) return context;
        context.Vehicle = vehicle.Pointer;
        context.Multiplier = ArtilleryDamagePolicy.Multiplier(vehicle.name_id, Category(bullet));
        return context;
    }
    internal static double Factor(Vehicle? vehicle) => vehicle is not null && Current is not null
        && vehicle.Pointer == Current.Vehicle ? Current.Multiplier : 1;
    internal static short ScaleHull(Vehicle vehicle, short amount)
    {
        double factor = Factor(vehicle);
        if (factor >= 1 || amount <= 0) return amount;
        var key = (vehicle.Pointer, vehicle.randomSeed);
        remainders.TryGetValue(key, out double fraction);
        short result = MobilityDamagePolicy.Scale(amount, factor, ref fraction);
        if (remainders.Count > 4096) remainders.Clear();
        remainders[key] = fraction;
        return result;
    }
    internal static void Forget(Vehicle vehicle)
    {
        foreach (var key in remainders.Keys.Where(k => k.Vehicle == vehicle.Pointer).ToArray()) remainders.Remove(key);
    }
}

[HarmonyPatch]
internal static class ArtilleryImpactPatch
{
    internal static IEnumerable<MethodBase> TargetMethods() => ArmorTypePatch.TargetMethods();
    [HarmonyPriority(Priority.First)]
    private static void Prefix(VehicleDamagablePart __instance, BulletData __0, out ArtilleryShotContext __state)
        => __state = ArtilleryDamage.Enter(__instance, __0);
    private static Exception? Finalizer(Exception? __exception, ArtilleryShotContext __state)
    {
        ArtilleryDamage.Current = __state.Previous;
        return __exception;
    }
}

[HarmonyPatch]
internal static class ArtilleryExplosionPatch
{
    internal static IEnumerable<MethodBase> TargetMethods() => MobilityExplosionPatch.TargetMethods();
    [HarmonyPriority(Priority.First)]
    private static void Prefix(VehicleDamagablePart __instance, out ArtilleryShotContext __state)
        => __state = ArtilleryDamage.Enter(__instance, null);
    private static Exception? Finalizer(Exception? __exception, ArtilleryShotContext __state)
    {
        ArtilleryDamage.Current = __state.Previous;
        return __exception;
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.DamageHull))]
internal static class ArtilleryHullPatch
{
    private static void Prefix(Vehicle __instance, ref short __0) => __0 = ArtilleryDamage.ScaleHull(__instance, __0);
}

[HarmonyPatch(typeof(VehicleDamagableDetachablePart), nameof(VehicleDamagableDetachablePart.Damage))]
internal static class ArtilleryDetachablePatch
{
    private static void Prefix(VehicleDamagableDetachablePart __instance, ref float __0)
    {
        if (__0 > 0) __0 *= (float)ArtilleryDamage.Factor(__instance.rootVeh);
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Awake))]
internal static class ArtilleryLifetimePatch
{
    private static void Prefix(Vehicle __instance) => ArtilleryDamage.Forget(__instance);
}
