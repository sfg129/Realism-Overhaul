namespace ERRFO;

internal static class GroundAccelerationPolicy
{
    internal sealed record Spec(float Speed,float Acceleration,float ReferenceTonnes,float TailStrength=1.5f)
    {internal GroundAccelerationStages.Kind Stages {get;set;}}
    internal static Spec? For(string name)
    {var spec=GroundAccelerationData.For(name);if(spec!=null)spec.Stages=GroundAccelerationStages.For(name);return spec;}
    // Representative flat-ground acceleration, not the native torque-ramp field.
    private static float Smooth(float t)
    {t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
    private static float Tail(float fraction)=>Smooth((fraction-.5f)*2);
    internal static float Curve(float fraction,float referenceTonnes=15.38f,float tailStrength=1.5f)
    {
        float x=Math.Clamp(fraction,0,1),tail=Tail(x);
        // Reference mass is separate from Unity mass (both trial bodies use 5000).
        // Baseline captures power/weight; the modest extra penalty affects only the tail.
        float weight=Math.Clamp((referenceTonnes-15.38f)/14.78f,0,4);
        return (1-x)*(1+.35f*x)/((1+1.5f*tailStrength*tail)*(1+Smooth((x-.75f)*4))*(1+.15f*weight*tail));
    }
    internal static float Acceleration(float baseline,float speed,float maximum,float referenceTonnes=15.38f,float tailStrength=1.5f)
        =>baseline*Curve(Math.Max(0,speed)/Math.Max(.1f,maximum),referenceTonnes,tailStrength);
    // Keep measured body drag compensation. Fade the provisional wheel-loss
    // surplus with the square of the acceleration curve after half speed;
    // it must not become a second, unbounded high-speed acceleration source.
    internal static float LossAllowance(float speed,float maximum,float coefficient=.35f,float referenceTonnes=15.38f,float tailStrength=1.5f)
    {
        float x=Math.Max(0,speed)/Math.Max(.1f,maximum);
        float fade=x<=.5f?1:Curve(x,referenceTonnes,tailStrength)/.5875f;
        return (Math.Max(0,coefficient-.05f)+Math.Min(.05f,Math.Max(0,coefficient))*fade*fade)*Math.Max(0,speed);
    }
    internal const float MaxGradeAllowance=3f;
    // Gravity projected along the uphill travel direction; never assists downhill.
    // Leave 15% of the hill load, and cap the allowance on steep inclines.
    internal static float GradeAllowance(float uphillLoad)
        =>float.IsFinite(uphillLoad)?Math.Clamp((uphillLoad-.02f)*.85f,0,MaxGradeAllowance):0;
    internal static float Torque(float input,float mass,float inverseRadii,float baseline,float speed,float maximum,float referenceTonnes=15.38f,float tailStrength=1.5f,float lossCoefficient=.35f,float gradeAllowance=0)
    {
        if(!float.IsFinite(input)||!float.IsFinite(mass)||!float.IsFinite(inverseRadii)||!float.IsFinite(speed)
            ||!float.IsFinite(maximum)||mass<=0||inverseRadii<=0||maximum<=0)return input;
        float forwardSpeed=speed*Math.Sign(input);
        if(forwardSpeed>=maximum)return 0;
        float force=mass*(Acceleration(baseline,forwardSpeed,maximum,referenceTonnes,tailStrength)+LossAllowance(forwardSpeed,maximum,lossCoefficient,referenceTonnes,tailStrength)+Math.Clamp(gradeAllowance,0,MaxGradeAllowance));
        return Math.Clamp(input,-force/inverseRadii,force/inverseRadii);
    }
    internal static float SimpleAcceleration(float intended,float mobility)
    {
        mobility=Math.Clamp(mobility,0,1);
        // Native simple drive approaches its target at 5 m/s². Damage must
        // reduce that actual acceleration, even for a faster configured chassis.
        return mobility>=1?intended:Math.Min(5,Math.Max(0,intended))*mobility;
    }
    internal static float SimpleThrottle(float throttle,float speed,float maximum,float baseline,float dt,float referenceTonnes=15.38f,float tailStrength=1.5f,float mobility=1)
    {
        // Native Tick approaches throttle*maxSpeed at 5 m/s². Give it a closer
        // target only while accelerating; retain its coasting/braking branches.
        if(Math.Abs(throttle)<=.01f||speed*Math.Sign(throttle)<0||dt<=0||maximum<=0||!float.IsFinite(speed)||!float.IsFinite(dt))return throttle;
        float direction=Math.Sign(throttle);speed*=direction;
        float target=maximum*Math.Clamp(Math.Abs(throttle),0,1);
        if(target<=speed)return throttle;
        return direction*Math.Min(target,speed+SimpleAcceleration(Acceleration(baseline,speed,maximum,referenceTonnes,tailStrength),mobility)*dt)/maximum;
    }
}
