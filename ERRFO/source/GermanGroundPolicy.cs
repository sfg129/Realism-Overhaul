namespace ERRFO;

internal static class GermanGroundPolicy
{
    internal const string Mg13Magazine = "errfo_ground_mg13_drum75";
    internal const int Mg13Capacity = 75,Mg13Loaded = 150,Mg13Rpm = 600,Mg13Spares = 38,Mg13Speed = 780;
    internal static readonly GroundWeaponRule[] Rules = {
        new("errfo_ground_mg34_42", "792mm", 755), // Pre-second-rebuild MG34/42 settings; 180-grain belt rounds.
        new("errfo_ground_mg13", "792mm", Mg13Speed),
        new("errfo_ground_zb53", "792mm", 790),
        // MAC1934 uses an independent copy of this same French cartridge at830.
        new("errfo_ground_mac31", "750x54_mas", 800),
        new("errfo_ground_kwk20", "20mm_flak", 780),
        new("errfo_de37t_ap", "37mm_l45_ap", 750),
        new("errfo_de37t_aphe", "37mm_l45_aphe", 741, He: true),
        new("errfo_de50pak_ap", "50mm_l43_ap", 835),
        new("errfo_de50pak_he", "50mm_l43_he", 550),
        new("errfo_de75pak_ap", "75mm_l43_ap", 740),
        new("errfo_de75pak_he", "75mm_l43_he", 550)
    };
    internal static bool Potential(string weapon) => weapon is "TWD_mg34_belt" or "TWD_mg34_mag"
        or "TWD_mg42_belt" or "TWD_mg42_mag" or "TWD_mg17_multi" or "TWD_mac31_belt"
        or "TWD_ammo_20mm_flak" or "TWD_50mm_l43" or "TWD_75mm_l43";
    internal static bool IsMg13(string vehicle, string weapon) => vehicle == "PANZERIA" && weapon == "TWD_mg42_mag";
    internal static string? Target(string vehicle, string weapon, string ammo, bool britishBesa)
    {
        if (IsMg13(vehicle, weapon) && (ammo is "mg42_mag" or Mg13Magazine)) return "errfo_ground_mg13";
        if ((weapon is "TWD_mg34_belt" or "TWD_mg34_mag" or "TWD_mg42_belt" or "TWD_mg42_mag")
            && (ammo is "mg42_belt" or "mg42_mag")) return "errfo_ground_mg34_42";
        if (weapon == "TWD_mg17_multi" && vehicle.StartsWith("PANZERIII", StringComparison.Ordinal)
            && ammo == "mg42_belt") return "errfo_ground_mg34_42";
        if (weapon == "TWD_ZB57_Besa" && !britishBesa && ammo is "mg42_belt" or ZbSupplyPolicy.Item) return "errfo_ground_zb53";
        if (weapon == "TWD_mac31_belt" && ammo == "mac31_belt") return "errfo_ground_mac31";
        if (weapon == "TWD_ammo_20mm_flak" && vehicle.StartsWith("PANZERII", StringComparison.Ordinal)
            && ammo == "ammo_20mm_flak") return "errfo_ground_kwk20";
        if (weapon == GenericWeapon(vehicle))
        {
            string prefix = vehicle == "PANZER38T" ? "errfo_de37t_" : vehicle == "GERPAK38" ? "errfo_de50pak_" : "errfo_de75pak_";
            foreach (var rule in Rules)
                if (rule.Id.StartsWith(prefix, StringComparison.Ordinal) && (ammo == rule.Id || ammo == rule.Donor)) return rule.Id;
        }
        return null;
    }
    internal static string? GenericWeapon(string vehicle) => vehicle == "PANZER38T" ? "TWD_37mm_l45"
        : vehicle == "GERPAK38" ? "TWD_50mm_l43"
        : vehicle is "GERPAK40" or "MARDERI" or "MARDERII" or "MARDERIINV" ? "TWD_75mm_l43" : null;
    internal static bool Generic(string id) => id.StartsWith("errfo_de37t_", StringComparison.Ordinal)
        || id.StartsWith("errfo_de50pak_", StringComparison.Ordinal) || id.StartsWith("errfo_de75pak_", StringComparison.Ordinal);
}
