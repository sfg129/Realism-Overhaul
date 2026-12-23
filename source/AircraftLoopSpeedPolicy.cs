namespace ERRFO;

internal static class AircraftLoopSpeedPolicy
{
    // Whole-recording speed change only. It avoids Unity's pitch=3 ceiling on
    // the original520rpm distant loop at1650/1800. No attack extraction/mixing.
    internal static float[] DoubleSpeed(float[] input, int channels)
    {
        if (channels <= 0 || input.Length % channels != 0 || input.Length < channels * 2)
            throw new ArgumentException("Invalid complete loop PCM");
        int frames = input.Length / channels / 2;
        var output = new float[frames * channels];
        for (int i = 0; i < frames; i++)
            Array.Copy(input, i * 2 * channels, output, i * channels, channels);
        return output;
    }
}
