namespace ERRFO;

// The native 36M uses a multi-shot loop. At 120rpm each native Shoot must
// instead play one complete near/far report, without a loop/start/tail burst.
internal static class Qf36Audio
{
    internal const int Rpm = 120;
    internal const string Donor = "assets/er2 assets/prefabs/vehicles/tanks/cv35 20mm.prefab";
    internal static void Prepare(TurretWeapon weapon)
    {
        weapon.roundPerMinute = Rpm;
        if(!SoundOverride.Enabled)return;
        try{Bind(weapon);}
        catch(Exception e){Compatibility.Error("Qf36Audio","native fallback",e);}
    }
    private static void Bind(TurretWeapon weapon)
    {
        // Reuse the native single-shot 20mm antitank mount, not a sliced loop.
        // FindLoaded caches and retains these assets; no per-shot scene scan.
        var near = SoundOverride.Voice(AircraftAudioAssets.FindLoaded("30mm_Fire", Donor));
        var far = SoundOverride.Voice(AircraftAudioAssets.FindLoaded("distantfire_flak_aa", Donor));
        SoundOverride.NativeReport(near);
        weapon.fireSound = near;
        weapon.fireSound_start = null;
        weapon.fireSound_loop = null;
        weapon.fireSound_tail = null;
        weapon.fireSound_distance = far;
        weapon.fireSound_distance_loop = null;
        weapon.fireSound_distance_tail = null;
    }
}
