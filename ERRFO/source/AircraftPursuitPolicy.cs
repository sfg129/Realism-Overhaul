namespace ERRFO;

internal static class AircraftPursuitPolicy
{
    internal static bool InEnvelope(float distance,float angle)
        => distance is >=0 and <1000 && angle is >=0 and <15;

    internal static float PilotError(float original,float basis,bool airborne)
        => Math.Max(0,original-basis*(airborne?1f:.5556f));

    // One clock per weapon family, not per barrel or per target. Breaking
    // alignment ends a burst early and cannot grant an immediate new burst.
    internal struct Burst
    {
        private bool active;
        private float deadline;
        internal readonly bool Cooling(float now)=>!active && now<deadline;
        internal readonly bool Allows(double now)=>active && now<deadline;
        internal bool Update(float now,bool request,bool cannon,Func<float,float,float> sample)
        {
            if(active)
            {
                if(request && now<deadline)return true;
                active=false;
                deadline=Math.Min(deadline,now)+sample(.6f,1.5f);
            }
            if(!request || now<deadline)return false;
            deadline=now+(cannon?sample(.4f,1f):sample(1.2f,2f));
            active=true;
            return true;
        }
    }
}
