namespace ERRFO;

internal static class ArtilleryDamagePolicy
{
    // Fixed-deployment prefabs, excluding parked/self-propelled vehicles and ordinary MGs.
    internal static readonly HashSet<string> Targets = new(StringComparer.Ordinal)
    {
        "44M Buzoganyveto", "M1937 53-K", "37mm_M3", "QF 25-Pounder",
        "QF6 Pounder", "MaximMG_AA", "Ger 105 Gun", "Zis-3", "Ger Pak 36",
        "Ger Pak 38", "Anzio Express", "QF 25-Pounder LW", "Nebelwerfer",
        "Type92 10cm", "Flak38 AAW", "M-13_Launcher", "I5cm Sig33",
        "Mortar USA", "QF6 Pounder MkV", "Type 96 aa", "Battleship Gun Variant",
        "M101A1 105mm", "Mortar JAP", "Zis-2", "M1937 19-K", "Type97 Stationary",
        "Mortar GER", "Ger Flak 88 Shield", "M1 Gun 57mm", "M1937 1-K",
        "Ger Flak 88", "TbtsK 150mm", "15mm GPF", "Type92 BG", "Bofors 40mm",
        "Ger Pak 40", "Flak38 AA", "M45Quadmount", "Jap 47mm", "SpigotMortar"
    };
    internal static bool IsTarget(string? name) => name is not null
        && Targets.Contains(ArmorThicknessPolicy.Normalize(name));
    // Expand the interception list independently of the legacy HP multipliers.
    internal static bool Protected(string? name) => IsTarget(name) ||
        name is not null && ArmorThicknessPolicy.Normalize(name) is
            "M1A1 75mm" or "Type10 12cm" or "Type10 12cm Shield" or
            "Type38_75mm" or "Type98_AA" or "Type98_AA_Wheeled" or "Battleship USA 1";

    internal static MobilityAmmo Classify(string id) => id == "gauge12" ? MobilityAmmo.SmallArms : MobilityDamagePolicy.Classify(id);
    internal static double Multiplier(string? name, MobilityAmmo ammo) => !IsTarget(name) ? 1 : ammo switch
    {
        MobilityAmmo.SmallArms => .10,
        MobilityAmmo.HeavyMachineGun => .25,
        _ => 1
    };
}
