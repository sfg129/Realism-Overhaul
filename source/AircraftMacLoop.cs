using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
namespace ERRFO;
internal static class AircraftMacLoop
{
    private static readonly Dictionary<(IntPtr,int),AudioClip> loops=new();
    internal static AudioClip Create(AudioClip source,int rpm)
    {
        var key=(source.Pointer,rpm);
        if(loops.TryGetValue(key,out var ready)&&ready!=null)return ready;
        var input=new Il2CppStructArray<float>(source.samples*source.channels);
        if(!source.GetData(input,0))throw new InvalidOperationException("Cannot read original MAC31 report");
        var pcm=AircraftMacLoopPolicy.Create(input.ToArray(),source.channels,source.frequency,rpm);
        var clip=AudioClip.Create("ER2_MAC1934_"+rpm+"_"+source.name,pcm.Length/source.channels,source.channels,source.frequency,false);
        if(!clip.SetData(new Il2CppStructArray<float>(pcm),0)){UnityEngine.Object.Destroy(clip);throw new InvalidOperationException("Cannot prepare MAC1934 complete loop");}
        AircraftAudioLifetime.ProtectOwned(clip);
        loops[key]=clip;return clip;
    }
    internal static void Clear(){foreach(var clip in loops.Values)if(clip!=null)UnityEngine.Object.Destroy(clip);loops.Clear();}
}
