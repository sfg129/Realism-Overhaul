namespace ERRFO;

// Bound the extra parent-yaw correction per rendered frame. Ordinary native
// aiming is never rewound or capped by this helper.
internal sealed class NestedYawBudget
{
    private int frame=-1;
    private float remaining;
    internal void Begin(int number,float speed,float dt)
    {
        if(frame==number)return;
        frame=number;
        remaining=float.IsFinite(speed)&&float.IsFinite(dt)?Math.Max(0,speed)*Math.Clamp(dt,0,.1f):0;
    }
    internal float Move(float current,float requested)
    {
        float step=Math.Clamp(Delta(current,requested),-remaining,remaining);
        remaining=Math.Max(0,remaining-Math.Abs(step));
        return current+step;
    }
    internal static float Delta(float from,float to)
    {
        float d=(to-from)%360;
        if(d>180)d-=360;
        if(d< -180)d+=360;
        return d;
    }
    internal static float Rebase(float current,float target,float parentDelta)=>current+Delta(current,target-parentDelta);
    internal static float MotorDelta(float before,float after,float axisBefore,float axisAfter)
    {
        float motor=Delta(before,after),axis=Delta(axisBefore,axisAfter);
        // A pose/recoil/constraint snap is not a native horizontal motor step.
        // Local Y also excludes hull pitch/roll and motion above this bearing.
        return float.IsFinite(motor)&&float.IsFinite(axis)&&Math.Abs(axis)<=45
            &&Math.Abs(Delta(motor,axis))<=.02f?axis:0;
    }
}
