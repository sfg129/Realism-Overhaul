namespace ERRFO;

// Restore selected fixed guns and explicitly selected self-propelled artillery.
// Other vehicles keep their velocities; shell types, penetration and FX are retained.
internal static class FixedArtilleryPolicy
{
    internal static readonly GroundWeaponRule[] Rules = {
        new("errfo_fixed105us_he", "105mm_m3_he", 135),
        new("errfo_fixed105us_heat", "105mm_m3_aphe", 135),
        new("errfo_fixed105us_smoke", "105mm_m3_smoke", 135),
        new("errfo_fixed105de_he", "105mm_lefh18_he", 150),
        new("errfo_fixed105de_heat", "105mm_lefh18_aphe", 150),
        new("errfo_fixed105de_smoke", "105mm_lefh18_smoke", 150),
        new("errfo_fixed150sig_he", "150mm_sig33_he", 115),
        new("errfo_fixed150sig_heat", "150mm_sig33_aphe", 115),
        new("errfo_fixed150sig_smoke", "150mm_sig33_smoke", 115),
        new("errfo_fixed75scott_he", "75mm_m1_he", 381),
        new("errfo_fixed75scott_heat", "75mm_m1_heat", 304)
    };
    internal static bool Potential(string weapon) => weapon is "TWD_105mm_m3" or "TWD_105mm_lefh18" or "TWD_150mm_sig33" or "TWD_75mm_m1";
    internal static string? GenericWeapon(string vehicle) => vehicle is "M101A1105MM" or "M7PRIEST" ? "TWD_105mm_m3"
        : vehicle is "GER105GUN" or "WESPE" ? "TWD_105mm_lefh18"
        : vehicle is "I5CMSIG33" or "STURMPANZERIBISON" ? "TWD_150mm_sig33"
        : vehicle is "M8SCOTT" or "LVTA4" or "M1A175MM" ? "TWD_75mm_m1" : null;
    internal static string? Target(string vehicle, string weapon, string ammo)
    {
        if (weapon != GenericWeapon(vehicle)) return null;
        string prefix = weapon == "TWD_105mm_m3" ? "errfo_fixed105us_" : weapon == "TWD_105mm_lefh18" ? "errfo_fixed105de_"
            : weapon == "TWD_75mm_m1" ? "errfo_fixed75scott_" : "errfo_fixed150sig_";
        foreach (var rule in Rules)
            if (rule.Id.StartsWith(prefix, StringComparison.Ordinal) && (ammo == rule.Donor || ammo == rule.Id)) return rule.Id;
        return null;
    }
    internal static bool Generic(string id) => id.StartsWith("errfo_fixed", StringComparison.Ordinal);
}
