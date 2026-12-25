using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// The infantry player cannot set per-loop pitch like the aircraft mixer.
// Bake one complete period into private clips, shared only by Stinger instances.
[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.Awake))]
internal static class StingerAudio
{
    private const string Donor = "assets/er2 assets/prefabs/vehicles/planes/p40c.prefab";
    private static readonly AircraftAudioSpec Single = AircraftAudioPolicy.Thirty with { Barrels = 1 };
    private static AudioClip[]? clips;
    private static bool warned;
    private static readonly HashSet<IntPtr> stingers=new();

    // Match the infantry M1919 start/loop RMS after filtering and resampling.
    // Both near recordings already peak at full scale. Lift the midrange of
    // the amplitude curve while leaving zero and full-scale samples unchanged.
    private const float StartLift = .11747f, LoopLift = .27760f;
    // M1919 520 loop RMS / resampled 1100 loop RMS. Keep the far tail relative.
    private const float FarGain = .84611f;

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(GenericGun __instance)
    {
        if(__instance.item_id!="an_m2_stinger"){stingers.Remove(__instance.Pointer);return;}
        stingers.Add(__instance.Pointer);
        Apply(__instance,false);
    }
    internal static void Apply(GenericGun __instance,bool playback)
    {
        if (!stingers.Contains(__instance.Pointer))return;
        try
        {
            if (clips == null || clips.Any(c => c == null))
            {
                if(playback && warned)return;
                if(clips!=null)Release(clips);
                clips=null;
                clips = Build(__instance);
            }
            if(playback && __instance.audioSource is {} source && source!=null && (source.mute||source.outputAudioMixerGroup!=null))
                SoundOverride.Isolate(source);
            __instance.fireSound_start = clips[0];
            __instance.fireSound_loop = clips[1];
            __instance.fireSound_tail = clips[2];
            __instance.fireSound_distance_loop = clips[3];
            __instance.fireSound_distance_tail = clips[4];
        }
        catch (Exception e)
        {
            if (!warned) Plugin.Logger.LogWarning("Stinger audio unavailable: " + e.Message);
            warned = true;
        }
    }

    private static AudioClip[] Build(GenericGun gun)
    {
        var source = AircraftAudioAssets.ThirtyNearLoop();
        var far = AircraftAudioAssets.FindLoaded("Dist_MG_1100RPM_Loop", Donor);
        var farTail = AircraftAudioAssets.FindLoaded("Dist_MG_1100RPM_Tail", Donor);
        var near = AircraftThirtyTone.Loop(source, Single);
        // Infantry playback already switches to the end clip on release.
        // Aircraft residuals discard the first 200/400 ms and assume that
        // multiple other voices cover the transition. Keep the whole decay
        // at original pitch for a single infantry gun, including one tap.
        var result = new AudioClip[5];
        try
        {
            float nearPitch = AircraftAudioPolicy.Pitch(60f / Single.Rpm, source.length, Single.NearRounds);
            result[0] = Copy(SoundOverride.Original("M1919 Browning_Fire_Start",gun.fireSound_start), nearPitch, lift: StartLift);
            result[1] = Copy(near, nearPitch, lift: LoopLift);
            result[2] = Copy(SoundOverride.Original("M1919 Browning_Fire_End",gun.fireSound_tail), 1f);
            result[3] = Copy(far, AircraftAudioPolicy.Pitch(60f / Single.Rpm, far.length, Single.FarRounds), FarGain);
            result[4] = Copy(farTail, 1f, FarGain);
            return result;
        }
        catch { Release(result); throw; }
    }

    internal static float[] Render(float[] input, int channels, float pitch, float gain = 1f, float lift = 0f)
    {
        if (channels < 1 || input.Length < channels || input.Length % channels != 0 ||
            !float.IsFinite(pitch) || pitch <= 0) throw new ArgumentException("Invalid Stinger audio");
        int frames = input.Length / channels;
        int count = Math.Max(1, (int)Math.Round(frames / (double)pitch));
        var output = new float[checked(count * channels)];
        // Average the source interval when speeding up. Preserve channel separation.
        for (int i = 0; i < count; i++)
        {
            double start = (double)i * frames / count, end = (double)(i + 1) * frames / count;
            for (int j = (int)start; j < end; j++)
            {
                float weight = gain * (float)((Math.Min(end, j + 1) - Math.Max(start, j)) / (end - start));
                for (int c = 0; c < channels; c++) output[i * channels + c] += input[j * channels + c] * weight;
            }
        }
        if (lift > 0)
            for (int i = 0; i < output.Length; i++)
            {
                float x = Math.Clamp(output[i], -1f, 1f);
                output[i] = x + lift * x * (1f - x * x);
            }
        return output;
    }

    private static AudioClip Copy(AudioClip source, float pitch, float gain = 1f, float lift = 0f)
    {
        int channels = source.channels;
        var pcm = new Il2CppStructArray<float>(source.samples * channels);
        if (!source.GetData(pcm, 0)) throw new InvalidOperationException("Cannot read " + source.name);
        var output = Render(pcm.ToArray(), channels, pitch, gain, lift);
        var clip = AudioClip.Create("ERRFO_Stinger_" + source.name, output.Length / channels, channels, source.frequency, false);
        try
        {
            if (!clip.SetData(new Il2CppStructArray<float>(output), 0)) throw new InvalidOperationException("Cannot write Stinger audio");
            AircraftAudioLifetime.ProtectOwned(clip);
            return clip;
        }
        catch { UnityEngine.Object.Destroy(clip); throw; }
    }

    private static void Release(AudioClip[] bank)
    {
        foreach (var clip in bank) if (clip != null) UnityEngine.Object.Destroy(clip);
    }
    internal static void Clear()
    {
        stingers.Clear();
        if (clips != null) Release(clips);
        clips = null;
    }
}

[HarmonyPatch(typeof(GenericGun),nameof(GenericGun.PlayFireSound))]
internal static class StingerPlayback
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(GenericGun __instance)=>StingerAudio.Apply(__instance,true);
}
