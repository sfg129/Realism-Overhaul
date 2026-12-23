namespace ERRFO;

internal static class AircraftMgDispersion
{
    internal static float? Desired(AircraftVolleySpec spec)
        => TableDispersion.Mounted("", spec.Weapon);
    internal static void Apply(P51VolleyState state)
    {
        if(Desired(state.Spec) is float desired&&state.Weapon.dispersionAngle!=desired)
            state.Weapon.dispersionAngle=desired;
    }
}
