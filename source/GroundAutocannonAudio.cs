using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class GroundAutocannonAudio
{
    private sealed record Bank(AudioClip Near, AudioClip Far, AudioClip? Start, AudioClip? Tail, AudioClip? FarTail);
    private static readonly Dictionary<(string Weapon, int Rpm, int Barrels), Bank> banks = new();
    private static readonly HashSet<(string Weapon, int Rpm, int Barrels)> failed = new();
    internal static void Apply(TurretWeapon weapon)
    {
        if(!SoundOverride.Enabled)return;
        var data = weapon.data;
        if (data == null || !GroundAutocannonPcm.Matches(data.name, weapon.roundPerMinute)) return;
        // One combined recording serves the entire quad. Reapply from the
        // asset after ApplyData, never multiply the already adjusted instance.
        bool multi = data.name == "TWD_Flak38AA_mag20_multi";
        if (multi) weapon.fireSoundVolume = Math.Clamp(data.fireSoundVolume * 1.5f, 0f, 1f);
        int barrels = data.name == "TWD_Type96AA_mag15_x3" ? weapon.firePosMulti?.Length ?? 0 : 1;
        var key = (data.name, weapon.roundPerMinute, barrels);
        if (failed.Contains(key)) return;
        if (!banks.TryGetValue(key, out var bank))
        {
            var made = new List<AudioClip>();
            try
            {
                bool type96 = data.name == "TWD_Type96AA_mag15_x3";
                string nearName = type96 ? "Type96AA_Fire_Loop" : multi ? "FLAK38_Fire_Loop_Multi" : "FLAK38_Fire_Loop";
                string farName = type96 ? "Dist_Type96AA_300RPM_Loop" : "Dist_Flak38_440RPM_Loop";
                var original=SoundOverride.Native(weapon);
                var near = original.Loop; var far = original.FarLoop;
                if (near == null || far == null || near.name != nearName || far.name != farName)
                    throw new CompatibilityMismatchException("Native cannon recording changed; retaining current audio");
                float expectedNear = type96 ? 1.00002f : multi ? .805708f : 1.229479f;
                float expectedFar = type96 ? 1.199979f : 1.227104f;
                if (MathF.Abs(near.length - expectedNear) > .015f || MathF.Abs(far.length - expectedFar) > .015f)
                    throw new CompatibilityMismatchException("Native cannon recording length changed; retaining current audio");
                // Type96: five near / six far reports; match the combined
                // alternating rate of all three barrels (200 each =600 total).
                // Single KwK: nine reports. Multi uses a layered native recording;
                // speed its complete texture up15%, preserving its relative layers.
                float loopRpm = type96 ? GroundAutocannonPcm.AlternatingRpm(key.Item2, barrels) : key.Item2;
                float nearSeconds = type96 ? 5 * 60f / loopRpm : multi ? near.length / 1.15f : 9 * 60f / key.Item2;
                float farSeconds = type96 ? 6 * 60f / loopRpm : multi ? far.length / 1.15f : 9 * 60f / key.Item2;
                var n = Make(near, nearSeconds, made, multi); var f = Make(far, farSeconds, made);
                AudioClip? start = original.Start == null ? null : Make(original.Start,
                    original.Start.length * nearSeconds / near.length, made, multi);
                bank = new(n, f, start, SoundOverride.Optional(original.End), SoundOverride.Optional(original.FarEnd)); banks.Add(key, bank);
                SoundOverride.NativeReport(n);
                Compatibility.Report("GroundCannonAudio", data.name, "APPLIED", $"rpm={key.Item2};barrels={barrels};loopRpm={loopRpm};near={nearSeconds:F4}s;far={farSeconds:F4}s;whole recording;native tails");
            }
            catch (Exception e)
            {
                foreach (var clip in made) UnityEngine.Object.Destroy(clip);
                failed.Add(key); Compatibility.Error("GroundCannonAudio", data.name, e); return;
            }
        }
        if (weapon.fireSound_loop?.Pointer == bank.Near.Pointer && weapon.fireSound_distance_loop?.Pointer == bank.Far.Pointer) return;
        weapon.fireSound_loop = bank.Near; weapon.fireSound_distance_loop = bank.Far; weapon.fireSound_start = bank.Start;
        weapon.fireSound_tail = bank.Tail; weapon.fireSound_distance_tail = bank.FarTail;
    }
    private static AudioClip Make(AudioClip source, float seconds, List<AudioClip> made, bool quadNear = false)
    {
        AircraftAudioLifetime.RetainSource(source); source.LoadAudioData();
        var input = new Il2CppStructArray<float>(checked(source.samples * source.channels));
        if (!source.GetData(input, 0)) throw new InvalidOperationException("Cannot read cannon loop: " + source.name);
        var pcm = GroundAutocannonPcm.Resample(input.ToArray(), source.channels, source.frequency, seconds);
        if (quadNear) GroundAutocannonPcm.QuadPresence(pcm, source.channels, source.frequency, source.name=="FLAK38_Fire_Loop_Multi");
        var clip = AudioClip.Create("ERRFO_GroundRate_" + seconds.ToString("F4") + "_" + source.name,
            pcm.Length / source.channels, source.channels, source.frequency, false);
        made.Add(clip);
        if (!clip.SetData(new Il2CppStructArray<float>(pcm), 0)) throw new InvalidOperationException("Cannot write cannon loop");
        AircraftAudioLifetime.ProtectOwned(clip); return clip;
    }
    internal static void Clear()
    {
        foreach (var bank in banks.Values)
            foreach (var clip in new[] { bank.Near, bank.Far, bank.Start })
                if (clip != null) UnityEngine.Object.Destroy(clip);
        banks.Clear(); failed.Clear();
    }
}
