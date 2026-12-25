using V=System.Numerics.Vector3;

namespace ERRFO;

internal static class AirRocketIntercept
{
    [ThreadStatic] private static AirRocketPath? scratch;

    // Predict where a moving target and a boosted rocket can meet. Range
    // is measured to that position, not along the curved flight path.
    internal static bool Aim(V railFromPilot,V carrier,V relative,V velocity,float speed,float gravity,
        out V axis,out float time,out float distance)
    {
        axis=default;time=distance=0;
        float range=relative.Length();
        if(!(range>1 && speed>0))return false;
        var profile=AirRocketProfile.Ros;
        var path=scratch??=new AirRocketPath();
        axis=relative/range;
        time=range/(speed+Math.Max(0,V.Dot(carrier-velocity,axis)))+profile.BurnSteps*.025f;
        for(int k=0;k<8;k++)
        {
            if(!(time is >0 and <=4))return false;
            path.Reset(profile,axis*speed,carrier,gravity,false);
            var sample=path.Sample(time);
            var intercept=relative+velocity*time;
            var miss=intercept-sample.Offset;
            if(miss.LengthSquared()<.10f*.10f)
            {
                distance=(railFromPilot+intercept).Length();
                return distance is >0 and <=400 && V.Dot(axis,relative)>0;
            }
            // Correct time along the motor axis. Steer for the remaining
            // lateral error after relative motion over that time correction.
            var closing=sample.Velocity-velocity;
            float rate=V.Dot(closing,axis);
            var powered=sample.Offset-carrier*time+V.UnitY*(gravity*time*time*.5f);
            float travel=V.Dot(powered,axis);
            if(!(rate>5 && travel>1))return false;
            float dt=Math.Clamp(V.Dot(miss,axis)/rate,-time*.5f,.65f);
            axis=V.Normalize(axis*travel+miss-closing*dt);
            time+=dt;
        }
        return false;
    }
}
