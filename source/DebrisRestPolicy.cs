using UnityEngine;
using static ERRFO.PhysicsValueMath;

namespace ERRFO;

// Admission is stricter than retention, but both use the same force model.
// These are rest gates, not changes to native contact-material friction.
internal static class DebrisRestPolicy
{
    internal const float EnterRatio=.45f,StayRatio=.55f;
    internal const float LinearLimit=.06f,SpinLimit=.5f;
    internal const float StableSeconds=.25f,ReholdDelay=.5f,SampleSeconds=.1f;
    internal static bool Supported(Vector3 normal,Vector3 acceleration,bool entering,out float load,out float tangentSquared)
    {
        var effective=Sub(V(0,-9.81f,0),acceleration);
        load=-Dot(effective,normal);tangentSquared=Square(Add(effective,Scale(normal,load)));
        float ratio=entering?EnterRatio:StayRatio;
        return Finite(normal)&&Finite(acceleration)&&float.IsFinite(load)&&float.IsFinite(tangentSquared)
            &&load>.1f&&tangentSquared<=ratio*ratio*load*load;
    }
    internal static bool Quiet(float relativeSquared,float spinSquared)=>
        float.IsFinite(relativeSquared)&&float.IsFinite(spinSquared)&&relativeSquared>=0&&spinSquared>=0
        &&relativeSquared<=LinearLimit*LinearLimit&&spinSquared<=SpinLimit*SpinLimit;
    internal static bool Finite(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);
    // Animation jumps or resuming a far-away piece do not supply a reliable
    // instantaneous velocity. Release it with the carrier's native motion.
    internal static bool TransferMotion(Vector3 displacement,Vector3 angular,float elapsed)=>
        elapsed>0&&elapsed<=.1f&&Finite(displacement)&&Finite(angular)
        &&Square(displacement)<=.25f*.25f&&Square(angular)*elapsed*elapsed<=.35f*.35f;
    internal readonly struct AnchorPose
    {
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal AnchorPose(Vector3 position,Quaternion rotation){Position=position;Rotation=rotation;}
        internal bool Valid=>Finite(Position)&&float.IsFinite(Rotation.x)&&float.IsFinite(Rotation.y)
            &&float.IsFinite(Rotation.z)&&float.IsFinite(Rotation.w)
            &&Rotation.x*Rotation.x+Rotation.y*Rotation.y+Rotation.z*Rotation.z+Rotation.w*Rotation.w>.5f;
        internal bool Near(AnchorPose other)=>Valid&&other.Valid&&Square(Sub(Position,other.Position))<.001f*.001f
            &&MathF.Abs(Rotation.x*other.Rotation.x+Rotation.y*other.Rotation.y+Rotation.z*other.Rotation.z+Rotation.w*other.Rotation.w)>=.9999996f;
    }
    internal static Vector3 AngularDelta(Quaternion previous,Quaternion current,float elapsed)
    {
        if(elapsed<=0)return default;
        var q=Multiply(current,new(){x=-previous.x,y=-previous.y,z=-previous.z,w=previous.w});
        if(q.w<0)q=new(){x=-q.x,y=-q.y,z=-q.z,w=-q.w};
        float sine=MathF.Sqrt(q.x*q.x+q.y*q.y+q.z*q.z);
        if(sine<1e-7f)return default;
        float scale=2*MathF.Atan2(sine,q.w)/(sine*elapsed);
        return V(q.x*scale,q.y*scale,q.z*scale);
    }
    internal static Quaternion Multiply(Quaternion a,Quaternion b)=>new(){
        x=a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y,
        y=a.w*b.y-a.x*b.z+a.y*b.w+a.z*b.x,
        z=a.w*b.z+a.x*b.y-a.y*b.x+a.z*b.w,
        w=a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z};
}
