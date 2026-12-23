namespace ERRFO;

internal sealed class GroundEngineState
{
    internal bool Requested = true;
    internal double HullStopAt = double.PositiveInfinity;
    internal bool ForcedOff { get; private set; }
    // Retained as false in decision snapshots for backward-compatible readers.
    internal bool RestartPending=>false;
    internal bool RepairedEngine=>false;
    internal void Observe(bool engineAlive,bool fuelAlive,bool hullAlive,double now)
    {
        if(hullAlive)HullStopAt=double.PositiveInfinity;
        else if(double.IsPositiveInfinity(HullStopAt))HullStopAt=now+5;
        ForcedOff=!engineAlive||!fuelAlive||now>=HullStopAt;
        if(ForcedOff)Requested=false;
    }
    internal void Running(){}
    internal void CancelRestart(){}
    internal bool Toggle(bool engineAlive, bool fuelAlive, bool hullAlive)
    {
        if (!engineAlive || !fuelAlive || !hullAlive) return false;
        Requested = !Requested;
        return true;
    }
}

internal sealed class GroundPartHealth
{
    internal readonly string Name;
    internal readonly bool Track;
    internal readonly int Side;
    internal readonly double Maximum;
    internal double Life;
    internal float LocalZ;
    internal GroundPartHealth(string name, bool track, int side, double maximum)
    { Name = name; Track = track; Side = side; Maximum = Math.Max(1, maximum); Life = Maximum; }
    internal bool Broken => Life <= 0;
    internal bool Damaged => Life < Maximum;
    internal void Damage(double amount) => Life = Math.Max(0, Life - Math.Max(0, amount));
    internal void Repair(double amount) => Life = Math.Min(Maximum, Life + Math.Max(0, amount));
}

internal static class GroundMotionPolicy
{
    internal const float DamagedTrackYawLimitScale=.5f;
    private const float DegreesToRadians=MathF.PI/180f;
    internal static bool TiresImmobilizeAi(int destroyed, int total, bool halftrack)
        => total > 0 && destroyed * (halftrack ? 2L : 4L) >= total;
    internal static bool TankManualBrake(bool player,int frame,int holdFrame,float throttle,float speed)
        =>player&&((holdFrame>=0&&frame>=holdFrame&&frame-holdFrame<=1)||throttle*speed<-.1f);
    internal static float PivotGrip(float original)=>Math.Min(Math.Max(0,original),.08f);
    internal static float SingleTrackImpactYaw(bool leftBroken,float signedSpeed,float spacing,float limit)
        =>(leftBroken?-1:1)*Math.Clamp(2*signedSpeed/Math.Max(.5f,spacing),-limit,limit);
    internal static float SingleTrackPoweredYaw(bool leftBroken,float throttle,float spacing,float nativeMax,float rotation)
        =>(leftBroken?-1:1)*throttle*2*SingleTrackSpeedLimit(nativeMax,spacing,rotation)/Math.Max(.5f,spacing);
    internal static float SingleTrackRollingYaw(float yaw,float target)
        =>Math.Clamp(yaw,Math.Min(0,target),Math.Max(0,target));
    internal static float WheelPull(float driveImbalance, float steeringImbalance)
        => Math.Clamp(driveImbalance + steeringImbalance, -.9f, .9f) * .15f;
    internal static float WheelSteer(float command,float maximum,float factor,float pull)
        =>maximum*Math.Clamp(Math.Clamp(command,-1,1)*factor+pull,-1,1);
    // A thrown track is an inertial reaction, not the native powered steering
    // limit. Keep speed/track-width dependence throughout ordinary road speeds.
    internal static float ImpactYawLimit(float entrySpeed,float spacing)
        =>Math.Min(180,.35f*Math.Max(0,entrySpeed)/Math.Max(.5f,spacing)*57.29578f);
    internal static float ImpactYawAcceleration(float current,float target,float dt,float entrySpeed,float spacing)
    {
        float limit=Math.Clamp(1.5f*Math.Max(0,entrySpeed)/Math.Max(.5f,spacing),.5f,12);
        return Math.Clamp((target-current)/Math.Max(.06f,dt),-limit,limit);
    }
    internal static float SingleTrackSpeedLimit(float nativeMax,float spacing,float rotation)
        =>Math.Min(Math.Max(0,nativeMax)*.5f,Math.Max(0,rotation)*40*DamagedTrackYawLimitScale*DegreesToRadians*Math.Max(.5f,spacing)*.5f);
    internal static float SimpleTrackSpeedKmh(float nativeKmh,float spacing,float rotation)
        =>Math.Min(Math.Max(0,nativeKmh),2*3.6f*SingleTrackSpeedLimit(nativeKmh/3.6f,spacing,rotation));
    internal static float DriveLimit(float torque,float speed,float limit)
    {
        if(torque*speed<0)return torque;
        if(limit<=0||Math.Abs(speed)>=limit)return 0;
        return torque*Math.Clamp((limit-Math.Abs(speed))/Math.Max(.01f,limit*.25f),0,1);
    }
    // F = mass * a: rolling friction scales with the simulated vehicle weight.
    // A timestep cap prevents the force itself from reversing the vehicle.
    internal static float CoastDeceleration(float speed)=>1.2f*(.08f*9.81f+.035f*Math.Max(0,speed));
    internal static float ResistanceForce(float mass,float speed,float deceleration,float dt)
        =>Math.Max(0,mass)*Math.Min(Math.Max(0,deceleration),Math.Max(0,speed)/Math.Max(.001f,dt));
    internal static float YawAcceleration(float current,float target,float dt)
        =>Math.Clamp((target-current)/Math.Max(.06f,dt),-4,4);
    internal static float RollingBrake(float mass, float radius, bool brokenTrack, bool flatWheel)
        => Math.Max(0, mass) * Math.Max(.1f, radius) * (brokenTrack ? .28f : flatWheel ? .035f : .003f);
    internal static float TireMobility(int destroyed, int total, bool halftrack, bool steering)
    {
        if (total <= 0 || destroyed <= 0) return 1;
        float lost = Math.Min((float)destroyed / total, 1);
        if (!halftrack)
        {
            int intact = total - destroyed;
            if (destroyed > intact) return 0;
            return destroyed == intact ? .1f : 1 - 1.8f * lost;
        }
        if (!steering) return 1 - .4f * lost;
        return lost <= .5f ? 1 - 1.2f * lost : .1f + .6f * (1 - lost);
    }

