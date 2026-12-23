using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class AircraftCannonLoop
{
    internal static AudioClip[] CreateShots(AudioClip original, bool far, bool mono, bool type98)
    {
        string expected = type98 ? (far ? "Dist_Type96AA_300RPM_Loop" : "Type96AA_Fire_Loop")
            : far ? "Dist_Flak38_440RPM_Loop" : "FLAK38_Fire_Loop";
        if (original == null || original.name != expected)
            throw new CompatibilityMismatchException("Cannon recording differs from verified baseline");
        var native = new Il2CppStructArray<float>(original.samples * original.channels);
        if (!original.GetData(native, 0)) throw new InvalidOperationException("Cannot read cannon attack PCM");
        float[] input = native.ToArray();
        int count = type98 ? (far ? 6 : 5) : AircraftCannonLoopPolicy.Rounds;
        var clips = new AudioClip[count];
        try
        {
            for (int variant = 0; variant < clips.Length; variant++)
            {
                var output = type98
                    ? AircraftCannonLoopPolicy.Type98Shot(input, original.channels, original.frequency, far, variant, count)
                    : AircraftCannonLoopPolicy.PrepareShot(input, original.channels, original.frequency, far, variant);
                int channels=original.channels;
                if(mono){output=AircraftSpatialPcm.Mono(output,channels);channels=1;}
                var clip = AudioClip.Create("ER2_CannonShot_" + variant + "_" + expected, output.Length/channels,
                    channels, original.frequency, false);
                clips[variant] = clip;
                if (!clip.SetData(new Il2CppStructArray<float>(output), 0))
                    throw new InvalidOperationException("Cannot write cannon attack PCM");
            }
            return clips;
        }
        catch
        {
            foreach (var clip in clips) if (clip != null) UnityEngine.Object.Destroy(clip);
            throw;
        }
    }
}
