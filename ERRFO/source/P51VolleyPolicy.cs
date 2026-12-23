namespace ERRFO;

internal static class P51VolleyPolicy
{
    internal const int Rpm = 750,Barrels = 6;
    internal const float Period = 60f / Rpm;
    internal static bool Matches(string plane, string weapon, int barrels)
        => AircraftVolleyPolicy.TryGet(plane, weapon, barrels, out var spec)
            && spec == AircraftVolleyPolicy.Mustang;
    internal static int Rounds(int loaded, bool fake) => fake ? Barrels : Math.Clamp(loaded, 0, Barrels);
    internal static bool Due(double now, double next) => double.IsNaN(next) || now + 0.000001f >= next;
    internal static float Next(float now, float previous)
        => float.IsNaN(previous) || now - previous > Period * 3 ? now + Period : previous + Period;
}
