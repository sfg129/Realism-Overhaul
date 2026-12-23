using System.Numerics;

namespace ERRFO;

// Initial M10 rear-station crouch, restored at the user's request.
internal static class DestroyerCoverPose
{
    internal const float CoverRetreat=.12f;
    internal readonly record struct Pose(float Hip,float Z,float Pitch);
    internal static Pose Sample(float gripHeight,float leanZ,float duck)
    {
        duck=Math.Clamp(duck,0,1);
        float hip=Math.Clamp(gripHeight-.45f,.50f,.63f);
        return new(hip+(.27f-hip)*duck,leanZ+(.04f-leanZ)*duck-CoverRetreat*duck,48*duck);
    }
    internal readonly record struct Leg(float X,float Y,float Z);
    internal readonly record struct Legs(Leg LeftFoot,Leg RightFoot,Leg LeftKnee,Leg RightKnee,float LeftPitch,float RightPitch);
    internal static Legs LowerBody(float duck,Leg leftHip,Leg rightHip,
        float leftThigh,float leftShin,float rightThigh,float rightShin)
    {
        duck=Math.Clamp(duck,0,1);
        // Preserve the firing kneel. During cover each heel slides back onto
        // its own sagittal plane, instead of being pulled against the hip.
        var left=Solve(leftHip,leftThigh,leftShin,new(-.16f,.10f,-.40f),new(-.16f,.10f,.03f),duck,-1);
        var right=Solve(rightHip,rightThigh,rightShin,new(.16f,0,.28f),new(.16f,.40f,.31f),duck,1);
        return new(left.Foot,right.Foot,left.Pole,right.Pole,72+3*duck,75*duck);
    }
    private static (Leg Foot,Leg Pole) Solve(Leg hip,float thigh,float shin,Leg firingFoot,Leg firingPole,float duck,float side)
    {
        if(duck<=0)return(firingFoot,firingPole);
        if(!float.IsFinite(hip.X)||!float.IsFinite(hip.Y)||!float.IsFinite(hip.Z))hip=new(side*.1f,.2f,-.12f);
        thigh=Segment(thigh);shin=Segment(shin);
        var h=new Vector3(hip.X,hip.Y,hip.Z);
        float ankleY=Math.Min(.17f,hip.Y-.04f);
        // 135 degree maximum knee flexion, with a margin against straight-leg
        // singularities. Actual rig lengths, not last frame's knee, set reach.
        float min=MathF.Sqrt(thigh*thigh+shin*shin-1.41421356f*thigh*shin);
        float max=(thigh+shin)*.94f;
        float height=hip.Y-ankleY;
        float retreat=Math.Max(.30f,MathF.Sqrt(Math.Max(0,min*min-height*height))+.035f);
        var cover=new Vector3(hip.X+side*.025f,ankleY,hip.Z-retreat);
        var foot=Vector3.Lerp(new(firingFoot.X,firingFoot.Y,firingFoot.Z),cover,duck);
        var axis=foot-h;float distance=axis.Length();
        if(distance<.001f)axis=new(0,-1,0);else axis/=distance;
        float ease=Math.Clamp(duck/.3f,0,1);ease=ease*ease*(3-2*ease);
        distance+=(Math.Clamp(distance,min,max)-distance)*ease;foot=h+axis*distance;
        // The pole is the forward side of the exact two-bone solution. Avoid
        // a fixed world-space hint that crosses the leg axis as the body folds.
        var bend=Vector3.UnitZ-axis*Vector3.Dot(Vector3.UnitZ,axis);
        if(bend.LengthSquared()<.0001f)bend=Vector3.UnitY-axis*Vector3.Dot(Vector3.UnitY,axis);
        bend=Vector3.Normalize(bend);
        float along=(thigh*thigh-shin*shin+distance*distance)/(2*distance);
        float off=MathF.Sqrt(Math.Max(0,thigh*thigh-along*along));
        var pole=Vector3.Lerp(new(firingPole.X,firingPole.Y,firingPole.Z),h+axis*along+bend*(off+.12f),ease);
        return(new(foot.X,foot.Y,foot.Z),new(pole.X,pole.Y,pole.Z));
    }
    private static float Segment(float value)=>float.IsFinite(value)&&value>=.22f&&value<=.65f?value:.42f;
}
