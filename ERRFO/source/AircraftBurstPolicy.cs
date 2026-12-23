namespace ERRFO;

// One schedule per ground attack. Aiming is still decided by the stock AI.
internal sealed class AircraftBurstPolicy
{
    internal readonly bool Bombing;
    internal int Bursts { get; private set; }
    internal int Completed { get; private set; }
    internal int Limit { get; }
    internal bool Finished => !Bombing && Completed >= Limit;
    internal float End { get; private set; }
    internal float Next { get; private set; }
    private bool active;
    private float releaseTime = float.NegativeInfinity;
    internal AircraftBurstPolicy(bool bombing, int bursts = 2)
    { Bombing = bombing; Limit = bombing ? int.MaxValue : Math.Clamp(bursts, 2, 5); }
    internal void Tick(float now, Func<float, float, float> random)
    {
        if (active && now >= End)
        {
            active = false;
            Completed++;
            Next = End + (Bombing ? random(2f, 3f) : random(1f, 2f));
            // Even after a long/low FPS frame, release for at least this frame.
            releaseTime = now;
        }
    }
    internal bool Allow(float now, bool aligned, Func<float, float, float> random)
    {
        Tick(now, random);
        if (Finished || now <= releaseTime) return false;
        if (!aligned) return false;
        if (active) return true;
        if (now < Next) return false;
        Bursts++;
        End = now + (Bombing ? random(1f, 3f) : random(1.5f, 3f));
        active = true;
        return true;
    }
    internal static float ExitHeight(float angle, float rotationSpeed) =>
        2f * Math.Clamp(angle * 2.75f * .3f / Math.Max(rotationSpeed, .01f), 35f, 200f);
    internal static float LevelBlend(float height, float exitHeight) =>
        Math.Clamp(1f - (height - exitHeight) / 65f, 0f, 1f) * .17f;
}
