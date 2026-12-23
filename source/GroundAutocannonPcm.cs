namespace ERRFO;
internal static class GroundAutocannonPcm
{
    // Restore the attack of the layered Flak recording after rate conversion.
    // Process each channel once at bank creation. Prime the loop from its own
    // end, so the filter has the same history on both sides of the splice.
    internal static void QuadPresence(float[] pcm, int channels, int rate, bool loop)
    {
        float alpha = 1f - MathF.Exp(-2f * MathF.PI * 1600f / rate);
        int warm = loop ? Math.Min(pcm.Length / channels, rate / 200) : 0;
        for (int c = 0; c < channels; c++)
        {
            float low = 0;
            for (int i = pcm.Length - warm * channels + c; i < pcm.Length; i += channels)
                low += alpha * (pcm[i] - low);
            for (int i = c; i < pcm.Length; i += channels)
            {
                float x = pcm[i];
                low += alpha * (x - low);
                float y = x + .88f * (x - low);
                float excess = MathF.Abs(y) - .84f;
                pcm[i] = excess <= 0 ? y : MathF.CopySign(.84f + .15f * MathF.Tanh(excess / .15f), y);
            }
        }
    }
    // Native alternating barrels: max(60/rpm, barrels*60/2200)/barrels
    // seconds between reports. The rate field is per barrel, not per mount.
    internal static float AlternatingRpm(int rpm, int barrels)
    {
        if (rpm <= 0 || barrels <= 0 || barrels > 64)
            throw new ArgumentException("Invalid alternating cannon layout");
        return Math.Min((float)rpm * barrels, 2200f);
    }
    internal static bool Matches(string name, int rpm) =>
        name == "TWD_Type96AA_mag15_x3" && rpm == 200 ||
        name is "TWD_Flak38AA_mag20_multi" or "TWD_Flak38AA_mag20" && rpm == 450;
    internal static float[] Resample(float[] input, int channels, int rate, float seconds)
    {
        if (channels < 1 || channels > 8 || rate < 8000 || !float.IsFinite(seconds) || seconds <= 0 || seconds > 10
            || input.Length % channels != 0 || input.Length < channels * 2)
            throw new ArgumentException("Invalid complete cannon recording");
        int sourceFrames = input.Length / channels,frames = checked((int)Math.Round(rate * (double)seconds));
        var output = new float[checked(frames * channels)];
        for (int i = 0; i < frames; i++)
        {
            double position = i * (double)sourceFrames / frames;
            int left = (int)position,right = Math.Min(left + 1, sourceFrames - 1);
            float f = (float)(position - left);
            for (int c = 0; c < channels; c++)
                output[i * channels + c] = input[left * channels + c] * (1 - f) + input[right * channels + c] * f;
        }
        return output;
    }
}
