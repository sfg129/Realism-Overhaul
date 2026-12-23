namespace ERRFO;

// Gentle shelf, not a low-pass cutoff: high frequencies retain71% amplitude.
// Process the full recording and both stereo channels independently.
internal static class AircraftThirtyTonePolicy
{
    internal const float OutputCornerHz = 3500f;
    internal const float HighGain = .7079458f; // -3dB; one additional dB vs previous version
    internal static bool Applies(AircraftAudioSpec spec)
        => !spec.NativeLoop && spec.Weapon == "TWD_Browning30Cal_multi" && spec.Rpm is 1000 or 1200;
    internal static float[] Soften(float[] input, int channels, int frequency, float playbackPitch, bool loop)
    {
        if (channels < 1 || input.Length == 0 || input.Length % channels != 0 || frequency < 8000
            || !float.IsFinite(playbackPitch) || playbackPitch <= 0 || input.Any(x => !float.IsFinite(x)))
            throw new ArgumentException("Invalid AN/M2 tone source");
        float corner = Math.Clamp(OutputCornerHz / playbackPitch, 100, frequency * .4f);
        double memory = Math.Exp(-2 * Math.PI * corner / frequency);
        var low = new double[channels];
        if (loop)
            // Warm the circular filter state using one complete recording.
            // A second pass produces seamless loop boundaries, without crops.
            for (int i = 0; i < input.Length; i++)
                low[i % channels] = memory * low[i % channels] + (1 - memory) * input[i];
        var output = new float[input.Length];
        for (int i = 0; i < input.Length; i++)
        {
            int ch = i % channels;
            low[ch] = memory * low[ch] + (1 - memory) * input[i];
            output[i] = (float)(HighGain * input[i] + (1 - HighGain) * low[ch]);
        }
        if (!loop)
            for (int ch = 0; ch < channels; ch++)
            { output[ch] = 0; output[output.Length - channels + ch] = 0; }
        return output;
    }
}
