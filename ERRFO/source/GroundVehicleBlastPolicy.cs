using System.Numerics;

namespace ERRFO;

internal static class GroundVehicleBlastPolicy
{
    // Layered and isolated exterior parts are rejected by the existing hull
    // classifier. These remaining native component kinds are never main armor.
    internal static bool MainArmor(bool outerSupport,bool track,bool wheel,bool detachable)
        =>!outerSupport&&!track&&!wheel&&!detachable;

    // Points are in world metres relative to the blast, including nonuniform scale.
    // Project onto the face if possible, otherwise minimize along its three edges.
    internal static Vector3 Closest(Vector3 a, Vector3 b, Vector3 c)
    {
        var ab=b-a; var ac=c-a;
        var normal=Vector3.Cross(ab,ac);
        float area=normal.LengthSquared();
        if (area>1e-24f)
        {
            var q=normal*(Vector3.Dot(normal,a)/area);
            var aq=q-a;
            float u=Vector3.Dot(Vector3.Cross(aq,ac),normal);
            float v=Vector3.Dot(Vector3.Cross(ab,aq),normal);
            if(u>=0 && v>=0 && u+v<=area)return q;
        }
        var first=Edge(a,b); var second=Edge(b,c); var third=Edge(c,a);
        if(second.LengthSquared()<first.LengthSquared())first=second;
        return third.LengthSquared()<first.LengthSquared()?third:first;
    }

    private static Vector3 Edge(Vector3 a,Vector3 b)
    {
        var d=b-a;
        float length=d.LengthSquared();
        return length==0?a:a+d*Math.Clamp(-Vector3.Dot(a,d)/length,0,1);
    }

    // For a triangle crossing the inner sphere, only its portion strictly
    // outside the sphere can compete without a visibility check.
    internal static Vector3 OuterPoint(Vector3 from,Vector3 to,float near2)
    {
        for(int i=0;i<24;i++)
        {
            var mid=(from+to)*.5f;
            if(mid.LengthSquared()>near2)to=mid;else from=mid;
        }
        return to;
    }
}
