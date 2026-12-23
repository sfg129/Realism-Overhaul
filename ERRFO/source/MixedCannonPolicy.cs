namespace ERRFO;

internal enum MixedCannonFamily { None, Hispano, AnM2 }
internal enum MixedCannonRound { ApT, Hei, SapI }

internal static class MixedCannonPolicy
{
    internal const int Speed = 840;
    internal const string Weapon = "TWD_Hispano20mm",Effect = "impactFX_autocannon";
    private static readonly float[] distances = { 0, 500, 1000, 2000 };
    private static readonly float[] ap = { 40, 25, 16, 6 },sap = { 24, 14, 9, 4 };
    internal static MixedCannonFamily Family(string plane, string weapon)
    {
        if (weapon != Weapon) return MixedCannonFamily.None;
        return AircraftVolleyPolicy.CanonicalPlane(plane) switch {
            "P38 Lightning" or "F4U-1C Corsair" => MixedCannonFamily.AnM2,
            "Spitfire" or "Spitfire Mk2b" or "Spitfire MK9C" or "Spitfire MK9e"
                or "Spitfire MK16e" or "Bristol Beufighter" or "MB-152" => MixedCannonFamily.Hispano,
            _ => MixedCannonFamily.None
        };
    }
    internal static string Name(MixedCannonFamily family) => family == MixedCannonFamily.AnM2 ? "20mm AN/M2" : "20mm Hispano";
    internal static string AmmoName(MixedCannonRound round) => round switch {
        MixedCannonRound.ApT => "20mm AP-T", MixedCannonRound.Hei => "20mm HEI", MixedCannonRound.SapI => "20mm SAP-I",
        _ => throw new ArgumentOutOfRangeException(nameof(round))
    };
    internal static int Length(MixedCannonFamily family) => family == MixedCannonFamily.AnM2 ? 4 : 3;
    internal static MixedCannonRound Round(MixedCannonFamily family, int index) => family == MixedCannonFamily.AnM2
        ? (index % 4 < 2 ? MixedCannonRound.ApT : MixedCannonRound.Hei)
        : (MixedCannonRound)(index % 3);
    internal static float Penetration(MixedCannonRound round, float distance)
    {
        if (round == MixedCannonRound.Hei) return 11;
        var values = round == MixedCannonRound.ApT ? ap : sap;
        if (float.IsNaN(distance) || distance <= 0) return values[0];
        for (int i = 1; i < distances.Length; i++)
            if (distance <= distances[i])
                return values[i - 1] + (values[i] - values[i - 1])
                    * ((distance - distances[i - 1]) / (distances[i] - distances[i - 1]));
        return values[^1]; // Beyond the supplied table retain its last value.
    }
}

// Per physical barrel, retained across trigger releases, ApplyData and refill.
// Distant visual-only shots have their own cursor and cannot consume live feed.
internal sealed class MixedCannonFeed
{
    internal readonly MixedCannonFamily Family;
    private readonly int[] live,visual;
    internal MixedCannonFeed(MixedCannonFamily family, int barrels)
    { Family = family; live = new int[barrels]; visual = new int[barrels]; }
    internal int Index(int barrel, bool fake) => (fake ? visual : live)[barrel];
    internal MixedCannonRound Peek(int barrel, bool fake) => MixedCannonPolicy.Round(Family, Index(barrel, fake));
    internal void Commit(int barrel, bool fake, int expected)
    {
        var cursor = fake ? visual : live;
        if (cursor[barrel] == expected) cursor[barrel] = (expected + 1) % MixedCannonPolicy.Length(Family);
    }
}
