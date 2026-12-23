using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class AircraftThirtyTone
{
    private static readonly Dictionary<(IntPtr Source, int Rpm), AudioClip> loops = new();
    internal static AudioClip Loop(AudioClip original, AircraftAudioSpec spec)
    {
        if (!AircraftThirtyTonePolicy.Applies(spec)) return original;
        var key = (original.Pointer, spec.Rpm);
        if (loops.TryGetValue(key, out var clip) && clip != null) return clip;
        float pitch = AircraftAudioPolicy.Pitch(60f / spec.Rpm, original.length, spec.NearRounds);
        clip = Create(original, pitch, true, spec.Rpm);
        loops[key] = clip; return clip;
    }
    internal static AudioClip Tail(AudioClip original, AircraftAudioSpec spec)
    {
        if (!AircraftThirtyTonePolicy.Applies(spec)) return original;
        try { return Create(original, 1, false, spec.Rpm); }
        finally { if (original != null) UnityEngine.Object.Destroy(original); }
    }
    private static AudioClip Create(AudioClip original, float pitch, bool loop, int rpm)
    {
        var pcm = new Il2CppStructArray<float>(original.samples * original.channels);
        if (!original.GetData(pcm, 0)) throw new InvalidOperationException("Cannot read AN/M2 tone PCM");
        float[] output = AircraftThirtyTonePolicy.Soften(pcm.ToArray(), original.channels, original.frequency, pitch, loop);
        var copy = AudioClip.Create($"ER2_ANM2_30_Mild_{rpm}_" + original.name, original.samples,
            original.channels, original.frequency, false);
        try
        {
            if (!copy.SetData(new Il2CppStructArray<float>(output), 0)) throw new InvalidOperationException("Cannot write AN/M2 tone PCM");
            AircraftAudioLifetime.ProtectOwned(copy);
            return copy;
        }
        catch { UnityEngine.Object.Destroy(copy); throw; }
    }
    internal static void Clear()
    {
        foreach (var clip in loops.Values) if (clip != null) UnityEngine.Object.Destroy(clip);
        loops.Clear();
    }
}
