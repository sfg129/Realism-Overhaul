namespace ERRFO;

internal enum HmgFamily { AnM2, M2HB }
internal enum HmgRound { Api, Tracer, Incendiary, ApiT, Ap }
internal static class HmgBeltPolicy
{
    internal static bool Weapon(string name) => name is "TWD_Browning50Cal" or "TWD_Browning50Cal_multi"
        or "TWD_Browning50Cal(Clone)" or "TWD_Browning50Cal (Clone)"
        or "TWD_Browning50Cal_multi(Clone)" or "TWD_Browning50Cal_multi (Clone)";
    internal static string Name(HmgFamily family) => family == HmgFamily.AnM2 ? "12.7mm AN/M2" : "12.7mm M2HB";
    internal static string AmmoName(HmgRound round) => round switch {
        HmgRound.Api => "12.7mm AP-I", HmgRound.Tracer => "12.7mm T", HmgRound.Incendiary => "12.7mm I",
        HmgRound.ApiT => "12.7mm API-T", HmgRound.Ap => "12.7mm AP", _ => throw new ArgumentOutOfRangeException(nameof(round))
    };
    internal static int Speed(HmgFamily family) => family == HmgFamily.AnM2 ? 866 : 895;
    internal static int Length(HmgFamily family) => family == HmgFamily.AnM2 ? 5 : 4;
    internal static HmgRound Round(HmgFamily family, int index, bool mixedAA = false) => family == HmgFamily.AnM2
        ? (index % 5) switch { 3 => HmgRound.Tracer, 4 => HmgRound.Incendiary, _ => HmgRound.Api }
        : (index % 4) switch { 0 => HmgRound.Ap, 3 when mixedAA => HmgRound.Incendiary, 2 when !mixedAA => HmgRound.Incendiary, _ => HmgRound.ApiT };
    internal static bool Tracer(HmgRound round) => round is HmgRound.Tracer or HmgRound.ApiT;
    internal static int Damage(HmgRound round) => round is HmgRound.Tracer or HmgRound.Ap ? 32 : 36;
    private static readonly float[] d = { 0, 500, 1000, 2000 },api = { 28, 18, 11, 4 },tracer = { 12, 8, 5, 2 },incendiary = { 8, 4, 3, 1 },ap = { 31, 21, 14, 6 },m2Incendiary = { 21, 12, 7, 2 };
    internal static float Penetration(HmgRound round, float distance) => Penetration(HmgFamily.AnM2, round, distance);
    internal static float Penetration(HmgFamily family, HmgRound round, float distance)
    {
        var values = round switch { HmgRound.Tracer => tracer, HmgRound.Incendiary => family == HmgFamily.M2HB ? m2Incendiary : incendiary, HmgRound.Ap => ap, _ => api };
        if (float.IsNaN(distance) || distance <= 0) return values[0];
        for (int i = 1; i < d.Length; i++)
            if (distance <= d[i]) return values[i - 1] + (values[i] - values[i - 1]) * (distance - d[i - 1]) / (d[i] - d[i - 1]);
        return values[^1];
    }
}
internal sealed class HmgFeed
{
    internal readonly HmgFamily Family;
    internal readonly int Barrels;
    internal readonly bool MixedAA;
    private readonly int[] live,visual;
    internal HmgFeed(HmgFamily family, int barrels, bool mixedAA = false) { Family = family; Barrels = barrels; MixedAA = mixedAA; live = new int[barrels]; visual = new int[barrels]; }
    internal int Index(int barrel, bool fake) => (fake ? visual : live)[barrel];
    internal void Commit(int barrel, bool fake, int expected)
    { var a = fake ? visual : live; if (a[barrel] == expected) a[barrel] = (expected + 1) % HmgBeltPolicy.Length(Family); }
}
