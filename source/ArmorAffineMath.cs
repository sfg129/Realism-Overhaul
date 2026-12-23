using UnityEngine;
namespace ERRFO;

internal static class ArmorAffineMath
{
    // The native world rotation is retained. Project onto its signed axes,
    // then require the reconstructed TRS to match the complete original matrix.
    // Mirrored and zero scales are allowed; real shear/non-finite input is not.
    internal static bool TryScale(Matrix4x4 matrix,Vector3 position,Quaternion rotation,out Vector3 scale)
    {
        scale=default;
        if(!MotionFrameMath.Finite(position,rotation))return false;
        var r=SupportPoseMath.Local(default,rotation,new(){x=1,y=1,z=1});
        float x=r.m00*r.m00+r.m10*r.m10+r.m20*r.m20;
        float y=r.m01*r.m01+r.m11*r.m11+r.m21*r.m21;
        float z=r.m02*r.m02+r.m12*r.m12+r.m22*r.m22;
        if(!(x>0&&y>0&&z>0))return false;
        scale=new(){x=(matrix.m00*r.m00+matrix.m10*r.m10+matrix.m20*r.m20)/x,
            y=(matrix.m01*r.m01+matrix.m11*r.m11+matrix.m21*r.m21)/y,
            z=(matrix.m02*r.m02+matrix.m12*r.m12+matrix.m22*r.m22)/z};
        // Reconstruct from the exact same signed axes instead of building
        // a second quaternion matrix. Test all 16 entries, including translation.
        if(!DebrisRestPolicy.Finite(scale))return false;
        r.m00*=scale.x;r.m10*=scale.x;r.m20*=scale.x;
        r.m01*=scale.y;r.m11*=scale.y;r.m21*=scale.y;
        r.m02*=scale.z;r.m12*=scale.z;r.m22*=scale.z;
        r.m03=position.x;r.m13=position.y;r.m23=position.z;
        return MotionFrameMath.Near(r,matrix);
    }
    // Compare to the last submitted scale, never to the last sample.
    // Keep the signed axes and limit roundoff to two parts per million.
    internal static bool ScaleNoise(Vector3 applied,Vector3 derived)
    {
        static bool Axis(float a,float b)=>a==b||MathF.Abs(a-b)<=2e-6f*MathF.Abs(a);
        return Axis(applied.x,derived.x)&&Axis(applied.y,derived.y)&&Axis(applied.z,derived.z);
    }
    internal static bool Same(Matrix4x4 a,Matrix4x4 b,Vector3 p,Vector3 q,Quaternion r,Quaternion s)
        =>p.x==q.x&&p.y==q.y&&p.z==q.z&&r.x==s.x&&r.y==s.y&&r.z==s.z&&r.w==s.w
            &&a.m00==b.m00&&a.m01==b.m01&&a.m02==b.m02&&a.m03==b.m03
            &&a.m10==b.m10&&a.m11==b.m11&&a.m12==b.m12&&a.m13==b.m13
            &&a.m20==b.m20&&a.m21==b.m21&&a.m22==b.m22&&a.m23==b.m23
            &&a.m30==b.m30&&a.m31==b.m31&&a.m32==b.m32&&a.m33==b.m33;
}
