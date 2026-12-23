namespace ERRFO;

// M15, M15A1 and Mk28E1 share this gun, but not other American 37mm guns.
internal static class MixedAAPolicy
{
    internal const string Weapon = "TWD_37mm_gun_m1";
    internal const string OriginalItem = "37mm_gun_m1_mag10";
    internal const string Clip = "errfo_m1_37mm_clip10";
    internal const int Rpm = 120,Capacity = 10;
    internal const float Dispersion = .2f; // Native M1A2 dispersionAngle; also the Bofors reference.
    internal static bool Matches(string unit) => AircraftVolleyPolicy.MixedAA(unit);
    internal static readonly SupportFamily Cannon = new("m1a2", "37mm M1A2", "37mm", "37mm_m1_flak", 792,
        new[]{0,1}, new[]{
            new SupportRound("APC", ShellType.AP, false, 192, new float[]{49,40,33,23}),
            new SupportRound("HEFI-T", ShellType.HE, true, 192.4f, new float[]{6}, 2.7f, 5, 90,
                true, false, MixedCannonPolicy.Effect, true)
        });
}
