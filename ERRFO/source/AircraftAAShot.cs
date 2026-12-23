using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// A quad native volley emits one finite loop pulse, never the remainder of
// the multi-shot recording. The already prepared clean tail is retained.
internal static class AircraftAAShot
{
    internal static AudioClip[] Create(AudioClip original, int rounds, int rpm)
    {
        var native = new Il2CppStructArray<float>(original.samples * original.channels);
        if (!original.GetData(native,0)) throw new InvalidOperationException("Cannot read AA loop");
        var input=native.ToArray(); var clips=new AudioClip[AircraftCannonLoopPolicy.Rounds];
        try
        {
            for (int v=0;v<clips.Length;v++)
            {
                var output=Prepare(input, original.channels, original.frequency, rounds, rpm, v);
                var clip=AudioClip.Create("ER2_AAFirstPulse_"+v+"_"+original.name,output.Length/original.channels,original.channels,original.frequency,false);
                clips[v]=clip;
                if(!clip.SetData(new Il2CppStructArray<float>(output),0)) throw new InvalidOperationException("Cannot write AA pulse");
            }
            return clips;
        }
        catch { foreach(var c in clips) if(c!=null) UnityEngine.Object.Destroy(c); throw; }
    }
    internal static float[] Prepare(float[] input,int channels,int frequency,int rounds,int rpm,int variant)
    {
        int frames=input.Length/channels;
        if(channels<1||frames<rounds||rpm<=0||rounds<1) throw new ArgumentException("Invalid AA PCM");
        double cycle=(double)frames/rounds;
        int center=(int)((variant%rounds)*cycle);
        // Find the quiet boundary around the nominal cycle boundary. Searching
        // only 20% of a cycle prevents crossing into the adjacent transient.
        int radius=(int)(cycle*.20),best=center; double low=double.PositiveInfinity;
        int window=Math.Max(1,frequency/1000);
        for(int f=center-radius;f<=center+radius;f++)
        {
            double energy=0;
            for(int k=0;k<window;k++)for(int ch=0;ch<channels;ch++)
            { float a=input[(((f+k)%frames+frames)%frames)*channels+ch];energy+=a*a; }
            if(energy<low){low=energy;best=f;}
        }
        int count=(int)Math.Round(frequency*60d/rpm);var output=new float[count*channels];
        for(int f=0;f<count;f++)
        {
            double at=best+f*cycle/count;int left=(int)Math.Floor(at);float t=(float)(at-left);
            float fade=MathF.Min(1,MathF.Min(f/(frequency*.001f),(count-1-f)/(frequency*.003f)));
            for(int ch=0;ch<channels;ch++)
            { float a=input[((left%frames+frames)%frames)*channels+ch],b=input[(((left+1)%frames+frames)%frames)*channels+ch];output[f*channels+ch]=(a+(b-a)*t)*fade; }
        }
        return output;
    }
}
