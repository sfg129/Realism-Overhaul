namespace ERRFO;

// Aircraft only: ground rocket launchers have no symmetric wing-rail pairing.
// Supply identities stay stock; AircraftRocketData binds scoped projectile copies.
internal static class AircraftRocketPolicy
{
    internal static bool Launcher(string weapon) => weapon is
        "TWD_127_hvar_rocket" or "TWD_127_hvar_rocket_x8" or "TWD_RP-3Rocket" or "TWD_RBS-82Rocket" or "TWD_WGr21Rocket";
    internal static float? Dispersion(string weapon) => Launcher(weapon)
        ? TableDispersion.Mounted("",weapon) : null;
    internal static bool SpatialAudio(string plane, string weapon)
        => Profiles.Any(p => p.Plane == AircraftVolleyPolicy.CanonicalPlane(plane) && p.Spec.Weapon == weapon);
    // Only these aircraft racks may use either legacy or current supply IDs.
    // Resolve on the actor, never rewrite the template or ground launchers.
    internal static AircraftVolleySpec WithNativeSupply(AircraftVolleySpec spec,string ammo)
        => spec.Weapon is "TWD_127_hvar_rocket" or "TWD_127_hvar_rocket_x8"
            && ammo is "114mm_rocket" or "hvar_rocket" && ammo!=spec.Ammo
            ? spec with { Ammo=ammo } : spec;
    private static AircraftVolleySpec Rocket(string weapon, string ammo, int count)
        => new(weapon, ammo, 600, new[] { (count + 1) / 2, count / 2 }, true, false, "", true, AlternatingSingle: true);
    internal static readonly (string Plane, AircraftVolleySpec Spec)[] Profiles = new[] {
        ("P51D20", Rocket("TWD_127_hvar_rocket", "114mm_rocket", 6)),
        ("F6F-5 Hellcat", Rocket("TWD_127_hvar_rocket", "114mm_rocket", 6)),
        ("F4U-1D Corsair", Rocket("TWD_127_hvar_rocket_x8", "hvar_rocket", 8)),
        ("Bristol Beufighter", Rocket("TWD_RP-3Rocket", "RP-3Rocket", 10)),
        ("FW190A8-R6", Rocket("TWD_WGr21Rocket", "RP-3Rocket", 2)),
        ("I15 RBS-82", Rocket("TWD_RBS-82Rocket", "RBS-82Rocket", 6)),
        ("I153 RBS-82", Rocket("TWD_RBS-82Rocket", "RBS-82Rocket", 6)),
        ("I16", Rocket("TWD_RBS-82Rocket", "RBS-82Rocket", 6)),
        ("IL-2 1942", Rocket("TWD_RBS-82Rocket", "RBS-82Rocket", 8)),
        ("IL-2 1942 Converted", Rocket("TWD_RBS-82Rocket", "RBS-82Rocket", 8)),
        ("IL-2 1943", Rocket("TWD_RBS-82Rocket", "RBS-82Rocket", 8))
    };
}
