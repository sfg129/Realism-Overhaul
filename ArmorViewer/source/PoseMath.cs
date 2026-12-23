using UnityEngine;
using V=System.Numerics.Vector3;

namespace ERRFOArmorViewer;
// Keep triangle/welding mathematics in managed code. Unity's generated IL2CPP
// Vector3/Matrix4x4 convenience methods otherwise cross the native boundary for
// each multiply, subtract and dot product in the aim loop.
internal static class PoseMath
{
    internal static V From(Vector3 v)=>new(v.x,v.y,v.z);
    internal static Vector3 To(V v)=>new(v.X,v.Y,v.Z);
    internal static V Point(Matrix4x4 m,V p)=>new(m.m00*p.X+m.m01*p.Y+m.m02*p.Z+m.m03,m.m10*p.X+m.m11*p.Y+m.m12*p.Z+m.m13,m.m20*p.X+m.m21*p.Y+m.m22*p.Z+m.m23);
    // Subtract the actual world origin before rotating. An inverted matrix's
    // large float translation otherwise cancels against large world products.
    internal static V RelativePoint(Matrix4x4 world,Matrix4x4 inverse,V p)
    {
        double x=(double)p.X-world.m03,y=(double)p.Y-world.m13,z=(double)p.Z-world.m23;
        return new((float)(inverse.m00*x+inverse.m01*y+inverse.m02*z),(float)(inverse.m10*x+inverse.m11*y+inverse.m12*z),(float)(inverse.m20*x+inverse.m21*y+inverse.m22*z));
    }
    internal static V Vector(Matrix4x4 m,V p)=>new(m.m00*p.X+m.m01*p.Y+m.m02*p.Z,m.m10*p.X+m.m11*p.Y+m.m12*p.Z,m.m20*p.X+m.m21*p.Y+m.m22*p.Z);
    internal static V Normal(Matrix4x4 inverse,V p)=>V.Normalize(new V(inverse.m00*p.X+inverse.m10*p.Y+inverse.m20*p.Z,inverse.m01*p.X+inverse.m11*p.Y+inverse.m21*p.Z,inverse.m02*p.X+inverse.m12*p.Y+inverse.m22*p.Z));
}
