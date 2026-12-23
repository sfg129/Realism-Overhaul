using System.Numerics;
namespace ERRFO;

// Validate the actual native contact, not an inverse-world round trip of a
// distant ray origin. A cooked face is a hint until its geometry is confirmed.
internal static class ArmorBatchHitMap
{
    private const float Tolerance=.002f;
    internal static Vector3 LocalOrigin(Vector3 origin,Matrix4x4 matrix,Matrix4x4 inverse)
        =>Vector3.TransformNormal(origin-matrix.Translation,inverse);
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private static double Dot(Vector3 a,Vector3 b)=>(double)a.X*b.X+(double)a.Y*b.Y+(double)a.Z*b.Z;
    private static bool Contact(ArmorBatchTree.Triangle triangle,Matrix4x4 relative,Vector3 normal)
    {
        var a=Vector3.Transform(triangle.A,relative);var b=Vector3.Transform(triangle.B,relative);var c=Vector3.Transform(triangle.C,relative);
        float distance=ArmorBatchTree.DistanceSquared(Vector3.Zero,a,b,c);
        if(!float.IsFinite(distance)||distance>Tolerance*Tolerance)return false;
        // Transform edges before translation. Subtracting transformed vertices can lose the short edge of a sliver.
        var cross=Vector3.Cross(Vector3.TransformNormal(triangle.B-triangle.A,relative),
            Vector3.TransformNormal(triangle.C-triangle.A,relative));double area=Dot(cross,cross),n2=Dot(normal,normal),dot=Dot(cross,normal);
        // Back-face hits may flip the normal. Keep that native normal intact.
        return area>1e-30&&n2>1e-20&&dot*dot>=.999*.999*area*n2;
    }
    internal static bool Resolve(ArmorBatchTree tree,Matrix4x4 matrix,Matrix4x4 inverse,
        Vector3 origin,Vector3 direction,float maximum,Vector3 point,Vector3 normal,float distance,uint nativeFace,
        bool backfaces,out int triangle,out bool recovered,out string reason)
    {
        triangle=-1;recovered=false;reason="invalid native ray contact";
        if(!Finite(origin)||!Finite(direction)||!Finite(point)||!Finite(normal)||!float.IsFinite(distance)||distance<0
            ||float.IsNaN(maximum)||maximum<0||distance>maximum+Tolerance)return false;
        double x=(double)origin.X-point.X+(double)direction.X*distance;
        double y=(double)origin.Y-point.Y+(double)direction.Y*distance;
        double z=(double)origin.Z-point.Z+(double)direction.Z*distance;
        if(x*x+y*y+z*z>Tolerance*Tolerance){reason="native point does not match ray distance";return false;}
        var relative=matrix;relative.Translation-=point;
        if(nativeFace<tree.Triangles.Length&&Contact(tree.Triangles[nativeFace],relative,normal))
        {triangle=(int)nativeFace;reason="native contact geometry verified";return true;}
        reason=nativeFace>=tree.Triangles.Length?"native face outside source mesh":"native face geometry mismatch";
        // Re-anchor the same ray at the native distance in double precision.
        // A nearest-per-member ray can lose a valid second face of that very
        // member. Keep the original interval, maximum and normal requirements.
        double before=Math.Min((double)distance,Tolerance);
        double after=Math.Min((double)maximum-distance,Tolerance);
        if(before+after<0)return false;
        var start=new Vector3((float)(x-relative.M41-direction.X*before),
                              (float)(y-relative.M42-direction.Y*before),
                              (float)(z-relative.M43-direction.Z*before));
        var localStart=Vector3.TransformNormal(start,inverse);
        var localDir=Vector3.TransformNormal(direction,inverse);
        if(!Finite(localStart)||!Finite(localDir)){reason="invalid local contact ray";return false;}
        // A rounded ray can cross a seam and miss the true triangle while
        // hitting another owner. Nearby matches may veto, never grant a hit.
        var center=Vector3.TransformNormal(-relative.Translation,inverse);
        var extent=Tolerance*new Vector3(new Vector3(inverse.M11,inverse.M21,inverse.M31).Length(),
            new Vector3(inverse.M12,inverse.M22,inverse.M32).Length(),new Vector3(inverse.M13,inverse.M23,inverse.M33).Length());
        if(!Finite(center)||!Finite(extent)){reason="invalid local contact bounds";return false;}
        Span<int> ids=stackalloc int[128];
        int n=tree.Window(center,extent+new Vector3(1e-5f),ids);
        if(n<0){reason="native contact window overflow";return false;}
        int owner=-1;double best=double.PositiveInfinity;
        for(int i=0;i<n;i++)
        {
            int id=ids[i];var candidate=tree.Triangles[id];
            if(!Contact(candidate,relative,normal))continue;
            if(owner>=0&&owner!=candidate.Owner)
            {triangle=-1;reason="ambiguous logical parts at native contact";return false;}
            owner=candidate.Owner;
            if(!ArmorBatchTree.Intersect(candidate,localStart,localDir,(float)(before+after),backfaces,out var hit))continue;
            double error=Math.Abs(hit.Distance-before);
            if(error<best){triangle=id;best=error;}
        }
        if(triangle<0){if(owner>=0)reason="native contact misses local ray window";return false;}
        recovered=true;return true;
    }
}
