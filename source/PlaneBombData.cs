using HarmonyLib;

namespace ERRFO;

internal static class PlaneBombData
{
    private readonly record struct Rule(float Radius, float Penetration, float Damage);

    private static readonly Dictionary<string, Rule> Rules = new(StringComparer.Ordinal)
    {
        ["PlaneBomb30"] = new(3f, 20f, 140f),
        ["PlaneBomb60"] = new(4f, 30f, 200f),
        ["PlaneBomb100"] = new(6f, 40f, 250f),
        ["PlaneBomb250"] = new(7.5f, 80f, 360f),
        ["PlaneBomb500"] = new(9f, 100f, 480f),
    };

    private static readonly Dictionary<IntPtr, (PlaneBomb Bomb, Rule Original)> saved = new();
    private static readonly HashSet<string> logged = new(StringComparer.Ordinal);
    private static bool active;

    internal static void Initialize()
    {
        foreach (string hook in new[] { nameof(PlaneBombDropPatch), nameof(PlaneBombSyncDropPatch), nameof(PlaneBombExplodePatch) })
            if (!Compatibility.HasHook(hook)) throw new MissingMethodException(hook);
        active = true;
        Compatibility.Report("PlaneBombData", "startup", "APPLIED", $"bombs={Rules.Count}; per-bomb rollback; no recurring scan");
    }

    internal static void Shutdown()
    {
        active = false;
        foreach (var (bomb, original) in saved.Values)
        {
            if (bomb == null) continue;
            bomb.explosionRadius = original.Radius;
            bomb.explosionMaxPenetration = original.Penetration;
            bomb.explosionDamage = original.Damage;
        }
        saved.Clear();
        logged.Clear();
    }

    internal static void Apply(PlaneBomb? bomb)
    {
        if (!active || bomb == null) return;
        string name = Normalize(NativeNameReads.Name(bomb.gameObject));
        if (!Rules.TryGetValue(name, out var rule)) return;
        if (!saved.ContainsKey(bomb.Pointer))
            saved.Add(bomb.Pointer, (bomb, new(bomb.explosionRadius, bomb.explosionMaxPenetration, bomb.explosionDamage)));
        bomb.explosionRadius = rule.Radius;
        bomb.explosionMaxPenetration = rule.Penetration;
        bomb.explosionDamage = rule.Damage;
        if (logged.Add(name))
            Compatibility.Report("PlaneBombData", name, "APPLIED", $"radius={rule.Radius};pen={rule.Penetration};damage={rule.Damage}");
    }

    internal static void Forget(PlaneBomb? bomb)
    {
        if (bomb != null) saved.Remove(bomb.Pointer);
    }

    private static string Normalize(string name)
    {
        if (name.EndsWith("(Clone)", StringComparison.Ordinal)) name = name[..^7].TrimEnd();
        return name;
    }
}

[HarmonyPatch(typeof(PlaneBomb), nameof(PlaneBomb.Drop))]
internal static class PlaneBombDropPatch
{
    private static void Prefix(PlaneBomb __instance) => PlaneBombData.Apply(__instance);
}

[HarmonyPatch(typeof(PlaneBomb), nameof(PlaneBomb.SyncDrop))]
internal static class PlaneBombSyncDropPatch
{
    private static void Prefix(PlaneBomb __instance) => PlaneBombData.Apply(__instance);
}

[HarmonyPatch(typeof(PlaneBomb), nameof(PlaneBomb.Explode))]
internal static class PlaneBombExplodePatch
{
    private static void Prefix(PlaneBomb __instance) => PlaneBombData.Apply(__instance);
    private static void Postfix(PlaneBomb __instance) => PlaneBombData.Forget(__instance);
}
