namespace ERRFO;

internal readonly record struct CannonShotPlan(int Start, int Frames, int Keep, int PeakStart, int PeakFrames);
internal static class AircraftCannonLoopPolicy
{
    internal const int Rounds = 9;
    internal static CannonShotPlan Plan(float[] input, int channels, int rate, bool far, int variant)
    {
        if (channels < 1 || rate < 8000 || input.Length % channels != 0 || variant < 0 || variant >= Rounds)
            throw new ArgumentException("Invalid cannon PCM layout/variant");
        int total = input.Length / channels;
        if (total < rate * 1.1f || total > rate * 1.35f)
            throw new ArgumentException("Cannon source differs from verified nine-cycle baseline");
        int begin = (int)Math.Round((double)total * variant / Rounds);
        int end = (int)Math.Round((double)total * (variant + 1) / Rounds);
        // Near: retain the WHOLE original firing cycle at natural rate. Only
        // the last32ms release is tapered; the core is never peak-trimmed.
        // Far continues through the accepted1.10.4 algorithm below unchanged.
        if (!far)
        {
            int keepNear = end - begin - (int)MathF.Round(rate * .032f);
            int core = (int)MathF.Round(rate * .032f);
            int peakNear = Strongest(input, channels, begin, begin + keepNear, core);
            return new(begin, end - begin, keepNear, peakNear, core);
        }
        int window = (int)MathF.Round(rate * .016f),lead = (int)MathF.Round(rate * .020f);
        double sum = 0;
        for (int i = 0; i < window * channels; i++) sum += (double)input[begin * channels + i] * input[begin * channels + i];
        double maximum = sum; int peak = begin;
        int searchEnd = end - (int)MathF.Round(rate * .008f);
        for (int frame = begin + 1; frame + window <= searchEnd; frame++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                float old = input[(frame - 1) * channels + ch],next = input[(frame + window - 1) * channels + ch];
                sum += (double)next * next - (double)old * old;
            }
            if (sum > maximum) { maximum = sum; peak = frame; }
        }
        int start = Math.Max(begin, peak - lead);
        int frames = Math.Min(end - start, (int)MathF.Round(rate * .110f));
        int keep = Math.Min(frames - (int)MathF.Round(rate * .008f),
            Math.Max((int)MathF.Round(rate * (far ? .045f : .072f)), peak - start + window + lead));
        if (keep < peak - start + window) throw new ArgumentException("Peak window would be tapered");
        return new(start, frames, keep, peak, window);
    }
    internal static float Envelope(int sample, int keep, int frames)
    {
        if (sample < keep) return 1f;
        float position = Math.Clamp((sample - keep) / (float)(frames - keep - 1), 0f, 1f);
        if (position >= 1) return 0;
        float cosine = MathF.Cos(position * MathF.PI * .5f);
        return cosine * cosine;
    }
    private static int Strongest(float[] input, int channels, int begin, int end, int window)
    {
        double sum = 0;
        for (int i = 0; i < window * channels; i++) sum += (double)input[begin * channels + i] * input[begin * channels + i];
        double max = sum; int peak = begin;
        for (int frame = begin + 1; frame + window <= end; frame++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                float previous = input[(frame - 1) * channels + ch],next = input[(frame + window - 1) * channels + ch];
                sum += (double)next * next - (double)previous * previous;
            }
            if (sum > max) { max = sum; peak = frame; }
        }
        return peak;
    }
    // Whole near cycle remains present; strongest32ms core stays unmodified.
    // Smooth8ms shoulders lower its diffuse background without filtering.
    internal static float Contrast(int sample, CannonShotPlan plan, int rate, bool far)
    {
        if (far) return 1f;
        int frame = plan.Start + sample;
        int distance = Math.Max(plan.PeakStart - frame, frame - (plan.PeakStart + plan.PeakFrames - 1));
        float t = Math.Clamp(distance / MathF.Max(1, rate * .008f), 0, 1);
        return 1f - .35f * t * t * (3 - 2 * t);
    }
    internal static float[] PrepareShot(float[] input, int channels, int rate, bool far, int variant)
    {
        var plan = Plan(input, channels, rate, far, variant);
        return Render(input, channels, rate, far, plan);
    }

    internal static float[] Type98Shot(float[] input, int channels, int rate, bool far, int variant, int count)
    {
        var (pulse, plan) = Type98Pulse(input, channels, rate, far, variant, count);
        return Render(pulse, channels, rate, far, plan);
    }

    internal static (float[] Pulse, CannonShotPlan Plan) Type98Pulse(float[] input, int channels, int rate, bool far, int variant, int count)
    {
        if (channels != 2 || rate < 8000 || variant < 0 || variant >= count ||
            count != (far ? 6 : 5) || Math.Abs(input.Length / (double)channels / rate - count * .2) > .005)
            throw new ArgumentException("Type 98 donor recording changed");
        // The recording wraps through the onset, especially at distance.
        int frames = (int)Math.Round(rate * (far ? .110 : .137));
        int keep = frames - (int)Math.Round(rate * (far ? .008 : .032));
        int total = input.Length / channels;
        int start = (int)Math.Round(total * (double)variant / count - rate * .012);
        var pulse = new float[frames * channels];
        for (int i = 0; i < frames; i++)
        {
            int j = (start + i + total) % total;
            float ramp = Math.Min(1f, i / (rate * .001f));
            for (int c = 0; c < channels; c++) pulse[i * channels + c] = input[j * channels + c] * ramp;
        }
        int core = (int)Math.Round(rate * .032);
        return (pulse, new(0, frames, keep, Strongest(pulse, channels, 0, keep, core), core));
    }

    private static float[] Render(float[] input, int channels, int rate, bool far, CannonShotPlan plan)
    {
        var output = new float[plan.Frames * channels];
        for (int sample = 0; sample < plan.Frames; sample++)
        {
            float gain = Envelope(sample, plan.Keep, plan.Frames) * Contrast(sample, plan, rate, far);
            for (int channel = 0; channel < channels; channel++)
                output[sample * channels + channel] = input[(plan.Start + sample) * channels + channel] * gain;
        }
        return output;
    }
}
