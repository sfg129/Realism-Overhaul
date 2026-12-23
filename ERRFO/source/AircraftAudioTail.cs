using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class AircraftAudioTail
{
    // All offsets refer to the source recording, never to the weapon RPM.
    // M2 has two isolated knocks at 805 and 915 ms. Join the quiet decays
    // around them instead of losing everything after the first 760 ms.
    internal static float[] Prepare(float[] data, int channels, int frequency, AircraftTailWindow window)
    {
        int frames = data.Length / channels;
        int At(float seconds) => (int)MathF.Round(seconds * frequency) - window.StartSample(frequency);
        if (window.Clip == "M2Browning_Fire_End" && window.End > .76f)
        {
            int left = At(.680f), right = At(1.030f), blend = At(.760f) - left;
            if (left < 0 || blend < 2 || right + blend >= frames)
                throw new CompatibilityMismatchException("M2 tail length changed");
            for (int i = left; i < frames - (right - left); i++)
            {
                float t = Math.Min(1f, (float)(i - left) / (blend - 1));
                for (int c = 0; c < channels; c++)
                {
                    int k = i * channels + c;
                    data[k] = (1 - t) * data[k] + t * data[k + (right - left) * channels];
                }
            }
            frames -= right - left;
            Array.Resize(ref data, frames * channels);
        }
        for (int i = 0; i < frames; i++)
        {
            float gain = window.Fade(i, frames, frequency);
            for (int c = 0; c < channels; c++) data[i * channels + c] *= gain;
        }
        return data;
    }

    private readonly record struct TailKey(IntPtr Original, AircraftTailWindow Window, bool CannonMono);
    private static readonly Dictionary<TailKey, AudioClip> tailCache = new();
    private static readonly HashSet<IntPtr> sharedTails = new();

    internal static bool IsShared(AudioClip? clip) => clip != null && sharedTails.Contains(clip.Pointer);

    internal static void Clear()
    {
        foreach (var clip in tailCache.Values)
            if (clip != null) UnityEngine.Object.Destroy(clip);
        tailCache.Clear();
        sharedTails.Clear();
    }

    // Create one residual clip per distance/group, shared by its barrel voices.
    // The distributed mod contains no copied game audio. Crop only the original
    // tail; NEVER transform or offset the original firing loop.
    internal static AudioClip Create(AudioClip original, AircraftTailWindow window, bool cannonMono = true)
    {
        if (original == null)
            throw new CompatibilityMismatchException("Aircraft tail differs from verified audio baseline");
        var key = new TailKey(original.Pointer, window, cannonMono);
        if (tailCache.TryGetValue(key, out var cached) && cached != null)
            return cached;
        string name = original.name;
        int channels = original.channels,frequency = original.frequency,samples = original.samples;
        if (name != window.Clip || channels < 1)
            throw new CompatibilityMismatchException("Aircraft tail differs from verified audio baseline");
        int start = window.StartSample(frequency);
        int frames = window.Frames(frequency, samples);
        if (frames <= 0) throw new InvalidOperationException("Aircraft residual tail window is empty");
        var pcm = new Il2CppStructArray<float>(frames * channels);
        if (!original.GetData(pcm, start)) throw new InvalidOperationException("Cannot read Aircraft residual tail PCM");
        bool needsM2Splice = window.Clip == "M2Browning_Fire_End" && window.End > .76f;
        bool needsMono = cannonMono && (name is "FLAK38_Fire_End" or "Dist_Flak38_440RPM_Tail" or "Type96AA_Fire_End" or "Dist_Type96AA_300RPM_Tail");
        Il2CppStructArray<float> upload;
        if (!needsM2Splice && !needsMono)
        {
            for (int i = 0; i < frames; i++)
            {
                float gain = window.Fade(i, frames, frequency);
                if (gain == 1f) continue;
                int row = i * channels;
                for (int c = 0; c < channels; c++) pcm[row + c] *= gain;
            }
            upload = pcm;
        }
        else
        {
            float[] output = Prepare(pcm.ToArray(), channels, frequency, window);
            frames = output.Length / channels;
            if (needsMono) { output = AircraftSpatialPcm.Mono(output, channels); channels = 1; }
            upload = new Il2CppStructArray<float>(output);
        }
        var result = AudioClip.Create("ER2_Aircraft_Residual_" + name, frames, channels, frequency, false);
        try
        {
            if (!result.SetData(upload, 0)) throw new InvalidOperationException("Cannot write Aircraft residual tail PCM");
            tailCache[key] = result;
            sharedTails.Add(result.Pointer);
            return result;
        }
        catch { UnityEngine.Object.Destroy(result); throw; }
    }
}
