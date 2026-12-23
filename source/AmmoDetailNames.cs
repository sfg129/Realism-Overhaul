using HarmonyLib;

namespace ERRFO;

// HitmarkerGUI's armor/ammunition details reuse the same native helper as
// weapon selection and vehicle camera labels. Native caliber<=12 labels bypass
// ToString entirely: restore owned weapon names at this common helper, while
// the armor details context still uses the representative round's name.
internal static class AmmoDetailNames
{
    [ThreadStatic] private static int depth;
    private static Harmony? harmony;
    private static bool enabled;
    internal static string SpaceGermanName(string name)
        => System.Text.RegularExpressions.Regex.Replace(name, @"\b(MG|MK)(?=[0-9])", "$1 ");
    internal static string? Name(BulletData data) => OrdnanceSupply.AmmoName(data) ?? SupportBelt.AmmoName(data) ?? HmgBelt.AmmoName(data)
        ?? MixedCannonBelt.AmmoName(data) ?? AircraftAmmoBelt.AmmoName(data) ?? AircraftRocketData.AmmoName(data);
    internal static string? WeaponName(BulletData data) => OrdnanceSupply.WeaponName(data) ?? SupportBelt.Name(data) ?? HmgBelt.Name(data)
        ?? MixedCannonBelt.Name(data) ?? AircraftAmmoBelt.Name(data) ?? AircraftRocketData.DisplayName(data);
    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Plugin.Id + ".ammodetailnames");
        try
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(HitmarkerGUI), "LateUpdate"),
                prefix: new HarmonyMethod(typeof(AmmoDetailNames), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(AmmoDetailNames), nameof(End)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VehicleGUI), "BulletDataToreadableName"),
                postfix: new HarmonyMethod(typeof(AmmoDetailNames), nameof(AfterName)));
            harmony = h; enabled = true;
        }
        catch { h.UnpatchSelf(); depth = 0; throw; }
    }
    private static void Begin(out int __state)
    { __state = depth; if (enabled) depth++; }
    private static Exception? End(Exception? __exception, int __state)
    { depth = __state; return __exception; }
    private static void AfterName(BulletData __0, ref string __result)
    {
        if (!enabled || __0 == null) return;
        try
        {
            var name = depth > 0 ? Name(__0) : WeaponName(__0);
            if (name != null) __result = name;
            if (depth == 0) __result = SpaceGermanName(__result);
        }
        catch (Exception e)
        {
            enabled = false;
            Plugin.Logger.LogWarning("Ammo detail labels fallback; original labels and all gameplay retained: " + e);
        }
    }
    internal static void Shutdown()
    { enabled = false; harmony?.UnpatchSelf(); harmony = null; depth = 0; }
}
