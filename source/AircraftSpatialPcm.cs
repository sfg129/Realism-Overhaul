namespace ERRFO;

internal static class AircraftSpatialPcm
{
    // A physical muzzle is a point source. Recorded stereo width must not
    // compete with the world-space left/right position of that muzzle.
    internal static float[] Mono(float[] input,int channels)
    {
        if(channels<1||input.Length%channels!=0)throw new ArgumentException("Invalid PCM channels");
        if(channels==1)return input;
        var mono=new float[input.Length/channels];
        for(int frame=0;frame<mono.Length;frame++)
        {
            double sum=0;for(int ch=0;ch<channels;ch++)sum+=input[frame*channels+ch];
            mono[frame]=(float)(sum/channels);
        }
        return mono;
    }
}