    internal static float TireSideBalance(int destroyed, int total, bool halftrack, bool steering)
        => halftrack ? TireMobility(destroyed, total, true, steering)
            : total <= 0 ? 1 : 1 - .9f * ((float)destroyed / total);

    internal static (float Left, float Right) DistributeWheelMobility(float overall, float left, float right,
        int leftWheels, int rightWheels)
    {
        if (leftWheels + rightWheels == 0 || left == right || overall == 0) return (overall, overall);
        float average = (left * leftWheels + right * rightWheels) / (leftWheels + rightWheels);
        float peak = Math.Max(left, right);
        // Preserve the total command while preventing damage from giving the
        // stronger side more than its undamaged input.
        float scale = overall / average;
        if (peak > average) scale = Math.Min(scale, (1 - overall) / (peak - average));
        return (overall + (left - average) * scale, overall + (right - average) * scale);
    }
}

internal sealed class GroundTrackReaction
{
    private double observedDamage;
    private double aiStopAt = double.PositiveInfinity;
    private double playerStopAt = double.PositiveInfinity,cutStep = double.NaN;
    private bool cutStarted;
    internal void Observe(double damage, bool brokenTrack, double now, double step)
    {
        // Only actual track failure can keep an AI driver off the throttle.
        // Start its reaction timer at the break, even if the track was hit earlier.
        if (!brokenTrack) aiStopAt = double.PositiveInfinity;
        else if (double.IsPositiveInfinity(aiStopAt)) aiStopAt = now + 1;
        damage = Math.Max(0, damage);
        if (damage <= 0)
        {
            observedDamage = 0; playerStopAt = double.PositiveInfinity;
            cutStep = double.NaN; cutStarted = false;
            return;
        }
        if (damage > observedDamage)
        {
            // Repeated hits during the reaction window cannot keep postponing the first cut.
            if (double.IsPositiveInfinity(playerStopAt) || cutStarted && step != cutStep)
            { playerStopAt = now + 1; cutStarted = false; cutStep = double.NaN; }
        }
        observedDamage = damage;
    }
    internal void Physics(double now, double step)
    {
        if (!cutStarted && now >= playerStopAt) { cutStarted = true; cutStep = step; }
    }
    internal bool AiBlocked(double now) => now >= aiStopAt;
    internal bool PlayerBlocked(double now, double step) => now >= playerStopAt && (!cutStarted || step == cutStep);
}

// Stops a newly thrown track using current contact velocity, never a saved
// position/velocity. Repeated hits on the same broken track cannot renew it.
internal sealed class GroundTrackStop
{
    private int observedMask;
    internal float Until,Duration,Started,EntrySpeed;
    internal void Observe(int mask,float speed,float now,bool grounded)
    {
        if(mask==0){Reset();return;}
        if(!grounded)return;
        if(mask!=observedMask)
        {
            observedMask=mask;Started=now;EntrySpeed=Math.Max(0,speed);
            Duration=Math.Clamp(.55f+EntrySpeed*.025f,.55f,.95f);Until=now+Duration;
        }
    }
    internal bool Active(float now)=>observedMask!=0&&now<Until;
    internal bool HoldDrive(float now)=>observedMask!=0&&now<Started+Math.Max(1,Duration);
    internal float Deceleration(float speed,float now,float dt)
        =>Active(now)?Math.Max(0,speed)/Math.Max(Math.Max(.001f,dt),Until-now):0;
    internal float Ramp(float now)=>Math.Clamp((now-Started)/.08f,0,1);
    internal void Reset(){observedMask=0;Until=Duration=Started=EntrySpeed=0;}
}
