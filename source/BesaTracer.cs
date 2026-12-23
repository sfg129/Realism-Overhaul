using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class BesaTracer
{
    internal const string WeaponId = "TWD_ZB57_Besa";
    private static BulletData? red;
    private static IntPtr originalPointer,redPointer;
    internal static IntPtr SourcePointer(IntPtr pointer) => pointer == redPointer && redPointer != IntPtr.Zero ? originalPointer : pointer;
    internal static void Initialize()
    {
        var source = MappedResources.bullets["792mm"];
        var redPrefab = MappedResources.bullets["cal30_06_us"].tracer_prefab;
        if (redPrefab != "bullet_rifle_tracer_red") throw new InvalidOperationException("Original red rifle tracer asset differs from baseline");
        var copy = ArmorTypePatch.CopyForArmor(source, source.shellType);
        copy.tracer_prefab = redPrefab;
        var probe = new TurretWeaponBullet { bullet_id = "mg42_belt", usedBulletData_cache = copy };
        if (probe.GetBulletData()?.Pointer != copy.Pointer || copy.speed != source.speed
            || copy.shellType != source.shellType || copy.caliber != source.caliber
            || copy.mass_grains != source.mass_grains || copy.mmPenetration != source.mmPenetration
            || copy.penetrationDamage != source.penetrationDamage || copy.always_tracer != source.always_tracer
            || copy.behaviour != source.behaviour || copy.explosion_radius != source.explosion_radius
            || copy.explosion_penetration != source.explosion_penetration || copy.explosionDamage != source.explosionDamage
            || copy.firedShells != source.firedShells || copy.explosion_particle_prefab != source.explosion_particle_prefab
            || source.tracer_prefab != "bullet_rifle_tracer_green")
            throw new InvalidOperationException("BESA tracer clone changed ballistics or shared donor");
        originalPointer = source.Pointer; redPointer = copy.Pointer; red = copy;
    }
    internal static void Bind(TurretWeapon? weapon)
    {
        var weaponData=weapon?.data;
        if (red == null || weapon==null || weaponData==null || NativeNameReads.Name(weaponData) != WeaponId) return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        if (source == null || source.Length == 0) return;
        bool needsBind = false;
        for (int i = 0; i < source.Length; i++)
            if (source[i].GetBulletData()?.Pointer == originalPointer) { needsBind = true; break; }
        if (!needsBind) return; // No allocation on subsequent rounds.
        var copies = new TurretWeaponBullet[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            var old = source[i]; var data = old.GetBulletData();
            copies[i] = new TurretWeaponBullet {
                bullet_id = old.bullet_id, start_ammo_count = old.start_ammo_count,
                totalStoredAmmo = old.totalStoredAmmo,
                usedBulletData_cache = data?.Pointer == originalPointer ? red : old.usedBulletData_cache
            };
        }
        weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(copies);
    }
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Shoot))]
internal static class BesaTracerShotPatch
{
    private static bool warned;
    private static void Prefix(TurretGun __instance, TurretWeapon __3)
    {
        try { BesaTracer.Bind(__3 ?? __instance.selectedWeapon); }
        catch (Exception error)
        {
            if (warned) return;
            warned = true; Plugin.Logger.LogWarning("BESA tracer fallback: " + error);
        }
    }
}
