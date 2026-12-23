namespace ERRFO;

internal static class GroundHandlingPolicy
{
    // These are fighting vehicles with erroneous native passenger-ejection flags.
    internal static bool CombatCarrier(string unit) => unit is
        "M3HALFTRACKAA" or "M15A1CGMC" or "MK28E1CGMC" or "M3HALFTRACKM45QUADMOUNT" or "SDKFZ250";
}
