using V = System.Numerics.Vector3;

namespace ERRFO;

// Measure over several physics ticks. Repeated identical render poses
// between physics steps do not mean the turn has finished.
internal struct DiveAlignment
{
    private V heading;
    private float since,sample,last;
    private bool tracking;
    internal bool Update(float now,V nose,V velocity,V toAim)
    {
        if(!(velocity.Y < -1 && nose.Y < 0 && toAim.Y < 0 &&
             V.Dot(nose,V.Normalize(toAim)) >= .9961947f && // 5 degrees
             V.Dot(V.Normalize(velocity),V.Normalize(toAim)) >= .98480775f)) // 10 degrees
        {
            tracking=false;
            return false;
        }
        if(!tracking || now<last || now-last>.25f)
        {
            tracking=true;
            since=sample=now;
            heading=nose;
        }
        last=now;
        float elapsed=now-sample;
        if(elapsed>=.08f)
        {
            if(V.Dot(nose,heading)<MathF.Cos(elapsed*(8f*MathF.PI/180f)))since=now;
            sample=now;
            heading=nose;
        }
        return now-since>=.20f;
    }
}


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
    internal bool Cannon;
    private bool active;
    private float paused;
    internal bool Firing=>active;
    internal bool Holding {get;private set;}
    internal bool SetHold(float now,bool hold)
    {
        if(Holding==hold)return false;
        if(hold)paused=now;
        else if(active)End+=Math.Max(0,now-paused);
        Holding=hold;
        return true;
    }
    private float releaseTime = float.NegativeInfinity;
    internal AircraftBurstPolicy(bool bombing, int bursts = 2)
    { Bombing = bombing; Limit = bombing ? int.MaxValue : Math.Clamp(bursts, 2, 7); }
    internal void Tick(float now, Func<float, float, float> random)
    {
        if (!Holding && active && now >= End)
        {
            active = false;
            Completed++;
            Next = End + (Bombing ? random(1.2f, 2.4f) : Cannon ? random(.8f, 1.6f) : random(1f, 2f));
            // Even after a long/low FPS frame, release for at least this frame.
            releaseTime = now;
        }
    }
    internal bool Allow(float now, bool aligned, Func<float, float, float> random)
    {
        Tick(now, random);
        if (Holding || Finished || now <= releaseTime) return false;
        if (!aligned) return false;
        if (active) return true;
        if (now < Next) return false;
        Bursts++;
        End = now + (Cannon ? random(.8f, 1.6f) : random(1.6f, 3.2f));
        active = true;
        return true;
    }
    internal static float ExitHeight(float angle, float rotationSpeed) =>
        2f * Math.Clamp(angle * 2.75f * .3f / Math.Max(rotationSpeed, .01f), 35f, 200f);
    internal static float LevelBlend(float height, float exitHeight) =>
        Math.Clamp(1f - (height - exitHeight) / 65f, 0f, 1f) * .17f;
}
