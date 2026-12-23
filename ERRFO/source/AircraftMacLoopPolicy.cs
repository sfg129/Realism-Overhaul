namespace ERRFO;

// Periodic overlap-add of MAC31's clean single report. Keep its original
// time scale and first180ms, including the dominant23ms peak; don't pitch
// the individual attack or loop the long silent remainder of the source.
internal static class AircraftMacLoopPolicy
{
    internal const int Rounds = 8;
    internal const float BodySeconds = .18f;
    internal static float[] Create(float[] pcm, int channels, int frequency, int rpm)
    {
        if(channels<1 || frequency<1 || rpm<1 || pcm.Length<channels*frequency/4)
            throw new ArgumentException("MAC31 single-shot PCM unavailable");
        int frames=(int)Math.Round(frequency*60d/rpm*Rounds);
        int body=Math.Min(pcm.Length/channels,(int)Math.Round(frequency*BodySeconds));
        int fade=(int)Math.Round(frequency*.025);
        float[] output=new float[frames*channels];
        for(int shot=0;shot<Rounds;shot++)
        {
            int start=(int)Math.Round(shot*frequency*60d/rpm);
            for(int frame=0;frame<body;frame++)
            {
                float gain=Math.Min(1f,(body-1-frame)/(float)fade);
                for(int c=0;c<channels;c++) output[((start+frame)%frames)*channels+c]+=pcm[frame*channels+c]*gain;
            }
        }
        float peak=output.Max(x=>MathF.Abs(x));
        float scale=peak>.95f?.95f/peak:1f;
        for(int i=0;i<output.Length;i++)output[i]*=scale;
        return output;
    }
}
