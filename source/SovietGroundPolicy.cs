namespace ERRFO;

internal static class SovietGroundPolicy
{
    private static readonly HashSet<string> Maxims = new(new[] {
        "MaximMG Bunker", "MaximMG Static", "MaximMG Tripod", "MaximMG_AA", "ZisTruck AA"
    }.Select(GroundWeaponPolicy.Normalize), StringComparer.Ordinal);
    private static readonly HashSet<string> Dshks = new(new[] {
        "IS-2 1944 DSHK", "ISU-122S DSHK", "ISU-152 DSHK"
    }.Select(GroundWeaponPolicy.Normalize), StringComparer.Ordinal);
    internal static string? Target(string vehicle, string weapon, string ammo)
    {
        if ((weapon is "TWD_maxim_belt" or "TWD_maxim_belt_multi") && ammo == "maxim_belt")
            return "errfo_ground_maxim";
        if (weapon == "TWD_dshk_mag300" && (ammo is "berezin_mag300" or RearSupplyItems.Dshk50) && Dshks.Contains(vehicle)) return "errfo_ground_dshk";
        if (weapon == "TWD_37mm_sa18" && vehicle == "M19371K")
            return ammo is "37mm_sa18_ap" or "errfo_sov1k_ap" ? "errfo_sov1k_ap"
                : ammo is "37mm_sa18_he" or "errfo_sov1k_he" ? "errfo_sov1k_he" : null;
        if (weapon == "TWD_122mm_d25t" && vehicle == "ISU122")
            return ammo is "122mm_d25t_ap" or "errfo_a19s_ap" ? "errfo_a19s_ap"
                : ammo is "122mm_d25t_he" or "errfo_a19s_he" ? "errfo_a19s_he" : null;
        return null;
    }
}
