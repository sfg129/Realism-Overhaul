namespace ERRFO;

internal static class ArmorThicknessPolicy
{
    internal static readonly HashSet<string> M3 = new(StringComparer.Ordinal)
    {
        "M3 Half-Track", "M3 Half-Track Armed", "M3 Half-Track Transport",
        "M3 Half-Track Cover", "M3 Half-Track Cover MG", "M3 Ambulance Half-Track",
        "M3 Half-Track Soviet", "M3 Half-Track AA", "M3 Half-Track M45 Quadmount",
        "M3 Half-Track (M2 - M1917)", "M3A1 Half-Track (M1917)",
        "M3 Half-Track 7.5cm GMC", "M4A1 Half-Track", "M15A1 CGMC", "Mk28E1 CGMC"
    };
    internal static readonly HashSet<string> FixedGuns = new(StringComparer.Ordinal)
    {
        "Breda37_Ground",
        "Breda37_Tripod",
        "Breda37_Tripod_AA",
        "Browning 30Cal Stationary",
        "Browning 30Cal Stationary Bunker",
        "Browning 30Cal Stationary Ground",
        "Browning M2 Stationary",
        "Browning M2 Stationary Bunker",
        "Browning_M1917_Tripod",
        "Hotchkiss Stationary Ground",
        "Lewis_Gun_Tripod",
        "MG30_31M Tripod",
        "MG30_31M Tripod AA",
        "MG34 Stationary",
        "MG34 Stationary Bunker",
        "MG34 Stationary Ground",
        "MG42 Stationary",
        "MG42 Stationary Bunker",
        "MG42 Stationary Ground",
        "Madsen_M1924H_Tripod",
        "MaximMG Bunker",
        "MaximMG Static",
        "MaximMG Tripod",
        "Schwarzlose 31M",
        "Type24HMG",
        "Type3 Stationary",
        "Type3 Stationary Bunker",
        "Type3 Stationary Bunker  T11",
        "Type3 Stationary Bunker2",
        "Type3 Stationary Bunker2  T11",
        "Type3 Stationary T11",
        "Type92 Stationary",
        "Type92 Stationary Bunker",
        "Type92 Stationary Bunker Scope",
        "Type92 Stationary Bunker2",
        "Type92 Stationary Bunker2 Scope",
        "Type92 Stationary Scope",
        "Type92_LMG_Tripod",
        "Vickers_MG_EW",
        "Vickers_MG_LW",
        "ZB37_Tripod",
        "ZB37_Tripod_Romanian"
    };
    internal static readonly HashSet<string> ReinforcedVehicles = new(M3, StringComparer.Ordinal)
    {
        "BM-13N", "Type93 Armoured Car"
    };
    internal static readonly HashSet<string> AS42 = new(StringComparer.Ordinal) {
        "AS42 Metropolitana", "AS42 Metropolitana Breda37", "AS42 Sahariana", "AS42 Sahariana Breda37"
    };
    internal static string Normalize(string name) => name.EndsWith("(Clone)", StringComparison.Ordinal)
        ? name[..^7].TrimEnd() : name;
    internal static bool IsTarget(string name) => ReinforcedVehicles.Contains(Normalize(name)) || FixedGuns.Contains(Normalize(name)) || AS42.Contains(Normalize(name));
    internal static float Resolve(string name, float original)
    {
        name = Normalize(name);
        if (M3.Contains(name) && original is 3f or 6f) return 6.35f;
        if (ReinforcedVehicles.Contains(name) && original == 3f) return 6f;
        if (AS42.Contains(name) && original == 17f) return 6f;
        if (FixedGuns.Contains(name)) return 2f;
        return original;
    }
}
