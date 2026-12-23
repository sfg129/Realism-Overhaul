namespace ERRFO;

// A repair's facing coroutine belongs to the animation, not to the soldier's
// later seat or player-control lifetime. Once cancelled it cannot resume.
internal sealed class RepairFacingLifetime
{
    internal readonly bool StartedByAi;
    internal bool Active {get;private set;}
    private float deadline;
    internal RepairFacingLifetime(bool ai)=>StartedByAi=ai;
    internal bool Begin(float now,float duration)
    {
        Active=float.IsFinite(duration)&&duration>0;
        deadline=Active?now+duration:now;
        return Active;
    }
    internal void Complete()=>Active=false;
    internal string? StopReason(float now,bool alive,bool boarded,bool ai,bool player)
    {
        string? reason=!Active?"repair-finished":!alive?"unit-unavailable":boarded?"boarding-or-seated":
            now>deadline?"animation-deadline":StartedByAi&&(!ai||player)?"player-takeover":null;
        if(reason!=null)Active=false;
        return reason;
    }
}
