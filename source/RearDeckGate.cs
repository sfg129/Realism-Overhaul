using NV=System.Numerics.Vector3;
namespace ERRFO;

// Rows are vehicle-local broad-phase bounds for the two ventilation slots.
// Actual clipped corners and inclined blades are tested against the live sheets.
internal static class RearDeckGate
{
    internal static void Validate(string root,float[][] ports)
    {
        if(root is not ("T34 1940" or "T34 1941" or "T34" or "T34 1942 STZ" or "T34 1942 OT" or
           "T34 1943" or "T34 1943 Late" or "T34-85" or "T34-85 OT" or "SU-85" or "SU-85M" or "SU-100" or "SU-122")||
           ports.Length!=2||ports.Any(p=>p.Length!=6||p.Any(x=>!float.IsFinite(x))||
           p[0]>=p[1]||p[0]<-.76f||p[1]>.76f||p[2]>=p[3]||p[2]<-1.56f||p[3]>-.27f||
           Math.Abs(p[4]-1.52639f)>.001f||p[5] is <1.45f or >1.48f)||
           ports[0][1]>-.53f||ports[1][0]<.53f)
            throw new InvalidDataException("Invalid rear deck port scope: "+root);
    }
    internal static bool Cross(float[][] ports,NV origin,NV ray,out float entry)
    {
        entry=float.NaN;
        if(!(ray.Y<0))return false;
        foreach(var p in ports)
        {
            float at=(p[4]-origin.Y)/ray.Y;
            if(!(at>=0&&at<3))continue;
            var near=origin+ray*at;
            if(!(near.X>p[0]&&near.X<p[1]&&near.Z>p[2]&&near.Z<p[3]))continue;
            float below=(p[5]-origin.Y)/ray.Y;
            var end=origin+ray*below;
            if(!(below>at&&below<3&&Math.Abs(end.X)<.90f&&end.Z> -2.05f&&end.Z<-.24f))continue;
            entry=below;
            return true;
        }
        return false;
    }
}
