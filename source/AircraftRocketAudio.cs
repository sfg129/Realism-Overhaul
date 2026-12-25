using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

// Native SingleFireSound selects its near/far clip and plays synchronously.
// Give each launch rail its own source during that call, then restore the gun.
// Earlier launches retain their position and tail when the other rail fires.
internal sealed class AircraftRocketAudio
{
    private readonly TurretWeapon weapon;
    private readonly Il2CppReferenceArray<Transform> muzzles;
    private readonly AudioSource?[] sources;
    private bool failed,reported;
    private SoundOverride.Sounds? bank;
    internal AircraftRocketAudio(TurretWeapon weapon, Il2CppReferenceArray<Transform> muzzles)
    { this.weapon = weapon; this.muzzles = muzzles; sources = new AudioSource?[muzzles.Length]; }

    internal AudioSource? Source(int index, AudioSource? original)
    {
        if (failed || original == null) return null;
        try
        {
            bank??=SoundOverride.Native(weapon).Protected();
            bank.Value.Write(weapon);
            if (weapon.fireSound_loop != null || weapon.fireSound_start != null)
                throw new CompatibilityMismatchException("Rocket sound changed to asynchronous loop/attack playback");
            if (index < 0 || index >= sources.Length || muzzles[index] == null)
                throw new CompatibilityMismatchException("Rocket muzzle layout changed");
            if (sources[index] == null)
            {
                var go = new GameObject("ERRFO_RocketRailAudio_" + index);
                try
                {
                    var voice = go.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    SoundOverride.Isolate(voice);
                    voice.rolloffMode = original.rolloffMode;
                    foreach (var curve in new[] { AudioSourceCurveType.CustomRolloff, AudioSourceCurveType.SpatialBlend,
                        AudioSourceCurveType.Spread, AudioSourceCurveType.ReverbZoneMix })
                    {
                        var value = original.GetCustomCurve(curve);
                        if (value != null && value.length > 0) voice.SetCustomCurve(curve, value);
                    }
                    voice.minDistance = original.minDistance; voice.maxDistance = original.maxDistance;
                    voice.spread = original.spread; voice.dopplerLevel = original.dopplerLevel;
                    voice.reverbZoneMix = original.reverbZoneMix;
                    voice.bypassEffects = original.bypassEffects; voice.bypassListenerEffects = original.bypassListenerEffects;
                    voice.bypassReverbZones = original.bypassReverbZones;
                    AircraftAudioSpatial.Bind(voice, muzzles[index]);
                    sources[index] = voice;
                }
                catch { UnityEngine.Object.Destroy(go); throw; }
            }
            var source = sources[index]!;
            source.mute=false;source.volume=SoundOverride.Gain(original.volume,SavableData.Settings.system.fxsVolume,1);
            source.spatialBlend = original.spatialBlend; source.priority = original.priority;
            source.panStereo = 0;
            if (!reported)
            {
                reported = true;
                Compatibility.Report("AircraftRocketAudio", weapon.data?.name ?? "rocket", "APPLIED",
                    "one native single-shot emitter per firing rail; near/far settings retained; no shared-source movement");
            }
            return source;
        }
        catch (Exception error)
        {
            failed = true; Dispose();
            Compatibility.Error("AircraftRocketAudio", weapon.data?.name ?? "rocket", error);
            return null; // Sound failure must never cancel a projectile or ammunition accounting.
        }
    }
    internal void Dispose()
    {
        for (int i = 0; i < sources.Length; i++)
        {
            if (sources[i] != null) { sources[i]!.Stop(); UnityEngine.Object.Destroy(sources[i]!.gameObject); }
            sources[i] = null;
        }
    }
}
