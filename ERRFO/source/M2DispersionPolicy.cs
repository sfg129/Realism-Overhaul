namespace ERRFO;

internal static class M2DispersionPolicy
{
    internal const float Target = 0.08f; // Ground heavy MG entries in table 01.
    internal static bool ShouldReplace(string dataName, float angle) =>
        dataName.Replace("(Clone)","",StringComparison.Ordinal).Trim() is
            "TWD_Browning50Cal" or "TWD_Browning50Cal_multi" or "TWD_dshk_mag300";
}
