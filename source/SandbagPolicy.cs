namespace ERRFO;

internal static class SandbagPolicy
{
    // Exact destructible prefab roots from this game build, including legacy variants.
    internal static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        "SandBag_Curve", "SandBag_Curve_Tall", "SandBag_Straight", "SandBag_Straight_Tall", "Sandbags 1",
        "Sandbags_1_Emplacement1ShortCurved", "Sandbags_1_Emplacement1ShortStraight",
        "Sandbags_1_Emplacement1TallCurved", "Sandbags_1_Emplacement1TallStraight",
        "Sandbags_1_Emplacement2ShortCurved", "Sandbags_1_Emplacement2ShortStraight",
        "Sandbags_1_Emplacement2TallCurved", "Sandbags_1_Emplacement2TallStraight",
        "Sandbags_1_StraightShort", "Sandbags_1_StraightShort_Double", "Sandbags_1_StraightShortCurved",
        "Sandbags_1_StraightShortCurved_Double", "Sandbags_1_StraightTall", "Sandbags_1_StraightTall_Double",
        "Sandbags_1_StraightTallCurved", "Sandbags_1_StraightTallCurved_Double",
        "Sandbags_2_Emplacement1ShortCurved", "Sandbags_2_Emplacement1ShortStraight",
        "Sandbags_2_Emplacement1TallCurved", "Sandbags_2_Emplacement1TallStraight",
        "Sandbags_2_Emplacement2ShortCurved", "Sandbags_2_Emplacement2ShortStraight",
        "Sandbags_2_Emplacement2TallCurved", "Sandbags_2_Emplacement2TallStraight",
        "Sandbags_2_StraightShortA", "Sandbags_2_StraightShortA_Double",
        "Sandbags_2_StraightShortB", "Sandbags_2_StraightShortB_Double",
        "Sandbags_2_StraightTallA", "Sandbags_2_StraightTallA_Double",
        "Sandbags_2_StraightTallB", "Sandbags_2_StraightTallB_Double"
    };
    internal static bool IsSandbag(string name) => Names.Contains(ArmorThicknessPolicy.Normalize(name));
    internal static bool Block(string name, bool smallArms, bool projectile) => smallArms && projectile && IsSandbag(name);
}
