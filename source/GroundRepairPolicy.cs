namespace ERRFO;

internal static class GroundRepairPolicy
{
    internal static bool Safe(float suppression, float sinceShell, float sinceDeath) =>
        float.IsFinite(suppression) && suppression < 30 && sinceShell >= 12 && sinceDeath >= 24;
    internal static bool LargeShell(float caliber) => float.IsFinite(caliber) && caliber >= 20;
}
