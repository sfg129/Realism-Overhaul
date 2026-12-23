using System.Numerics;

namespace ERRFO;

// Pure calculations shared by the runtime and the offline regression tests.
internal readonly record struct ProtectionLayer(float Distance, float Thickness, float Cosine = 1);
internal readonly record struct ArmorTrace(bool Passed, float Remaining, float BeforeLast, float LastThickness);
internal static class AircraftProtectionMath
{
    // Aircraft-local axes: follow the airframe, not the world's vertical axis.
    internal static Vector3 CrewBoxCenter(Vector3 root) => root + new Vector3(0,.2f,0);
    internal static Vector3 CrewBoxHalf => new(.2f,.6f,.2f);
    internal static int Glass(float physicalMm) => (int)MathF.Ceiling(physicalMm * .2f);
    internal static bool ExteriorPassed(float penetration,float armor)
        =>float.IsFinite(penetration) && penetration>MathF.Max(0,armor);
    internal static float StructureMultiplier(int previous) => MathF.Max(0, 1 - previous * .20f);
    internal static float CrewStructureMultiplier(int previous) => MathF.Max(0,1-previous*.25f);
    internal static (int Min,int Max) CrewRange(float caliber,bool antiTank)
        => antiTank || caliber>=20 ? (60,180) : caliber>=10 ? (40,160) : (10,110);
    internal static ArmorTrace Penetrate(float penetration, IEnumerable<ProtectionLayer> layers,Func<ProtectionLayer,float>? resistance=null)
    {
        float last = 0,before = penetration;
        foreach (var layer in layers.OrderBy(x => x.Distance))
        {
            if (layer.Thickness <= 0) continue;
            last = resistance?.Invoke(layer) ?? layer.Thickness / MathF.Max(.0001f, MathF.Abs(layer.Cosine));
            before = penetration;
            if (penetration <= last) return new(false, penetration, before, last);
            penetration -= last;
        }
        return new(true, penetration, before, last);
    }
    internal static float CrewArmorMultiplier(ArmorTrace trace)
    {
        if(!trace.Passed)return 0;
        if(trace.LastThickness<=0)return 1;
        float ratio=trace.BeforeLast/trace.LastThickness;
        return ratio<1.5f?.5f:ratio<2?.75f:1;
    }
    internal static float Blast(IEnumerable<ProtectionLayer> layers, float penetration, bool crew)
    {
        int count=0;float armor=1;
        foreach (var layer in layers)
        {
            count++;
            // Absolute plate thickness: blast protection never uses incidence cosine.
            // Mutually exclusive tiers per barrier, then multiply across barriers.
            if(layer.Thickness>penetration*2){if(crew)return 0;armor*=.2f;}
            else if(layer.Thickness>penetration)armor*=crew?.2f:.4f;
        }
        return MathF.Max(0,1-count*(crew?.2f:.1f))*armor;
    }
    // Parameter t is measured along the aircraft-local ray. Transforming the ray
    // into an individual collider's frame must not normalize its direction again.
    internal static bool Box(Vector3 origin, Vector3 direction, Vector3 center, Vector3 half, out float enter, out float exit)
    {
        enter = float.NegativeInfinity; exit = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            float p = i == 0 ? origin.X-center.X : i == 1 ? origin.Y-center.Y : origin.Z-center.Z;
            float v = i == 0 ? direction.X : i == 1 ? direction.Y : direction.Z;
            float h = i == 0 ? half.X : i == 1 ? half.Y : half.Z;
            if (MathF.Abs(v) < 1e-7f) { if (MathF.Abs(p) > h) return false; continue; }
            float a = (-h-p)/v,b = (h-p)/v;
            if (a>b) (a,b)=(b,a);
            enter=MathF.Max(enter,a);exit=MathF.Min(exit,b);
            if (exit<enter) return false;
        }
        return exit>=0;
    }
    internal static bool Sphere(Vector3 o, Vector3 d, Vector3 center, float radius, out float enter, out float exit)
    {
        var p=o-center;float a=Vector3.Dot(d,d),b=Vector3.Dot(p,d),c=Vector3.Dot(p,p)-radius*radius;
        float disc=b*b-a*c;enter=exit=0;if(a<1e-12f||disc<0)return false;
        float root=MathF.Sqrt(disc);enter=(-b-root)/a;exit=(-b+root)/a;return true;
    }
    internal static bool Capsule(Vector3 o, Vector3 d, Vector3 center, float radius, float height, int axis, out float enter, out float exit)
    {
        Vector3 n=axis==0?Vector3.UnitX:axis==1?Vector3.UnitY:Vector3.UnitZ;
        float half=MathF.Max(0,height*.5f-radius);var p=o-center;
        var pd=p-n*Vector3.Dot(p,n);var dd=d-n*Vector3.Dot(d,n);
        var candidates=new List<float>(6);
        float a=Vector3.Dot(dd,dd),b=Vector3.Dot(pd,dd),c=Vector3.Dot(pd,pd)-radius*radius;
        if(a>1e-12f && b*b-a*c>=0)
        {
            float root=MathF.Sqrt(b*b-a*c);
            foreach(float t in new[]{(-b-root)/a,(-b+root)/a})
                if(MathF.Abs(Vector3.Dot(p+d*t,n))<=half+1e-5f)candidates.Add(t);
        }
        foreach(int side in new[]{-1,1})
            if(Sphere(o,d,center+n*(half*side),radius,out float s,out float e))
                foreach(float t in new[]{s,e})if(Vector3.Dot(p+d*t,n)*side>=half-1e-5f)candidates.Add(t);
        enter=exit=0;if(candidates.Count<2)return false;enter=candidates.Min();exit=candidates.Max();return exit>=0;
    }
}

internal sealed record AircraftArmorPanel(string Name, Vector3 Center, Vector3 Normal, Vector3 Right,
    float Width, float Height, float Thickness, bool Exterior = false)
{
    internal (Vector3 Center,Vector3 Normal)[]? ClipPlanes {get;init;}
    internal string? ClipGroup {get;init;}
    internal Vector2[]? Polygon2D {get;init;}
    internal bool? PhysicalOverride {get;init;}
    internal bool Intersect(Vector3 origin,Vector3 direction,out ProtectionLayer layer)
    {
        float dot=Vector3.Dot(direction,Normal);layer=default;if(MathF.Abs(dot)<1e-6f)return false;
        float t=Vector3.Dot(Center-origin,Normal)/dot;if(t<0)return false;
        Vector3 offset=origin+direction*t-Center,up=Vector3.Cross(Normal,Right);
        if(MathF.Abs(Vector3.Dot(offset,Right))>Width*.5f || MathF.Abs(Vector3.Dot(offset,up))>Height*.5f)return false;
        if(Polygon2D!=null)
        {
            var point=new Vector2(Vector3.Dot(offset,Right)/Width,Vector3.Dot(offset,up)/Height);
            for(int i=0;i<Polygon2D.Length;i++)
            {var a=Polygon2D[i];var b=Polygon2D[(i+1)%Polygon2D.Length];if((b.X-a.X)*(point.Y-a.Y)-(b.Y-a.Y)*(point.X-a.X)<-1e-6f)return false;}
        }
        if(ClipPlanes!=null)foreach(var plane in ClipPlanes)
            if(Vector3.Dot(origin+direction*t-plane.Center,plane.Normal)>.0005f)return false;
        layer=new(t,Thickness,MathF.Abs(dot));return true;
    }
}
