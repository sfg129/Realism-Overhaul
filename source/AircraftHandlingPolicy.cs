namespace ERRFO;

internal readonly record struct AircraftHandlingRule(float? Rotation = null, float? Speed = null,
    float? ThrustTime = null, short? Life = null);

internal static class AircraftHandlingPolicy
{
    private static readonly HashSet<string> Bf109 = new(StringComparer.Ordinal) {
        "BF109", "BF109E1", "BF109E3", "BF109E4", "BF109F4", "BF109G14",
        "BF109G14R6", "BF109G14U4", "BF109G2", "BF109G2R2", "BF109G6R6"
    };
    private static readonly HashSet<string> Fw190 = new(StringComparer.Ordinal) {
        "FW190A5", "FW190A8", "FW190A8R6", "FW190F3", "FW190F8", "FW190F8R3"
    };
    private static readonly HashSet<string> Mustang = new(StringComparer.Ordinal) {
        "P51", "P51D", "P51D5"
    };
    private static readonly HashSet<string> Spitfire = new(StringComparer.Ordinal) {
        "SPITFIRE", "SPITFIREMK11939",
        "SPITFIREMK11940", "SPITFIREMK2B", "SPITFIREMK9C", "SPITFIREMK9E", "SPITFIREMK16E"
    };
    private static readonly HashSet<string> Il2 = new(StringComparer.Ordinal) {
        "IL2", "IL21942", "IL21942CONVERTED", "IL21943", "IL21943NS37"
    };
    private static string Normalize(string? id) => string.Concat((id ?? "")
        .Replace("(Clone)", "", StringComparison.OrdinalIgnoreCase).Where(char.IsLetterOrDigit)).ToUpperInvariant();
    internal static AircraftHandlingRule? Find(string? id)
    {
        string name = Normalize(id);
        if (Bf109.Contains(name)) return new(.30f);
        if (Fw190.Contains(name)) return new(.29f, 325f, Life: 250);
        if (Mustang.Contains(name)) return new(.30f, 310f, Life: 290);
        if (Spitfire.Contains(name)) return new(.32f);
        if (Il2.Contains(name)) return new(.24f, Life: 440);
        return name switch {
            "MACCHIMC200" => new(.31f),
            "YAK3" => new(.32f, 310f),
            "YAK9" or "YAK9T" or "YAK9K" => new(.31f, 310f),
            "F6F3HELLCAT" or "F6F5HELLCAT" => new(.31f, Life: 270),
            "F4FWILDCAT" => new(Life: 270),
            "P40" or "P40C" => new(.31f, Life: 270),
            "A5M2" => new(.32f),
            "ZERODRIVABLE" or "ZERODRIVABLECANNONS" => new(.33f),
            "KI43" => new(.30f),
            "DOUGLASSBDDAUNTLESS" => new(.27f, Life: 390),
            "P38LIGHTNING" => new(.22f, Life: 420),
            "P51D20" or "P51D20M8" => new(.30f, 310f, Life: 290),
            "F4U1CORSAIR" or "F4U1ACORSAIR" or "F4U1CCORSAIR" or "F4U1DCORSAIR"
                or "F4U1" or "F4U1A" or "F4U1C" or "F4U1D" => new(.30f, Life: 280),
            "BRISTOLBEUFIGHTER" => new(.22f, ThrustTime: 25f),
            "ME110" => new(.20f),
            _ => null
        };
    }
}
