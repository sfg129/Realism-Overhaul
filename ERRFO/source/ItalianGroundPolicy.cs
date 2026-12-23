namespace ERRFO;

internal static class ItalianGroundPolicy
{
    // Separate copies: the MGs share8x59, and both20mm mounts share the
    // Japanese AT-rifle donor. Keep infantry/aircraft/Japanese data intact.
    internal static readonly GroundWeaponRule[] Rules = {
        new("errfo_ground_breda37", "8x59mm_breda", 792),
        new("errfo_ground_breda38", "8x59mm_breda", 775),
        new("errfo_ground_breda20", "20mm_type97", 838),
        new("errfo_ground_solothurn20", "20mm_type97", 853)
    };
    internal static bool Potential(string weapon) => weapon is "TWD_breda37_belt" or "TWD_breda38_belt"
        or "TWD_breda38_belt_multi" or "TWD_ammo_20mm_fc_smod39";
    internal static string? Target(string vehicle, string weapon, string ammo)
    {
        if (weapon == "TWD_breda37_belt" && ammo == "breda37_belt") return Rules[0].Id;
        if ((weapon is "TWD_breda38_belt" or "TWD_breda38_belt_multi") && ammo == "breda38_belt") return Rules[1].Id;
        if (weapon == "TWD_ammo_20mm_fc_smod39" && ammo == "ammo_20mm_fc_smod39")
            return vehicle == "AB41" ? Rules[2].Id : vehicle == "CV3520MM" ? Rules[3].Id : null;
        return null;
    }
}
