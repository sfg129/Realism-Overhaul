using N=System.Numerics;
using UnityEngine;
namespace ERRFO;

// Unity's hierarchy Transform and the PhysX global rigid pose may differ at a
// query boundary. Keep the geometry's full affine shape, replace only its
// rigid carrier pose. Every CPU expansion uses this same convention.
internal static class ArmorBatchPose
{
    internal static bool Rebase(N.Matrix4x4 geometry,N.Vector3 hierarchyPosition,N.Quaternion hierarchyRotation,
        N.Vector3 physicsPosition,N.Quaternion physicsRotation,out N.Matrix4x4 result)
    {
        result=default;
        bool Vec(N.Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
        bool Rot(N.Quaternion q)=>float.IsFinite(q.X)&&float.IsFinite(q.Y)&&float.IsFinite(q.Z)&&float.IsFinite(q.W)
            &&MathF.Abs(q.LengthSquared()-1)<.002f;
        if(!Vec(hierarchyPosition)||!Vec(physicsPosition)||!Rot(hierarchyRotation)||!Rot(physicsRotation))return false;
        // Subtract first: a world-matrix inverse introduces unnecessary large
        // coordinate cancellation before the contact's 2mm identity check.
        geometry.M41-=hierarchyPosition.X;geometry.M42-=hierarchyPosition.Y;geometry.M43-=hierarchyPosition.Z;
        var delta=N.Matrix4x4.CreateFromQuaternion(N.Quaternion.Conjugate(N.Quaternion.Normalize(hierarchyRotation)))
            *N.Matrix4x4.CreateFromQuaternion(N.Quaternion.Normalize(physicsRotation));
        result=geometry*delta;
        result.M41+=physicsPosition.X;result.M42+=physicsPosition.Y;result.M43+=physicsPosition.Z;
        return Finite(result)&&MathF.Abs(result.GetDeterminant())>1e-10f;
    }
    private static bool Finite(N.Matrix4x4 m)=>float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&float.IsFinite(m.M14)
        &&float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&float.IsFinite(m.M24)
        &&float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&float.IsFinite(m.M34)
        &&float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43)&&float.IsFinite(m.M44);
    private static N.Vector3 V(Vector3 p)=>new(p.x,p.y,p.z);
    private static N.Quaternion Q(Quaternion q)=>new(q.x,q.y,q.z,q.w);
    internal static N.Matrix4x4 Read(ArmorMotionBatch.Group group)
    {
        var frame=group.Binding.Frame;
        if(frame.Body==null||frame.Root==null||group.Physical==null){throw new InvalidDataException("Missing batch physics carrier");}
        frame.Root.GetPositionAndRotation(out var position,out var rotation);
        var actualPosition=frame.Body.position;var actualRotation=frame.Body.rotation;
        if(!Rebase(ArmorMotionBatch.M(group.Physical.transform.localToWorldMatrix),V(position),Q(rotation),V(actualPosition),Q(actualRotation),out var result))
        {throw new InvalidDataException("Invalid batch physics carrier pose");}
        if(!PhysicsValueMath.SamePosition(position,actualPosition)||!PhysicsValueMath.SameRotation(rotation,actualRotation)){}        return result;
    }
    internal static Bounds Bounds(N.Matrix4x4 world,Bounds local)
    {
        var min=new N.Vector3(float.PositiveInfinity);var max=new N.Vector3(float.NegativeInfinity);
        var lo=V(local.min);var hi=V(local.max);
        for(int i=0;i<8;i++)
        {
            var p=N.Vector3.Transform(new((i&1)==0?lo.X:hi.X,(i&2)==0?lo.Y:hi.Y,(i&4)==0?lo.Z:hi.Z),world);
            min=N.Vector3.Min(min,p);max=N.Vector3.Max(max,p);
        }
        var c=(min+max)*.5f;var s=max-min;return new(new(c.X,c.Y,c.Z),new(s.X,s.Y,s.Z));
    }
}
