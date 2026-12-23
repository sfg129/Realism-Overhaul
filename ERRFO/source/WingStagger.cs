namespace ERRFO;

// No coroutine/thread/wait: this queue only releases already requested rounds.
// Cycle deadlines advance at the original cadence; phase is drawn once per burst.
internal sealed class WingStagger
{
    internal readonly int[][] Pairs;
    internal readonly double[] Phase, Due;
    internal readonly bool[] Active;
    internal readonly double MinGap, MaxGap;
    private readonly bool[] pending;
    internal bool Initialized { get; private set; }
    internal double CycleTime, DspBase;
    internal int ActiveCount { get {int count=0;foreach(bool value in Active)if(value)count++;return count;} }
    internal bool HasPending { get {foreach(bool value in pending)if(value)return true;return false;} }
    internal int Cycles;
    internal static bool Applies(AircraftVolleySpec spec)
        => !spec.PairedPress && !spec.AlternatingSingle && spec.Barrels > 1 && (spec == AircraftVolleyPolicy.MaximQuad
            || AircraftVolleyPolicy.Profiles.Any(p => p.Spec == spec && AircraftVolleyPolicy.DelayPlane(p.Plane)));
    // Finish already-started volleys, including non-alternating twin30mm
    // cannons. Rockets and alternating37/45mm guns retain their own rules.
    internal static bool CompleteOnRelease(AircraftVolleySpec spec)
        => Applies(spec);
    internal static (double Min, double Max) Interval(AircraftVolleySpec spec)
        => spec == AircraftVolleyPolicy.MaximQuad ? (.015, .030)
        : AircraftVolleyPolicy.Profiles.Any(p => p.Spec == spec && AircraftVolleyPolicy.GermanDelayPlane(p.Plane))
            ? (.002, .010) : (.005, .015);
    internal WingStagger(float[] lateral, double minGap = .005, double maxGap = .015, bool individual = false)
    {
        if (lateral.Length < 2 || lateral.Length > 16 || lateral.Any(x => !float.IsFinite(x)))
            throw new ArgumentException("Unexpected wing gun layout");
        if (!double.IsFinite(minGap) || !double.IsFinite(maxGap) || minGap < 0 || maxGap < minGap)
            throw new ArgumentException("Invalid firing phase interval");
        MinGap = minGap; MaxGap = maxGap;
        var left = Enumerable.Range(0, lateral.Length).Where(i => lateral[i] < 0).OrderBy(i => Math.Abs(lateral[i])).ToArray();
        var right = Enumerable.Range(0, lateral.Length).Where(i => lateral[i] > 0).OrderBy(i => Math.Abs(lateral[i])).ToArray();
        if (individual || lateral.Length == 2)
            Pairs = Enumerable.Range(0, lateral.Length).OrderBy(i => Math.Abs(lateral[i])).Select(i => new[] { i }).ToArray();
        else if (left.Length == lateral.Length / 2 && right.Length == left.Length && lateral.Length % 2 == 0
            && left.Zip(right, (l, r) => Math.Abs(lateral[l] + lateral[r]) <= .1f).All(x => x))
            Pairs = left.Zip(right, (l, r) => new[] { l, r }).ToArray();
        else // Nose/turret asymmetric layouts: stagger real barrels individually.
            Pairs = Enumerable.Range(0, lateral.Length).OrderBy(i => Math.Abs(lateral[i])).Select(i => new[] { i }).ToArray();
        Phase = new double[Pairs.Length]; Due = new double[Pairs.Length];
        pending = new bool[Pairs.Length]; Active = new bool[lateral.Length];
    }
    internal void Begin(double cycleTime, double dspBase, int[] active, Func<double> random)
    {
        if (HasPending) throw new InvalidOperationException("Previous firing batches were not serviced");
        if (!Initialized)
        {
            Phase[0] = 0;
            for (int i = 1; i < Phase.Length; i++)
                Phase[i] = Phase[i - 1] + MinGap + Math.Clamp(random(), 0, 1) * (MaxGap - MinGap);
            Initialized = true;
        }
        Array.Clear(Active, 0, Active.Length);
        foreach (int i in active) Active[i] = true;
        CycleTime = cycleTime; DspBase = dspBase; Cycles++;
        for (int i = 0; i < Pairs.Length; i++)
        { Due[i] = cycleTime + Phase[i]; pending[i]=false;foreach(int b in Pairs[i])if(Active[b]){pending[i]=true;break;} }
    }
    internal bool TakeDue(double now, out int pair)
    {
        pair = -1;
        for (int i = 0; i < pending.Length; i++)
            if (pending[i] && now >= Due[i]) { pending[i] = false; pair = i; return true; }
        return false;
    }
    internal void Cancel()
    {
        Array.Clear(pending, 0, pending.Length);
        Array.Clear(Active, 0, Active.Length);
        Initialized = false;
    }
}
