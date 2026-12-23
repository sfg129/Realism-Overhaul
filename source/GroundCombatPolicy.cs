namespace ERRFO;

// Pure policy: degrees, km/h and game-clock seconds. No Unity/native objects.
internal static class GroundCombatPolicy
{
    internal enum Objective { None, Attacking, Defending }
    internal static float TargetLease(float refreshInterval)=>Math.Clamp(float.IsFinite(refreshInterval)?refreshInterval+.25f:1,.5f,2);
    internal static float MovementReduction(float ms, float suppression, bool rapid)
    {
        // Hold suppression constant: remove only the marginal movement term.
        float s=Math.Max(0,suppression),movement=Math.Abs(ms)/10;
        return .3f*(rapid?4:2)*(Math.Clamp(movement+s,0,1)-Math.Clamp(s,0,1));
    }
    internal static float InterpolateAccuracy(float setting, float low, float standard, float high)
    {
        setting = Math.Clamp(setting, 0, 2);
        return setting <= 1 ? low + (standard - low) * setting
            : standard + (high - standard) * (setting - 1);
    }

    internal static float RepeatShotReduction(float basis, int previousShots, bool autocannon)
        => basis * (1 - MathF.Pow(autocannon ? .96f : .85f, previousShots));
    internal static bool Rotate(bool rotating,float angle,float arc)
    {
        // Narrow-arc guns must actually reach their firing arc before stopping.
        float start = arc < 50 ? Math.Clamp(arc*.8f,3,40) : 40;
        float end = arc < 50 ? Math.Clamp(arc*.6f,1,30) : 30;
        return Math.Abs(angle) > (rotating ? end : start);
    }
    internal sealed class Phase
    {
        internal bool Active,Moving;
        internal float End,MoveStarted = -1,Duration;
        internal void Reset() { Active=false;Moving=false;MoveStarted=-1;End=Duration=0; }
        internal bool Advance(float now, float choice, float duration, bool attackingObjective=false, bool defendingObjective=false)
        {
            if (!Active && !attackingObjective && !defendingObjective) { Active=true;Moving=false;End=now+8+8*Math.Clamp(duration,0,1);return false; }
            if (Active && now < End) return false;
            // A move is followed by a fresh decision, not a frame-by-frame roll.
            // Inside the attacking objective every new phase uses 75/25,
            // including after movement; forced alternation would cap it at 50%.
            Moving=attackingObjective ? choice>=.25f : defendingObjective ? choice>=.9f : !Moving && choice>=.75f;
            Active=true;
            Duration=Moving ? 6+12*Math.Clamp(duration,0,1) : 8+8*Math.Clamp(duration,0,1);
            MoveStarted=-1;
            End=now+(Moving?8:Duration); // bounded path-acquisition window
            return Moving;
        }
        internal void BeginTravel(float now)
        { if(Moving && MoveStarted<0){MoveStarted=now;End=now+Duration;} }
    }
}
