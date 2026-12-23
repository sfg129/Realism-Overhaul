namespace ERRFO;

internal static class CrusaderCannonSoundPolicy
{
    internal const string Family = "Crusader20";

    // Keep the aircraft cannon's complete attack, then crossfade into a
    // clean residual (no further firing pulses). Each shot owns its release;
    // trigger release and subsequent rounds must not restart or cut it off.
    internal static float[] Prepare(float[] loop, float[] residual, int channels, int rate, int variant, bool type98 = false)
    {
        CannonShotPlan plan;
        if (type98) (loop, plan) = AircraftCannonLoopPolicy.Type98Pulse(loop, channels, rate, false, variant, 5);
        else plan = AircraftCannonLoopPolicy.Plan(loop, channels, rate, false, variant);
        int extra = (int)MathF.Round(rate * .5f);
        int start = plan.Keep,releaseFrames = plan.Frames + extra - start;
        if (residual.Length < releaseFrames * channels)
            throw new ArgumentException("Crusader cannon residual is too short");
        var output = new float[(plan.Frames + extra) * channels];
        float peak = 1;
        for (int frame = 0; frame < output.Length / channels; frame++)
        {
            float coreGain = frame < plan.Frames
                ? AircraftCannonLoopPolicy.Envelope(frame, plan.Keep, plan.Frames)
                    * AircraftCannonLoopPolicy.Contrast(frame, plan, rate, false) : 0;
            int release = frame - start;
            float tailGain = release < 0 ? 0 : 2f
                * (1 - (frame < plan.Frames ? AircraftCannonLoopPolicy.Envelope(frame, plan.Keep, plan.Frames) : 0))
                * AircraftCannonLoopPolicy.Envelope(release, releaseFrames / 3, releaseFrames);
            for (int ch = 0; ch < channels; ch++)
            {
                float sample = (frame < plan.Frames ? loop[(plan.Start + frame) * channels + ch] * coreGain : 0)
                    + (release >= 0 ? residual[release * channels + ch] * tailGain : 0);
                output[frame * channels + ch] = sample;
                peak = MathF.Max(peak, MathF.Abs(sample));
            }
        }
        if (peak > 1) for (int i = 0; i < output.Length; i++) output[i] /= peak;
        return output;
    }
}
