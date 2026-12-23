namespace ERRFO;

internal static class RemainingGroundPolicy
{
    internal static readonly GroundWeaponRule[] Rules = {
        new("errfo_ground_hungarian8", "8x56mmR", 730),
        new("errfo_ground_type24", "792mm", 770),
        new("errfo_ground_madsen24", "792mm", 710),
        new("errfo_ground_flak38", "20mm_flak", 800),
        new("errfo_toldi40_ap", "40mm_mavag_ap", 800),
        new("errfo_toldi40_he", "40mm_mavag_he", 800),
        new("errfo_turan40_ap", "40mm_mavag_ap", 812),
        new("errfo_turan40_he", "40mm_mavag_he", 812)
    };
    internal static bool Potential(string weapon) => weapon is "TWD_Gebauer_34_40m" or "TWD_MG30"
        or "TWD_shwarzlose_31m" or "TWD_type24_hmg" or "TWD_madsen24h_mag32"
        or "TWD_Flak38AA_mag20" or "TWD_Flak38AA_mag20_multi" or "TWD_40mm_mavag" or "TWD_47mm_3pounder";
    internal static string? GenericWeapon(string vehicle) => vehicle is "TOLDIIIA" or "TURANI" or "TURANISKIRTS" ? "TWD_40mm_mavag" : null;
    internal static bool Generic(string id) => id is "errfo_toldi40_ap" or "errfo_toldi40_he" or "errfo_turan40_ap" or "errfo_turan40_he";
    internal static string? Target(string vehicle, string weapon, string ammo)
    {
        if ((weapon is "TWD_Gebauer_34_40m" or "TWD_shwarzlose_31m") && ammo == "8mm_37m_belt"
            || weapon == "TWD_MG30" && ammo == "mg30_31m_mag25") return Rules[0].Id;
        if (weapon == "TWD_type24_hmg" && ammo == "mg42_belt") return Rules[1].Id;
        if (weapon == "TWD_madsen24h_mag32" && ammo == "madsen24h_mag32") return Rules[2].Id;
        if ((weapon is "TWD_Flak38AA_mag20" or "TWD_Flak38AA_mag20_multi") && ammo == "Flak38AA_mag20") return Rules[3].Id;
        if (weapon != GenericWeapon(vehicle)) return null;
        int index = vehicle == "TOLDIIIA" ? 4 : 6;
        return ammo == "40mm_mavag_ap" || ammo == Rules[index].Id ? Rules[index].Id
            : ammo == "40mm_mavag_he" || ammo == Rules[index + 1].Id ? Rules[index + 1].Id : null;
    }
}
