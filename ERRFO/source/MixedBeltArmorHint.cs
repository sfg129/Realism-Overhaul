using Corvostudio.UI;
using HarmonyLib;

namespace ERRFO;

// Native armor checks enqueue this localized hint synchronously. Scope the
// filter to the actual impact round, so changing weapons before impact is safe.
internal static class MixedBeltArmorHint
{
    internal const string TextKey = "he_doesnt_penetrate";
    [ThreadStatic] private static bool mixedArmor;
    private static Harmony? harmony;
    private static bool enabled;

    internal static bool Owns(BulletData? data) => data != null &&
        (MixedCannonBelt.Owns(data) || HmgBelt.Owns(data)
            || AircraftAmmoBelt.Owns(data) || SupportBelt.Owns(data));

    // Zero is reserved for a prefix skipped by another Harmony patch.
    internal static int Enter(bool mixed)
    {
        int previous = mixedArmor ? 3 : 2;
        mixedArmor = mixed;
        return previous;
    }
    internal static void Exit(int previous)
    {
        if (previous >= 2) mixedArmor = previous == 3;
    }
    internal static bool Suppress(string? text, string? translated)
        => mixedArmor && !string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(translated)
            && string.Equals(text, translated, StringComparison.Ordinal);

    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Plugin.Id + ".mixedbeltarmorhint");
        try
        {
            foreach (var target in ArmorTypePatch.TargetMethods())
                h.Patch(target,
                    prefix: new HarmonyMethod(typeof(MixedBeltArmorHint), nameof(Begin)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(MixedBeltArmorHint), nameof(End)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Hint), nameof(Hint.Display)),
                prefix: new HarmonyMethod(typeof(MixedBeltArmorHint), nameof(BeforeDisplay)));
            harmony = h;
            enabled = true;
        }
        catch { h.UnpatchSelf(); mixedArmor = false; throw; }
    }
    private static void Begin(BulletData __0, out int __state)
        => __state = Enter(enabled && __0 != null && __0.shellType == ShellType.HE && Owns(__0));
    private static Exception? End(Exception? __exception, int __state)
    {
        Exit(__state);
        return __exception;
    }
    private static bool BeforeDisplay(string __0)
    {
        if (!enabled || !mixedArmor) return true;
        try { return !Suppress(__0, Language.GetText(TextKey)); }
        catch (Exception e)
        {
            enabled = false;
            Plugin.Logger.LogWarning("Mixed belt hint filter disabled; original hints retained: " + e.Message);
            return true;
        }
    }
    internal static void Shutdown()
    {
        enabled = false;
        harmony?.UnpatchSelf();
        harmony = null;
        mixedArmor = false;
    }
}
