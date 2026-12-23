namespace ERRFO;

internal static class PenetrationPolicy
{
    internal static readonly IReadOnlyDictionary<string, (int Penetration, float Damage)> HeavyMachineGuns =
        new Dictionary<string, (int, float)>(StringComparer.Ordinal)
        {
            ["cal50_us"] = (16, 32f),
            ["12mm_berezin"] = (16, 32f), // Also used by the game's DShK magazine.
            ["13mm_mg131"] = (14, 28f),
            ["127x81_SR"] = (14, 28f)
        };
    // Exact game IDs: classify cartridges, not weapons, diameter or projectile mass.
    internal static readonly IReadOnlyDictionary<string, int> SmallArms = Create();
    private static IReadOnlyDictionary<string, int> Create()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string id in new[] { "9mm_corto", "9x25mm", "765x17mm_fr", "cal38_saw", "763x25mm",
            "762x25mm_rus", "762x38mm_rus", "8x22mm_jap", "9x22mm_jap", "9mm", "cal45_us", "765x20_longue" })
            result.Add(id, 2);
        result.Add("cal30_carb", 3);
        result.Add("792mm_kurz", 4);
        foreach (string id in new[] { "650x52_ita", "8x59mm_breda", "8x56mmR", "cal30_06_us", "792mm",
            "708cal", "762x54mm_rus", "770x58mm_jap", "65x50mm_jap", "735x51mm", "750x54_mas", "8x50_lebel" })
            result.Add(id, 7);
        return result;
    }
    // ShellType numeric values verified against this game's generated enum.
    internal static int ArmorType(int shellType) => shellType == 3 ? 0 : shellType;
}
