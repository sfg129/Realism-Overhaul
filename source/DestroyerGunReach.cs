using System.Numerics;

namespace ERRFO;

// Turret-local geometry. Native rotation still owns yaw/pitch and its slew rate.
// Cache the hand-reachable envelope once per occupant, not once per frame.
internal sealed class DestroyerGunReach
{
    internal readonly record struct Row(float Low,float High);
    internal const int Up=RearDeckGeometry.InternalElevation,Down=RearDeckGeometry.InternalDepression;
    internal readonly Row[] Rows=new Row[Up+Down+1]; // native negative pitch = elevation
    internal Vector3 Foot,Pivot,PitchOffset,LeftGrip,RightGrip;
    internal float ShoulderRise=.43f,HalfShoulders=.18f,LeftArm=.52f,RightArm=.52f;
    internal bool Jackson;
    internal float Lowest=Down+1,Highest=-Up-1;
    private readonly record struct Key(float Floor,Vector3 Pivot,Vector3 Offset,Vector3 Left,Vector3 Right,float Rise,float Shoulders,float LeftArm,float RightArm,bool Jackson);
    private sealed record Table(Row[] Rows,float Lowest,float Highest);
    private static readonly Dictionary<Key,Table> tables=new();
    private const int TableLimit=128;
    private static readonly Quaternion[] yawRotations=MakeYaws();
    private static Quaternion[] MakeYaws(){var a=new Quaternion[181];for(int i=0;i<a.Length;i++)a[i]=Quaternion.CreateFromAxisAngle(Vector3.UnitY,(i+90)*MathF.PI/180);return a;}
    internal static void Warm(){_ = yawRotations.Length;M10DeckMap.Warm();}
    // Only these coordinates depend on the mount. The same samples serve
    // both seats and live soldiers with different arm and shoulder dimensions.
    private readonly record struct Rig(Vector3 Pivot,Vector3 Offset,Vector3 Left,Vector3 Right,bool Jackson);
    private readonly record struct Sample(Vector3 Left,Vector3 Right,Vector3 Axis,float X,float Z,float Height);
    private sealed class Samples
    {
        internal readonly Sample[] Data=new Sample[(Up+Down+1)*181];
        internal readonly bool[] Ready=new bool[Up+Down+1];
    }
    private static readonly Dictionary<Rig,Samples> rigs=new();
    internal const int Slice=8;
    private int nextRow;
    private Key Identity=>new(Foot.Y,Pivot,PitchOffset,LeftGrip,RightGrip,ShoulderRise,HalfShoulders,LeftArm,RightArm,Jackson);
    // The preload object belongs to one job sequence, never to an occupant.
    // Only fully completed tables are published to the game.
    internal void PrepareRows(int first)
    {
        var key=Identity;
        if(first!=nextRow||tables.ContainsKey(key))return;
        int end=Math.Min(first+Slice,Rows.Length);
        Fill(first,end);
        nextRow=end;
        if(end==Rows.Length)Publish(key);
    }
    private static Vector3 Yaw(Vector3 v,float yaw)=>Vector3.Transform(v,Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180));
    internal Vector3 Grip(Vector3 local,float yaw,float pitch)
        =>Pivot+Yaw(PitchOffset+Vector3.Transform(local,Quaternion.CreateFromAxisAngle(Vector3.UnitX,pitch*MathF.PI/180)),yaw);
    // Conservative inner standing area, excluding turret sides and rear weights.
    // Keep feet further inside than the pelvis; remaining reach comes from arms.
    internal Vector3 Inside(Vector3 point,float inset=0)
    {
        float centre=Jackson?-.40f:-.27f;
        float rx=(Jackson?.68f:.74f)-inset,rz=(Jackson?.55f:.61f)-inset;
        float x=point.X/rx,z=(point.Z-centre)/rz;
        float length=MathF.Sqrt(x*x+z*z);
        if(length>1){x/=length;z/=length;}
        float lateral=x*rx,depth=centre+z*rz;
        if(Jackson)
        {
            // Inner M36 rim, turret-local metres. It tapers aft even where the
            // ellipse still admits the pelvis. Reserve space for the shoulder
            // sweep. Use the same limit in reach tables, stance and IK.
            float limit=.89f+.27f*depth-.235f-inset;
            float excess=MathF.Abs(lateral)-limit;
            if(excess>-.04f)
            {
                // Smooth minimum across an 8 cm band so the torso starts moving
                // inboard before contact and never snaps across the corner.
                float shift=excess>=.04f?excess:(excess+.04f)*(excess+.04f)/.16f;
                lateral-=MathF.CopySign(shift,lateral);
            }
        }
        return new(lateral,point.Y,depth);
    }
    private Vector3 Desired(float yaw,float pitch)
    {
        var g=(Grip(LeftGrip,yaw,pitch)+Grip(RightGrip,yaw,pitch))*.5f;
        var floor=g-Yaw(new Vector3(0,0,.36f),yaw);
        return new(floor.X,Foot.Y,floor.Z);
    }
    internal Vector3 FeetAt(float yaw,float pitch)=>Inside(Desired(yaw,pitch),.06f);
    internal float FacingAt(float yaw,float pitch)
    {
        var g=(Grip(LeftGrip,yaw,pitch)+Grip(RightGrip,yaw,pitch))*.5f-Hip(yaw,pitch);
        float toward=MathF.Atan2(g.X,g.Z)*180/MathF.PI;
        return toward+RearDeckGeometry.Delta(toward,yaw)*.5f;
    }
    internal Vector3 Hip(float yaw,float pitch)
    {
        var g=(Grip(LeftGrip,yaw,pitch)+Grip(RightGrip,yaw,pitch))*.5f;
        var body=Inside(Desired(yaw,pitch));
        return new(body.X,Math.Max(Foot.Y+.57f,g.Y-ShoulderRise+.04f),body.Z);
    }
    internal float Crouch(float yaw,float pitch)=>.95f-(Hip(yaw,pitch).Y-Foot.Y);
    internal Vector3 ConstrainBody(Vector3 body)=>Inside(body);
    internal bool Reaches(float yaw,float pitch)
    {
        var l=Grip(LeftGrip,yaw,pitch);var r=Grip(RightGrip,yaw,pitch);
        var centre=Hip(yaw,pitch)+Vector3.UnitY*ShoulderRise;
        var facing=FacingAt(yaw,pitch);var right=Yaw(Vector3.UnitX,facing);
        return Vector3.Distance(l,centre-right*HalfShoulders)<=LeftArm*.94f
            && Vector3.Distance(r,centre+right*HalfShoulders)<=RightArm*.94f;
    }
    internal bool Build()
    {
        var key=Identity;
        if(tables.TryGetValue(key,out var cached))
        {Array.Copy(cached.Rows,Rows,Rows.Length);Lowest=cached.Lowest;Highest=cached.Highest;return Lowest<=Highest;}
        Lowest=Down+1;Highest=-Up-1;
        Fill(0,Rows.Length);
        Publish(key);
        return Lowest<=Highest;
    }
    private void Fill(int first,int end)
    {
        var rig=new Rig(Pivot,PitchOffset,LeftGrip,RightGrip,Jackson);
        if(!rigs.TryGetValue(rig,out var samples))
        {
            if(rigs.Count>=6)rigs.Clear();
            rigs.Add(rig,samples=new());
        }
        for(int i=first;i<end;i++)
        {
            float p=i-Up,bestLow=1,bestHigh=0,start=0;bool open=false;
            if(!samples.Ready[i])
            {
                var pitch=Quaternion.CreateFromAxisAngle(Vector3.UnitX,p*MathF.PI/180);
                for(int n=0;n<181;n++)samples.Data[i*181+n]=Prepare(90+n,pitch,yawRotations[n]);
                samples.Ready[i]=true;
            }
            for(int y=90;y<=271;y++)
            {
                bool yes=y<271&&ReachesPrepared(in samples.Data[i*181+y-90]);
                if(yes&&!open){start=y;open=true;}
                if(!yes&&open){if(y-1-start>bestHigh-bestLow){bestLow=start;bestHigh=y-1;}open=false;}
            }
            Rows[i]=new(bestLow,bestHigh);
            if(bestHigh>=bestLow){Lowest=Math.Min(Lowest,p);Highest=Math.Max(Highest,p);}
        }
    }
    private void Publish(Key key)
    {
        if(tables.Count>=TableLimit)tables.Clear();
        tables[key]=new((Row[])Rows.Clone(),Lowest,Highest);
    }
    private Sample Prepare(float yaw,Quaternion pitch,Quaternion y)
    {
        // Same arithmetic as Grip/Hip/FacingAt, evaluated once instead of
        // repeatedly recomputing the same hands and trigonometry per sample.
        var l=Pivot+Vector3.Transform(PitchOffset+Vector3.Transform(LeftGrip,pitch),y);
        var r=Pivot+Vector3.Transform(PitchOffset+Vector3.Transform(RightGrip,pitch),y);
        var g=(l+r)*.5f;var floor=g-Vector3.Transform(new Vector3(0,0,.36f),y);
        var body=Inside(new(floor.X,Foot.Y,floor.Z));
        float angle=MathF.Atan2(g.X-body.X,g.Z-body.Z)*180/MathF.PI;
        var right=Yaw(Vector3.UnitX,angle+RearDeckGeometry.Delta(angle,yaw)*.5f);
        return new(l,r,right,body.X,body.Z,g.Y);
    }
    private bool ReachesPrepared(in Sample point)
    {
        var centre=new Vector3(point.X,Math.Max(Foot.Y+.57f,point.Height-ShoulderRise+.04f)+ShoulderRise,point.Z);
        var offset=point.Axis*HalfShoulders;
        return Vector3.Distance(point.Left,centre-offset)<=LeftArm*.94f
            &&Vector3.Distance(point.Right,centre+offset)<=RightArm*.94f;
    }
    internal bool Clamp(float yaw,float pitch,out float y,out float p)
    {
        y=yaw;p=pitch;if(Lowest>Highest)return false;
        p=Math.Clamp(p,Lowest,Highest);
        int a=Math.Clamp((int)MathF.Floor(p)+Up,0,Rows.Length-1),b=Math.Min(a+1,Rows.Length-1);
        var low=Rows[a];var high=Rows[b];
        if(low.High<low.Low)
        {
            int closest=-1;float distance=float.MaxValue;
            for(int i=0;i<Rows.Length;i++)if(Rows[i].High>=Rows[i].Low&&Math.Abs(i-Up-p)<distance)
            {closest=i;distance=Math.Abs(i-Up-p);}
            if(closest<0)return false;
            p=closest-Up;low=Rows[closest];high=low;
        }
        if(high.High<high.Low)high=low;
        float lo=Math.Max(low.Low,high.Low),hi=Math.Min(low.High,high.High);
        if(hi<lo){p=MathF.Floor(p);lo=low.Low;hi=low.High;}
        y=Math.Clamp(180+RearDeckGeometry.Delta(180,yaw),lo,hi);
        return true;
    }
}
