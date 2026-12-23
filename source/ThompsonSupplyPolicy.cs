namespace ERRFO;

internal static class ThompsonSupplyPolicy
{
    internal static bool AllowThirty(string? faction, int year, string? uniform)
    {
        // "After 1943" starts on 1944-01-01. Missing battle dates retain
        // the old restricted pool; faction alone cannot distinguish French kits.
        if (year < 1944) return false;
        if (faction is "UnitedStates_allies" or "UnitedStates_axis"
            or "UnitedStates_Afrikan_allies" or "UnitedStates_Afrikan_axis") return true;
        // Current French US-equipped kits use us_* clothing (Italy: us_infantry_coat_3).
        // Tunisian FFL kits use eng_* clothing; pre-rearmament French kits use fr_*.
        // Inspect the recipient's uniform, never a shared Thompson or magazine ID.
        return faction is "France_allies" or "France_axis"
            && uniform != null && uniform.StartsWith("us_", StringComparison.Ordinal);
    }
}
