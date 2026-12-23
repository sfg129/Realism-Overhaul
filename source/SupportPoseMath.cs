using UnityEngine;
using N=System.Numerics;
namespace ERRFO;

internal static class SupportPoseMath
{
    // Managed TRS: this is geometry math, not another Unity injected call.
    internal static Matrix4x4 Identity=>new(){m00=1,m11=1,m22=1,m33=1};
    internal static Matrix4x4 Local(Vector3 p,Quaternion q,Vector3 s)
    {
        var m=N.Matrix4x4.CreateScale(s.x,s.y,s.z)*N.Matrix4x4.CreateFromQuaternion(new(q.x,q.y,q.z,q.w))*N.Matrix4x4.CreateTranslation(p.x,p.y,p.z);
        return new(){m00=m.M11,m01=m.M21,m02=m.M31,m03=m.M41,
            m10=m.M12,m11=m.M22,m12=m.M32,m13=m.M42,
            m20=m.M13,m21=m.M23,m22=m.M33,m23=m.M43,
            m30=m.M14,m31=m.M24,m32=m.M34,m33=m.M44};
    }
    internal static N.Matrix4x4 Numerics(Matrix4x4 m)=>new(m.m00,m.m10,m.m20,m.m30,m.m01,m.m11,m.m21,m.m31,m.m02,m.m12,m.m22,m.m32,m.m03,m.m13,m.m23,m.m33);
    internal static bool Decompose(Matrix4x4 value,out Vector3 position,out Quaternion rotation,out Vector3 scale)
    {
        position=scale=default;rotation=default;
        var m=Numerics(value);
        if(!N.Matrix4x4.Decompose(m,out var s,out var q,out var p))return false;
        position=new(){x=p.X,y=p.Y,z=p.Z};rotation=new(){x=q.X,y=q.Y,z=q.Z,w=q.W};scale=new(){x=s.X,y=s.Y,z=s.Z};
        return MotionFrameMath.Near(value,Local(position,rotation,scale));
    }
}
