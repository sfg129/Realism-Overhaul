namespace ERRFO;

// Trial policy kept separate so all other profiles retain their verified curve.
internal static class GroundAccelerationEnvelope
{
    internal static bool Applies(string name)=>GroundAccelerationStages.For(name)!=GroundAccelerationStages.Kind.Original;
    internal static float Curve(float fraction,float tonnes,float k,GroundAccelerationStages.Kind stages=GroundAccelerationStages.Kind.Original)
    {
        float x=GroundAccelerationStages.Map(stages,fraction),w=Math.Clamp((tonnes-15.38f)/14.78f,0,4);
        // Preserve the accepted low-stage gain within the remapped curve.
        float t=Math.Clamp((x-.2f)/.3f,0,1);
        float front=1+.15f*(1-t*t*(3-2*t));
        return front*MathF.Pow(1-x,1.2f)/((1+4*k*x*x)*(1+.15f*w*x*x));
    }
    internal static float Acceleration(GroundAccelerationPolicy.Spec s,float speed,float maximum)
        =>s.Acceleration*Curve(Math.Max(0,speed)/Math.Max(.1f,maximum),s.ReferenceTonnes,s.TailStrength,s.Stages);
    // Only known body drag is compensated; no provisional .05*speed surplus.
    internal static float Loss(float speed,float coefficient)=>Math.Max(0,coefficient-.05f)*Math.Max(0,speed);
    internal static float Torque(float input,float mass,float inverseRadii,GroundAccelerationPolicy.Spec s,
        float speed,float maximum,float loss,float grade,float correction)
    {
        if(!float.IsFinite(input)||!float.IsFinite(speed)||!float.IsFinite(mass)||!float.IsFinite(inverseRadii)
            ||!float.IsFinite(maximum)||mass<=0||inverseRadii<=0||maximum<=0)return input;
        float along=speed*Math.Sign(input);
        if(along<0)return input; // braking/reversing still belongs to the native driver
        if(along>=maximum)return 0;
        float gross=Math.Max(0,Acceleration(s,along,maximum)+Loss(along,loss)
            +Math.Clamp(grade,0,GroundAccelerationPolicy.MaxGradeAllowance)-Math.Max(0,correction));
        float cap=mass*gross/inverseRadii;
        return Math.Clamp(input,-cap,cap);
    }
    internal static float SimpleThrottle(float throttle,float speed,float maximum,GroundAccelerationPolicy.Spec s,float dt,float mobility=1)
    {
        if(Math.Abs(throttle)<=.01f||speed*Math.Sign(throttle)<0||dt<=0||maximum<=0
            ||!float.IsFinite(speed)||!float.IsFinite(dt))return throttle;
        float direction=Math.Sign(throttle);speed*=direction;
        float target=maximum*Math.Clamp(Math.Abs(throttle),0,1);
        if(target<=speed)return throttle;
        return direction*Math.Min(target,speed+GroundAccelerationPolicy.SimpleAcceleration(Acceleration(s,speed,maximum),mobility)*dt)/maximum;
    }
    // Subtractive-only calibration. It can remove excess propulsion but never
    // restore lost grip/engine power or turn a collision into a power boost.
    internal sealed class Feedback
    {
        internal float Correction,Observed=float.NaN;
        private float time=float.NaN,speed,expected,grade,blockedUntil,filteredError;
        private int direction;
        internal void Reset()
        {Correction=0;Observed=float.NaN;time=float.NaN;blockedUntil=0;direction=0;filteredError=0;}
        internal float Sample(float now,float currentSpeed,float target,float currentGrade,int dir,bool eligible,float a0)
        {
            if(!eligible||!float.IsFinite(now)||!float.IsFinite(currentSpeed)||!float.IsFinite(target))
            {Reset();return 0;}
            if(now<blockedUntil)return 0;
            if(now==time)return Correction; // RefreshCurTorque and damage postfix may share a step
            float dt=now-time;
            if(float.IsFinite(time)&&dt>=.005f&&dt<=.1f&&direction==dir&&Math.Abs(currentGrade-grade)<.3f)
            {
                Observed=(currentSpeed-speed)/dt;
                if(!float.IsFinite(Observed)||Observed < -2 || Observed>Math.Max(4,a0*2))
                {Reset();blockedUntil=now+1;return 0;}
                filteredError+=(Observed-expected-filteredError)*dt/(.3f+dt);
                if(Math.Abs(filteredError)>.003f)
                    Correction=Math.Clamp(Correction+Math.Clamp(filteredError*.5f,-.3f,.3f)*dt,0,a0*.5f);
            }
            else {Correction=0;Observed=float.NaN;filteredError=0;}
            time=now;speed=currentSpeed;expected=target;grade=currentGrade;direction=dir;
            return Correction;
        }
    }
}
