namespace ERRFO;

// Share the final table with the pre-binding penetration hook. Do not look up
// the shared RP-3Rocket supply key here: it also supplies the German launcher.
internal static class AircraftRocketCurve
{
    private static readonly FinalAmmoTables.Rule hvar=FinalAmmoTables.Definition("er2_air_hvar127_ap");
    private static readonly FinalAmmoTables.Rule rp3=FinalAmmoTables.Definition("er2_air_rp3_sap83");
    internal static float Hvar(float distance)=>hvar.Curve(distance);
    internal static float Rp3(float distance)=>rp3.Curve(distance);
}
