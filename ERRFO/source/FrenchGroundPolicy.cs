namespace ERRFO;

internal static class FrenchGroundPolicy
{
    internal const string Sa38Ap = "37mm_sa38_apc",Sa38He = "errfo_fr37sa38_he";
    internal const string Converted47 = "47mm_sa35_aphe",Native47Ap = "47mm_sa35_ger_ap";
    internal static readonly GroundWeaponRule[] Rules = {
        new("errfo_ground_hotchkiss", "8x50_lebel", 724),
        new(Sa38He, "37mm_m5_he", 600)
    };
    internal static bool Potential(string weapon) => weapon is "TWD_ammo_strip_8x50_lebel" or "TWD_37mm_sa38" or SomuaGermanAmmo.Weapon;
    internal static string? Target(string weapon, string ammo) => weapon == "TWD_ammo_strip_8x50_lebel"
        && ammo == "ammo_strip_8x50_lebel" ? Rules[0].Id : null;
    internal static (int Ap, int He) Split(int total)
    {
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        int he = checked((int)(((long)total * 4 + 3) / 7));
        return (total - he, he);
    }
    // The game already has a native solid AP for this gun. Use its terminal
    // impact profile without replacing the converted round's mass/penetration.
    internal static void ApplyApImpact(BulletData round, BulletData ap)
    {
        round.shellType = ShellType.AP;
        round.behaviour = ap.behaviour;
        round.penetrationDamage = ap.penetrationDamage;
        round.explosionDamage = ap.explosionDamage;
        round.explosion_radius = ap.explosion_radius;
        round.explosion_penetration = ap.explosion_penetration;
        round.explosion_particle_prefab = ap.explosion_particle_prefab;
    }
}
