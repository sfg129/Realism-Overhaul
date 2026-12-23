using System.Text.Json;
using Corvostudio.Weapons;
using HarmonyLib;

namespace ERRFO;

internal static class ThrowableData
{
    internal sealed record Rule(float? Penetration, float? Damage, float? Radius,
        float? Outer, float? Delay, float? ThrowMultiplier)
    {
        internal void Apply(ItemGrenade item)
        {
            if (Penetration is float penetration) item.explosionMaxPenetration = penetration;
            if (Damage is float damage) item.explosionDamage = damage;
            if (Radius is float radius) item.explosionRadius = radius;
            if (Delay is float delay) item.explodeAfter = delay;
            if (ThrowMultiplier is float throwMultiplier) item.throw_mult = throwMultiplier;
        }

        internal Rule Capture(ItemGrenade item) => new(
            Penetration.HasValue ? item.explosionMaxPenetration : null,
            Damage.HasValue ? item.explosionDamage : null,
            Radius.HasValue ? item.explosionRadius : null,
            null,
            Delay.HasValue ? item.explodeAfter : null,
            ThrowMultiplier.HasValue ? item.throw_mult : null);
    }

    private static Dictionary<string, Rule>? rules;
    private static readonly Dictionary<IntPtr, (ItemGrenade Item, Rule Original)> prefabs = new();
    private static readonly HashSet<string> logged = new();

    [ThreadStatic] private static ItemGrenade? pendingGrenade;
    [ThreadStatic] private static string? detonatingItemId;
    [ThreadStatic] private static float? activeMultiplier;
    [ThreadStatic] private static float stockMultiplier;
    [ThreadStatic] private static int scopedExplosions;

    internal readonly record struct BlastScope(bool Entered, float PreviousMultiplier, float? PreviousOverride);
    internal readonly record struct DetonationScope(ItemGrenade? PreviousGrenade, string? PreviousId);
    internal static string? DetonatingItemId => detonatingItemId;

    internal static void Initialize()
    {
        foreach (string hook in new[] { nameof(ItemMassAwakePatch), nameof(ItemMassDatabasePatch),
            nameof(ItemMassVirtualPatch), nameof(ThrowableActivationPatch),
            nameof(ThrowableDetonationPatch), nameof(ThrowableBlastPatch) })
        {
            if (!Compatibility.HasHook(hook)) throw new MissingMethodException(hook);
        }
        using var stream = typeof(ThrowableData).Assembly.GetManifestResourceStream("ERRFO.ThrowableData.json")
            ?? throw new InvalidDataException("Throwable table missing");
        rules = JsonSerializer.Deserialize<Dictionary<string, Rule>>(stream)
            ?? throw new InvalidDataException("Throwable table empty");
        Compatibility.Report("ThrowableData", "startup", "APPLIED",
            $"items={rules.Count};custom blast cutoffs={rules.Values.Count(rule => rule.Outer.HasValue)}");
    }

    internal static void Shutdown()
    {
        rules = null;
        foreach (var (item, original) in prefabs.Values)
        {
            if (item != null) original.Apply(item);
        }
        prefabs.Clear();
        logged.Clear();
    }

    internal static void Apply(ItemObject? item, bool fromPrefabLookup = false)
    {
        if (rules == null || item is null) return;
        var id = item.item_id;
        if (string.IsNullOrEmpty(id) || !rules.TryGetValue(id, out var rule)) return;
        var grenade = item as ItemGrenade ?? item.TryCast<ItemGrenade>();
        if (grenade == null) return;
        if (fromPrefabLookup && !prefabs.ContainsKey(grenade.Pointer) && !grenade.gameObject.scene.IsValid())
            prefabs.Add(grenade.Pointer, (grenade, rule.Capture(grenade)));
        rule.Apply(grenade);
        if (logged.Add(id)) Compatibility.Report("ThrowableData", id, "APPLIED", "table override");
    }

    internal static DetonationScope BeginDetonation(ItemGrenade? grenade)
    {
        var previous = new DetonationScope(pendingGrenade, detonatingItemId);
        pendingGrenade = null;
        detonatingItemId = grenade != null ? grenade.item_id : null;
        if (grenade != null && rules != null && detonatingItemId is { Length: > 0 } id
            && rules.TryGetValue(id, out var rule) && rule.Outer.HasValue)
            pendingGrenade = grenade;
        return previous;
    }

    internal static void EndDetonation(DetonationScope previous)
    {
        pendingGrenade = previous.PreviousGrenade;
        detonatingItemId = previous.PreviousId;
    }

    internal static BlastScope BeginBlast(float damage, float penetration, float radius, HitType hitType)
    {
        if (pendingGrenade is null && scopedExplosions == 0) return default;
        float? multiplier = null;
        var grenade = pendingGrenade;
        if (grenade != null && rules != null && hitType == HitType.Explosion && radius > 0
            && damage == grenade.explosionDamage && penetration == grenade.explosionMaxPenetration
            && radius == grenade.explosionRadius && grenade.item_id is { Length: > 0 } id
            && rules.TryGetValue(id, out var rule) && rule.Outer is float outer)
        {
            multiplier = outer / radius;
            pendingGrenade = null;
        }
        if (!multiplier.HasValue && scopedExplosions == 0) return default;

        // Native overlap and damage falloff share this multiplier. A nested blast
        // uses its own override or the stock multiplier for the duration of its call.
        var previous = Explosion.FRAGMENTS_RADIUS_MULT;
        if (scopedExplosions == 0) stockMultiplier = previous;
        var scope = new BlastScope(true, previous, activeMultiplier);
        Explosion.FRAGMENTS_RADIUS_MULT = multiplier ?? stockMultiplier;
        activeMultiplier = multiplier;
        scopedExplosions++;
        return scope;
    }

    internal static void EndBlast(BlastScope scope)
    {
        if (!scope.Entered) return;
        Explosion.FRAGMENTS_RADIUS_MULT = scope.PreviousMultiplier;
        activeMultiplier = scope.PreviousOverride;
        scopedExplosions--;
    }

    internal static float BlastOuterRadius(float radius) => radius * (activeMultiplier ?? 2f);
}

[HarmonyPatch(typeof(ItemGrenade), nameof(ItemGrenade.ActivateGrenade))]
internal static class ThrowableActivationPatch
{
    private static void Prefix(ItemGrenade __instance) => ThrowableData.Apply(__instance);
}

[HarmonyPatch(typeof(ItemGrenade._ExplodeAfter_d__6), "MoveNext")]
internal static class ThrowableDetonationPatch
{
    private static void Prefix(ItemGrenade._ExplodeAfter_d__6 __instance, out ThrowableData.DetonationScope __state)
        => __state = ThrowableData.BeginDetonation(__instance.__4__this);

    private static Exception? Finalizer(Exception? __exception, ThrowableData.DetonationScope __state)
    {
        ThrowableData.EndDetonation(__state);
        return __exception;
    }
}

[HarmonyPatch(typeof(Explosion), nameof(Explosion.CreateExplosion))]
internal static class ThrowableBlastPatch
{
    [HarmonyPriority(Priority.First + 1)]
    private static void Prefix(float __1, float __2, float __3, HitType __6, out ThrowableData.BlastScope __state)
        => __state = ThrowableData.BeginBlast(__1, __2, __3, __6);

    private static Exception? Finalizer(Exception? __exception, ThrowableData.BlastScope __state)
    {
        ThrowableData.EndBlast(__state);
        return __exception;
    }
}
