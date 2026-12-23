using HarmonyLib;

namespace ERRFO;

internal static class ShotgunChanges
{
    internal const int Pellets = 9;
    internal const int PelletMassGrains = 59;
    internal const float Dispersion = ShotgunSpreadProfile.NearHalfDegrees;
    internal static bool Matches(string id) => id is "winchester_m12" or "winchester_m12_tg" or "fn_sxs" or "fn_sxs_nolug";
    private static BulletData? data;
    private static int originalPellets,originalMass;
    internal static void Initialize()
    {
        if (data != null) return;
        if (!OptionalAmmoDefinitions.TryGet("gauge12", "shotgun pellets/dispersion", out var shotgun)) return;
        if (!Compatibility.HasHook(nameof(ShotgunAwakePatch)) || !Compatibility.HasHook(nameof(ShotgunShootPatch)))
            throw new InvalidOperationException("Shotgun weapon hooks unavailable");
        originalPellets = shotgun.firedShells; originalMass = shotgun.mass_grains; data = shotgun;
        ShotgunFlight.Initialize();
        shotgun.firedShells = Pellets;
        shotgun.mass_grains = PelletMassGrains;
        if (shotgun.firedShells != Pellets || shotgun.mass_grains != PelletMassGrains)
        { Restore(); throw new InvalidOperationException("Shotgun ammunition data did not apply"); }
    }
    internal static void Apply(GenericGun gun)
    {
        if (data == null || !Matches(gun.item_id)) return;
        gun.bulletDispersion = Dispersion;
        gun.muzzleVelocity = gun.item_id == "winchester_m12_tg" ? 326 : 334;
    }
    internal static bool Ready => data != null;
    internal static IntPtr Ammo => data?.Pointer ?? IntPtr.Zero;
    internal static void Restore()
    {
        ShotgunFlight.Shutdown();
        if (data != null) { data.firedShells = originalPellets; data.mass_grains = originalMass; }
        data = null;
    }
}

[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.Awake))]
internal static class ShotgunAwakePatch
{
    private static void Postfix(GenericGun __instance) => ShotgunChanges.Apply(__instance);
}

[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.Shoot))]
internal static class ShotgunShootPatch
{
    private static void Prefix(GenericGun __instance, out ShotgunFlight.GunScope __state)
    {
        ShotgunChanges.Apply(__instance);
        __state = ShotgunFlight.BeginGun(__instance);
    }
    private static Exception? Finalizer(Exception? __exception, ShotgunFlight.GunScope __state)
    { ShotgunFlight.EndGun(__state); return __exception; }
}
