using UnityEngine;
namespace ERRFO;

// A finite calculation-only interior gate for exposed mechanisms and shutters.
// Its planes are not armor, collision geometry, or an opposite-wall charge.
internal static class GroundDamageRegion
{
    private sealed record Binding(Transform Frame,float[][] Planes,bool Assembly);
    private static readonly Dictionary<IntPtr,Binding> parts=new();
    private static readonly Dictionary<IntPtr,IntPtr[]> vehicles=new();
    internal static bool Required(VehicleDamagablePart part)=>parts.ContainsKey(part.Pointer)||GroundMechanismEntry.Contains(part);
    internal static bool Assembly(VehicleDamagablePart part)=>parts.TryGetValue(part.Pointer,out var binding)&&binding.Assembly||GroundMechanismEntry.Contains(part);
    internal static void Validate(float[][] planes)
    {
        if(planes.Length is <4 or >32||planes.Any(p=>p.Length!=4||p.Any(x=>!float.IsFinite(x))||
            p[0]*p[0]+p[1]*p[1]+p[2]*p[2]<.000001f))
            throw new InvalidDataException("Finite cannon damage-region planes");
    }
    internal static void Install(Vehicle vehicle,IEnumerable<(VehicleDamagablePart Part,Transform Frame,float[][] Planes,string? Assembly)> rows)
    {
        var ready=rows.ToArray();
        foreach(var r in ready)
        {
            if(r.Assembly==null)Validate(r.Planes);
            if(r.Frame==null||r.Part.rootVeh?.Pointer!=vehicle.Pointer)
                throw new InvalidDataException("Cannon damage-region owner");
        }
        Forget(vehicle);
        foreach(var r in ready)
        {
            parts.Add(r.Part.Pointer,new(r.Frame,r.Planes,r.Assembly!=null));
            if(r.Assembly!=null)ArmorViewerQueries.Register(vehicle,r.Part,false,false);
        }
        if(ready.Length>0)vehicles.Add(vehicle.Pointer,ready.Select(r=>r.Part.Pointer).ToArray());
    }
    internal static void Forget(Vehicle vehicle)
    {
        if(vehicles.Remove(vehicle.Pointer,out var ids))foreach(var id in ids)parts.Remove(id);
    }
    // Shared finite-plane test; full assembly and exposed-weapon routes keep
    // their own bounded data. Translation is subtracted in double precision.
    internal static bool Allows(VehicleDamagablePart part,Vector3 point,Vector3 direction)
        =>TryEntry(part,point,direction,out _);
    internal static bool TryEntry(VehicleDamagablePart part,Vector3 point,Vector3 direction,out float entry,bool preview=false)
        =>TryEntry(part,point,direction,out entry,out _,preview);
    internal static bool TryEntry(VehicleDamagablePart part,Vector3 point,Vector3 direction,out float entry,out VehicleDamagablePart? backing,bool preview=false)
        =>TryEntry(part,point,direction,GroundArmorOverlap.For(part),out entry,out backing,preview);
    internal static bool TryEntry(VehicleDamagablePart part,Vector3 point,Vector3 direction,GroundArmorOverlap.Surface? surface,out float entry,out VehicleDamagablePart? backing,bool preview=false)
    {
        backing=null;
        entry=float.PositiveInfinity;
        if(surface?.SleeveTurret is {} turret)
        {
            if(turret==null||surface.Frame==null){entry=float.NaN;return false;}
            var hit=surface.Frame.InverseTransformPoint(point);
            if(ShermanCollar.OnSleeve(hit.x,hit.y,hit.z))
            {
                var p=turret.InverseTransformPoint(point);
                var ray=turret.worldToLocalMatrix.MultiplyVector(direction);
                if(!ShermanCollar.Enters(p.x,p.y,p.z,ray.x,ray.y,ray.z))
                {entry=float.NaN;return false;}
            }
        }
        bool registered=parts.TryGetValue(part.Pointer,out var b);
        bool mechanism=GroundMechanismEntry.Contains(part);
        if(mechanism&&!registered)
        {
            return GroundMechanismEntry.TryEntry(part,point,direction,out entry,out backing);
        }
        if(!registered)return true;
        entry=float.NaN;
        if(b!.Frame==null||direction.sqrMagnitude<1e-12f)return false;
        if(b.Assembly){entry=T34VolumeArmor.DamageBoundary(part,point,direction,preview);return !float.IsNaN(entry);}
        var w=b.Frame.localToWorldMatrix;var inv=b.Frame.worldToLocalMatrix;
        double x=(double)point.x-w.m03,y=(double)point.y-w.m13,z=(double)point.z-w.m23;
        var o=new System.Numerics.Vector3((float)(inv.m00*x+inv.m01*y+inv.m02*z),
            (float)(inv.m10*x+inv.m11*y+inv.m12*z),(float)(inv.m20*x+inv.m21*y+inv.m22*z));
        var d=inv.MultiplyVector(direction.normalized);
        entry=Entry(b.Planes,o,new(d.x,d.y,d.z));
        if(mechanism&&GroundMechanismEntry.TryEntry(part,point,direction,out float mainEntry,out var realBacking)&&
            (float.IsNaN(entry)||realBacking!=null&&mainEntry<=entry+.003f))
        {entry=mainEntry;backing=realBacking;return true;}
        return !float.IsNaN(entry);
    }
    internal static bool Intersects(float[][] planes,System.Numerics.Vector3 origin,System.Numerics.Vector3 direction)
        =>!float.IsNaN(Entry(planes,origin,direction));
    internal static float Entry(float[][] planes,System.Numerics.Vector3 origin,System.Numerics.Vector3 direction)
    {
        if(!float.IsFinite(origin.X)||!float.IsFinite(origin.Y)||!float.IsFinite(origin.Z)||
            !float.IsFinite(direction.X)||!float.IsFinite(direction.Y)||!float.IsFinite(direction.Z)||direction.LengthSquared()<1e-12f)
            return float.NaN;
        double near=0,far=20;
        foreach(var p in planes)
        {
            double a=(double)p[0]*origin.X+(double)p[1]*origin.Y+(double)p[2]*origin.Z+p[3];
            double d=(double)p[0]*direction.X+(double)p[1]*direction.Y+(double)p[2]*direction.Z;
            if(Math.Abs(d)<1e-12){if(a>1e-7)return float.NaN;continue;}
            double t=-a/d;
            if(d<0)near=Math.Max(near,t);else far=Math.Min(far,t);
            if(far<=near+.002)return float.NaN;
        }
        return far>near+.002?(float)near:float.NaN;
    }
}
