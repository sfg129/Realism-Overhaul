namespace ERRFO;

internal static class AircraftPursuitPolicy
{
    internal static bool InEnvelope(float distance,float angle)
        => distance is >=0 and <=1200 && angle is >=0 and <15;

    internal static float PilotError(float original,float basis)
        => Math.Max(0,original-basis*.5556f);

    [Flags] internal enum Guns { None=0, Mg=1, Cannon=2, Both=3, Ros=4 }
    internal static bool Single(string? id)=>id is "TWD_37mm_bk37" or "TWD_37mm_ns37_mag10"
        or "TWD_37mm_ns37" or "TWD_45mm_ns45";

    // A choice is made while acquiring a solution and held until the next
    // burst. Never roll each frame, including frames lost to avoidance.
    internal struct Choice
    {
        private bool? rocket;
        internal readonly bool GunsChosen=>rocket==false;
        internal bool Ros(Func<float> roll)=>rocket??=roll()<.5f;
    }
    internal static Guns Choose(float distance,Guns ready,bool preferCannon)
    {
        if(!(distance is >=0 and <=1200))return Guns.None;
        if(distance>800)return ready & Guns.Mg;
        if(distance<=400 || ready!=Guns.Both)return ready;
        return preferCannon?Guns.Cannon:Guns.Mg;
    }

    // The trigger and cooling period belong to the pilot, not to a range
    // band. Sample both deadlines once, before either condition can change.
    internal struct Burst
    {
        internal Guns Mode {get;private set;}
        internal bool SingleSpent;
        private float stop,ready;
        internal readonly bool Busy(float now)=>now<ready;
        internal readonly bool Allows(double now)=>Mode!=Guns.None && now<stop;
        internal void Cancel()=>Mode=Guns.None;
        internal void Start(float now,float range,Guns guns,Func<float,float,float> sample)
        {
            if(Busy(now) || guns==Guns.None || Choose(range,guns,guns==Guns.Cannon)!=guns)return;
            if(guns==Guns.Ros && range>400)return;
            Mode=guns;
            SingleSpent=false;
            bool cannon=(guns&Guns.Cannon)!=0 || guns==Guns.Ros;
            if(range>800)
            {
                stop=now+sample(.6f,1f);
                ready=stop+sample(1.2f,2.4f);
            }
            else if(range>400)
            {
                stop=now+(cannon?sample(.6f,1.2f):sample(1.2f,2.4f));
                ready=stop+sample(.8f,1.8f);
            }
            else
            {
                stop=now+(cannon?sample(.8f,1.6f):sample(1f,2f));
                ready=stop+.4f;
            }
        }
    }
}
