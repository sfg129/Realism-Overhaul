using V = System.Numerics.Vector3;

namespace ERRFO;

// Per-approach decisions, independent of Unity's update rate and weapon selector.
internal enum DiveMode { Strafe, Bomb, Rocket, BreakOff }

internal static class AirDivePolicy
{
    internal static DiveMode Choose(bool bombs,bool rockets,float roll)
    {
        if(!rockets)return bombs?DiveMode.Bomb:DiveMode.Strafe;
        return bombs&&roll<.5f?DiveMode.Bomb:DiveMode.Rocket;
    }

    // Called once after vehicle priority and gunner resolution. Never roll
    // again when the current foot contact is replaced or a pilot resumes.
    internal static bool InfantryStrafe(bool footOnly,bool stores,bool ready,float roll)
        => footOnly && stores && ready && roll<.75f;

    internal static int StrafeSlot(int machine,int cannon,float roll)
        => machine<0 ? cannon : cannon<0 || roll<.5f ? machine : cannon;

    internal static int Peek(int count,int[] available,int start)
    {
        for(int step=0;step<count;step++)
        {
            int barrel=(start+step)%count;
            if(Array.IndexOf(available,barrel)>=0)return barrel;
        }
        return -1;
    }

    internal readonly record struct Rail(V Offset,V Axis);
    internal readonly record struct Plan(float Angle,float Throttle,float Height,float Range,float Floor,float Speed);
    internal readonly record struct Solution(float Time,V Miss,V Impact);

    // Reuse scratch storage, never advance the real rail cursor or a live bullet.
    [ThreadStatic] private static AirRocketPath? scratch;
    // Split the last ray at the intercept so the terrain probe beyond the
    // target can never count as cover between launcher and target.
    internal static bool BlocksRocket(float signedDistance,float radius)
        => signedDistance < -Math.Max(radius,8f);

    internal static V PathPoint(float t)=>scratch!.Sample(t).Offset;

    // Time of crossing the moving target plane, including carrier velocity and
    // motor burn. The residual is the steering correction, not a projectile edit.
    internal static bool Predict(AirRocketProfile profile,V native,V carrier,float gravity,
        V relative,V velocity,out Solution solution)
    {
        solution=default;
        float range=relative.Length();
        if(!(range>1 && range<2400))return false;
        var line=relative/range;
        if(!(V.Dot(line,native)>0))return false;
        var path=scratch??=new AirRocketPath();
        path.Reset(profile,native,carrier,gravity,false);
        float t=Math.Clamp(range/(profile.TableSpeed+Math.Max(0,V.Dot(carrier,line)))+profile.BurnSteps*.025f,.01f,8);
        for(int i=0;i<6;i++)
        {
            var n=path.Sample(t);
            var miss=relative+velocity*t-n.Offset;
            float along=V.Dot(miss,line);
            if(Math.Abs(along)<.05f){solution=new(t,miss,n.Offset);return true;}
            float closing=V.Dot(n.Velocity-velocity,line);
            if(!(closing>5))return false;
            t+=along/closing;
            if(!(t>0&&t<9))return false;
        }
        return false;
    }

    private static readonly float[] angles={24,30,36,42};
    private static readonly float[] armorAngles={18,24,30,36,42,48,54};
    // One preference per approach. Both tails are equally likely. Score every
    // feasible solution so an unsafe low pass can still use a steeper option.
    private static float ArmorPreference(float roll) => roll switch
    {
        <.30f=>18, <.44f=>24, <.48f=>30, <.52f=>36,
        <.56f=>42, <.70f=>48, _=>54
    };
    internal static float DivePower(float speed)=>Math.Clamp(1-(speed-80)*.003f,.85f,1);
    internal static float DiveSpeed(float speed,float sin,float gravity)
        =>Math.Clamp(MathF.Sqrt(speed*speed+gravity*750*sin),65,220);
    internal static float DiveCommand(float power,float planned,float actual)
        =>Math.Clamp(power+(planned-actual)*.002f,.85f,1);
    internal static Plan? Prepare(AirRocketProfile profile,Rail first,Rail second,float speed,
        float rotation,float nominal,float actualSpeed,float gravity,float? armorRoll=null)
    {
        float best=float.PositiveInfinity;
        Plan? plan=null;
        float preferred=armorRoll.HasValue?ArmorPreference(armorRoll.Value):Math.Clamp(nominal,24,40);
        // The stock dive commands 70% thrust. Keep at least half its margin to full.
        float throttle=DivePower(speed);
        foreach(float angle in armorRoll.HasValue?armorAngles:angles)
        {
            float pitch=angle*MathF.PI/180;
            float sin=MathF.Sin(pitch),cos=MathF.Cos(pitch);
            var forward=new V(0,-sin,cos);
            float floor=AircraftBurstPolicy.ExitHeight(angle,rotation)*.5f;
            // Estimate entry speed from the approach and part of the height loss.
            // Actual point velocities replace it for guidance and the final checks.
            float v=DiveSpeed(speed,sin,gravity);
            V Tilt(V a)=>new(a.X,a.Y*cos-a.Z*sin,a.Y*sin+a.Z*cos);
            for(int range=320;range<=640;range+=40)
            {
                float height=range*sin;
                if(height<floor+35+v*sin*.75f)continue;
                if(!Predict(profile,Tilt(first.Axis)*actualSpeed,forward*v,gravity,
                    forward*range-Tilt(first.Offset),default,out var a))continue;
                if(!Predict(profile,Tilt(second.Axis)*actualSpeed,forward*v,gravity,
                    forward*(range-v*.1f)-Tilt(second.Offset),default,out var b))continue;
                float spread=(a.Miss-b.Miss).Length()*.5f;
                float correction=(a.Miss+b.Miss).Length()*.5f;
                if(correction>range*.14f)continue;
                float score=spread+correction*.09f+Math.Abs(range-440)*.006f+Math.Abs(angle-preferred)*(armorRoll.HasValue?.18f:.055f);
                if(!(score<best))continue;
                plan=new(angle,throttle,height,range,floor,v);
                best=score;
            }
        }
        return plan;
    }

    internal sealed class Salvo
    {
        internal int Fired {get;private set;}
        internal float Next {get;private set;}
        internal bool Done {get;private set;}
        private float gunStart=float.NaN;
        internal bool Guns(float now,float until,bool cannon=false)
        {
            float window=cannon?1.2f:1.5f;
            if(Done||Fired!=0||!(until>0&&until<=window))return false;
            if(float.IsNaN(gunStart))gunStart=now;
            return now<gunStart+window;
        }
        internal bool Confirm(float now,int before,int after,float cooldown,float deadline)
        {
            if(Done||now<Next||before<=0||after!=before-1)return false;
            Fired++;
            Next=Math.Max(now+cooldown,deadline);
            Done=Fired==2||after==0;
            return true;
        }
    }
}

