using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class CrusaderCannonSound
{
    internal static AudioClip[] Create(AudioClip loop, AudioClip residual)
    {
        bool type98 = loop.name == "Type96AA_Fire_Loop";
        if ((!type98 && loop.name != "FLAK38_Fire_Loop") || residual.channels != loop.channels || residual.frequency != loop.frequency)
            throw new CompatibilityMismatchException("Crusader cannon audio layout changed");
        var loopData = new Il2CppStructArray<float>(loop.samples * loop.channels);
        var tailData = new Il2CppStructArray<float>(residual.samples * residual.channels);
        if (!loop.GetData(loopData, 0) || !residual.GetData(tailData, 0))
            throw new InvalidOperationException("Cannot read Crusader cannon audio");
        var input = loopData.ToArray(); var tail = tailData.ToArray();
        var clips = new AudioClip[type98 ? 5 : AircraftCannonLoopPolicy.Rounds];
        try
        {
            for (int i = 0; i < clips.Length; i++)
            {
                var pcm = CrusaderCannonSoundPolicy.Prepare(input, tail, loop.channels, loop.frequency, i, type98);
                var clip = clips[i] = AudioClip.Create("ERRFO_Crusader20_Shot_" + i, pcm.Length / loop.channels, loop.channels, loop.frequency, false);
                if (!clip.SetData(new Il2CppStructArray<float>(pcm), 0))
                    throw new InvalidOperationException("Cannot write Crusader cannon audio");
            }
            return clips;
        }
        catch { foreach (var clip in clips) if (clip != null) UnityEngine.Object.Destroy(clip); throw; }
    }
}
