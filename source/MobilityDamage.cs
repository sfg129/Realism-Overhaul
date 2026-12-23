using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

internal sealed class MobilityContext
{
    internal MobilityContext? Previous;
    internal IntPtr Vehicle;
    internal VehicleDamagablePart? Part;
    internal double Multiplier = 1;
    internal GroundPartHealth? HitHealth;
    internal Soldier? FeedbackShooter;
    internal Vector3 FeedbackPoint;
    internal bool FeedbackSeen,WasActive,RepeatedMobilityHit;
}

internal static class MobilityDamage
{
    [ThreadStatic] internal static MobilityContext? Current;
    private static readonly Dictionary<IntPtr, MobilityAmmo> ammunition = new();
    private static readonly Dictionary<(IntPtr Pointer, int Seed), double> remainders = new();
    internal static void Initialize()
    {
        ammunition.Clear();
        foreach (string id in PenetrationPolicy.SmallArms.Keys.Concat(PenetrationPolicy.HeavyMachineGuns.Keys))
            if (OptionalAmmoDefinitions.TryAp(id, "mobility classification", out var data))
                ammunition[data.Pointer] = MobilityDamagePolicy.Classify(id);
    }
    internal static MobilityAmmo Category(BulletData? data) => data is not null && data.shellType == ShellType.AP
        && ammunition.TryGetValue(AircraftMuzzleVelocity.SourcePointer(data.Pointer), out var kind) ? kind : MobilityAmmo.Other;

    internal static bool IsSmallArms(BulletData? data) => data is not null && data.shellType == ShellType.AP
        && ammunition.TryGetValue(AircraftMuzzleVelocity.SourcePointer(data.Pointer), out var category) && category == MobilityAmmo.SmallArms;
    internal static MobilityContext Enter(VehicleDamagablePart part, BulletData? data, bool track)
    {
        var state = new MobilityContext { Previous = Current, Vehicle = part.rootVeh?.Pointer ?? IntPtr.Zero, Part = part };
        Current = state;
        if (data == null || data.shellType != ShellType.AP || !ammunition.TryGetValue(AircraftMuzzleVelocity.SourcePointer(data.Pointer), out var category)) return state;
        state.Multiplier = category == MobilityAmmo.SmallArms
            ? (track ? .30f : .575f)
            : (track ? .65f : .575f);
        return state;
    }
    internal static short Scale(MovableVehicle vehicle, short amount)
    {
        var context = Current;
        if (context == null || context.Vehicle != vehicle.Pointer || context.Multiplier >= 1 || amount <= 0)
            return amount;
        var key = (vehicle.Pointer, vehicle.randomSeed);
        remainders.TryGetValue(key, out double fraction);
        short result = MobilityDamagePolicy.Scale(amount, context.Multiplier, ref fraction);
        // Only fractional bookkeeping is stored, never game objects or life values.
        if (remainders.Count > 4096) remainders.Clear();
        remainders[key] = fraction;
        return result;
    }
    internal static void Forget(IntPtr pointer)
    {
        foreach (var key in remainders.Keys.Where(k => k.Pointer == pointer).ToArray()) remainders.Remove(key);
    }
    internal static void Reconcile(MobilityContext context)
    {
        var state = GroundMotion.FindVehicle(context.Part?.rootVeh);
        if (state == null) return;
        try { state.ApplyVisuals(); }
        catch (Exception error) { GroundMotion.Fail(state, error); }
        try { GroundPartFeedback.Complete(context,state); }
        catch(Exception error) { Compatibility.Error("GroundPartFeedback","fallback-report",error); }
    }
}

[HarmonyPatch]
internal static class MobilityImpactPatch
{
    internal static IEnumerable<MethodBase> TargetMethods()
    {
        // Other armor entries mask an outer mobility context when a bullet continues
        // through a wheel into the hull or a different component.
        return ArmorTypePatch.TargetMethods();
    }
    [HarmonyPriority(Priority.First)]
    private static void Prefix(VehicleDamagablePart __instance, BulletData __0, Vector3 __2, ref float __4, Soldier __5, MethodBase __originalMethod, out MobilityContext __state)
    {
        var type = __originalMethod.DeclaringType;
        bool track = type == typeof(VehicleDamageableTrackPart);
        bool wheel = type == typeof(VehicleDamageableWheelPart);
        if(track){__instance.armorThickness=10;__instance.considerAngledArmor=false;__4=0;}
        __state = MobilityDamage.Enter(__instance, track || wheel ? __0 : null, track);
        if(track||wheel)GroundPartFeedback.Capture(__state,__5,__2);
    }
    private static Exception? Finalizer(Exception? __exception, MobilityContext __state)
    {
        MobilityDamage.Reconcile(__state);
        MobilityDamage.Current = __state.Previous;
        return __exception;
    }
}

[HarmonyPatch]
internal static class MobilityExplosionPatch
{
    internal static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamagablePart), "TryDamageWithExplosion");
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamageableTrackPart), "TryDamageWithExplosion");
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamageableWheelPart), "TryDamageWithExplosion");
    }
    [HarmonyPriority(Priority.First)]
    private static void Prefix(VehicleDamagablePart __instance, Vector3 __2, Soldier __3, out MobilityContext __state)
    {
        if(__instance.TryCast<VehicleDamageableTrackPart>()!=null)
        {__instance.armorThickness=10;__instance.considerAngledArmor=false;}
        __state = MobilityDamage.Enter(__instance, null, false);
        GroundPartFeedback.Capture(__state,__3,__2);
    }
    private static Exception? Finalizer(Exception? __exception, MobilityContext? __state)
    {
        // Armor selection may consume the native call before our prefix runs.
        if (__state == null) return __exception;
        MobilityDamage.Reconcile(__state);
        MobilityDamage.Current = __state.Previous;
        return __exception;
    }
}

[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.DamageTracks))]
internal static class MobilityLossPatch
{
    private static void Prefix(MovableVehicle __instance, ref short __0) => __0 = MobilityDamage.Scale(__instance, __0);
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Awake))]
internal static class MobilityLifecyclePatch
{
    private static void Prefix(Vehicle __instance) => MobilityDamage.Forget(__instance.Pointer);
}


