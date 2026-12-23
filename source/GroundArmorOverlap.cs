using UnityEngine;
using NV=System.Numerics.Vector3;

namespace ERRFO;

// Fixed armor assemblies installed once after their query shapes exist.
// Role 0 is the fighting compartment, 1 the moving shield, 2 an outer support.
internal static class GroundArmorOverlap
{
    internal sealed record EntryShape(SteelVolumeMath.CavityMesh Geometry,float Scale);
    private static readonly Dictionary<(string,float),EntryShape> geometry=new();
    internal static EntryShape Shape(string key,float[][] vertices,int[][] faces,float scale)
    {
        if(!float.IsFinite(scale)||scale is <.0001f or >10000f||faces.Length is <1 or >5000)
            throw new InvalidDataException("Oriented overlap surface contract");
        if(geometry.TryGetValue((key,scale),out var cached))return cached;
        var v=scale==1?vertices:vertices.Select(p=>p.Select(x=>x*scale).ToArray()).ToArray();
        return geometry[(key,scale)]=new(new(v,EntryFaces(faces),open:true),scale);
    }
    // A front/back export may consist of several concatenated submeshes.
    // Fixed weapons instead supply the original oriented triangles only.
    internal static int[][] EntryFaces(int[][] faces)
    {
        int half=faces.Length/2;
        bool paired=half>0&&half*2==faces.Length;
        for(int i=0;paired&&i<half;i++)
        {
            var a=faces[i];var b=faces[i+half];
            paired=a.Length==3&&b.Length==3&&a[0]==b[0]&&a[1]==b[2]&&a[2]==b[1];
        }
        if(paired)return faces[..half];
        // Keep the first winding. Reject repeated forward faces and partial
        // reverse copies rather than silently changing the entry direction.
        var seen=new HashSet<(int,int,int)>(faces.Length);
        int count=0;int[][]? oriented=null;
        foreach(var f in faces)
        {
            if(f.Length!=3)throw new InvalidDataException("Invalid overlap triangle");
            int x=f[0],y=f[1],z=f[2];
            if(y<x&&y<z)(x,y,z)=(y,z,x);
            else if(z<x&&z<y)(x,y,z)=(z,x,y);
            if(!seen.Add((x,y,z)))throw new InvalidDataException("Repeated overlap triangle");
            if(seen.Contains((x,z,y)))
            {
                if(oriented==null)oriented=faces[..half];
                continue;
            }
            if(oriented!=null&&count<half)oriented[count]=f;
            count++;
        }
        if(count==faces.Length)return faces;
        if(count*2!=faces.Length)throw new InvalidDataException("Partial overlap backfaces");
        return oriented!;
    }
    internal sealed record Surface(VehicleDamagablePart Part,Transform Axis,int Role,bool FrontOnly,
        Collider[] Colliders,EntryShape? Entry,string Entity,Transform Frame,Vector3 EntryDirection,Transform? SleeveTurret)
    {
        internal Surface[] Assembly=Array.Empty<Surface>();
        internal Surface[][] Entities=Array.Empty<Surface[]>();
        internal long EntityKey;
    }
    private static readonly Dictionary<IntPtr,Surface> parts=new();
    private static readonly Dictionary<IntPtr,IntPtr[]> vehicles=new();
    internal static Surface? For(VehicleDamagablePart part)=>parts.GetValueOrDefault(part.Pointer);
    internal static long Entity(IntPtr part)=>parts.GetValueOrDefault(part)?.EntityKey??0;
    internal static bool OuterSupport(VehicleDamagablePart part)=>GroundDamageRegion.Required(part)||For(part) is {} s&&(s.FrontOnly||s.Role==2);
    internal static void Forget(Vehicle vehicle)
    {
        if(vehicles.Remove(vehicle.Pointer,out var ids))foreach(var id in ids)parts.Remove(id);
    }
    internal static void Install(Vehicle vehicle,IEnumerable<(string Group,VehicleDamagablePart Part,Transform Axis,int Role,bool FrontOnly,EntryShape? Entry,string Entity,Transform Frame,Vector3 EntryDirection,bool EntryOnly,Transform? SleeveTurret)> source,Dictionary<VehicleDamagablePart,Collider[]> shapes)
    {
        var prepared=new List<Surface>();
        foreach(var group in source.GroupBy(s=>s.Group))
        {
            var assembly=group.Select(s=>new Surface(s.Part,s.Axis,s.Role,s.FrontOnly,shapes.TryGetValue(s.Part,out var added)?added:s.Part.GetComponents<Collider>().ToArray(),s.Entry,s.Entity,s.Frame,s.EntryDirection,s.SleeveTurret)).ToArray();
            bool entryOnly=group.All(s=>s.EntryOnly&&s.Role==0&&s.Entry!=null)&&assembly.Select(s=>s.Entity).Distinct().Count()==1;
            if(!assembly.Any(s=>s.Role==0)||!entryOnly&&!assembly.Any(s=>s.Role==1)||!entryOnly&&group.Any(s=>s.EntryOnly)||assembly.Length>32||
                assembly.Any(s=>s.Part.rootVeh?.Pointer!=vehicle.Pointer||s.Colliders.Length==0||s.Axis==null))
                throw new InvalidDataException("Incomplete overlap assembly: "+group.Key);
            if(assembly.Any(s=>s.Entry!=null)&&assembly.Any(s=>s.Entry==null||s.Entity.Length==0))
                throw new InvalidDataException("Mixed legacy/oriented overlap assembly: "+group.Key);
            var entities=assembly.Where(s=>s.Entry!=null).GroupBy(s=>s.Entity).Select(g=>g.ToArray()).ToArray();
            foreach(var s in assembly)
            {
                s.Assembly=assembly;
                s.Entities=entities;
                if(s.Entry!=null)s.EntityKey=assembly.First(p=>p.Entity==s.Entity).Part.Pointer.ToInt64();
                prepared.Add(s);
            }
        }
        Forget(vehicle);
        foreach(var s in prepared)parts[s.Part.Pointer]=s;
        if(prepared.Count>0)vehicles[vehicle.Pointer]=prepared.Select(s=>s.Part.Pointer).ToArray();
    }
    internal static bool Frontal(Surface source,Vector3 direction)=>direction.sqrMagnitude>1e-8f&&
        Vector3.Dot(direction.normalized,source.Axis.forward)<-.5f;
    private static void Local(Surface surface,Vector3 point,Vector3 direction,out NV origin,out NV ray)
    {
        var frame=surface.Frame;var world=frame.localToWorldMatrix;var inv=frame.worldToLocalMatrix;
        double x=(double)point.x-world.m03,y=(double)point.y-world.m13,z=(double)point.z-world.m23;
        float scale=surface.Entry!.Scale;
        origin=new((float)(inv.m00*x+inv.m01*y+inv.m02*z)*scale,(float)(inv.m10*x+inv.m11*y+inv.m12*z)*scale,(float)(inv.m20*x+inv.m21*y+inv.m22*z)*scale);
        var d=inv.MultiplyVector(direction);ray=new(d.x*scale,d.y*scale,d.z*scale);
    }
    internal static bool ExitSurface(VehicleDamagablePart part,Vector3 point,Vector3 direction)
        =>EntryFacing(part,point,direction)<0;
    internal static bool AcceptBacking(VehicleDamagablePart part,Vector3 direction)=>For(part) is not {} s||AcceptBacking(s,direction);
    // A closure is required only when the ray enters its outside sector.
    // Parallel rays can hit an exposed rim after already entering the crew
    // compartment; that rim must not postpone damage until a rear cover.
    private static bool GateAllows(float dot,float gateLength,float rayLength)=>
        gateLength==0||dot < -gateLength*rayLength*.00001f;
    private static bool AcceptBacking(Surface s,Vector3 direction)
    {
        var entry=s.EntryDirection;
        if(entry.x==0&&entry.y==0&&entry.z==0)return true;
        var gate=s.Frame.localToWorldMatrix.MultiplyVector(entry);
        return GateAllows(gate.x*direction.x+gate.y*direction.y+gate.z*direction.z,
            MathF.Sqrt(gate.x*gate.x+gate.y*gate.y+gate.z*gate.z),
            MathF.Sqrt(direction.x*direction.x+direction.y*direction.y+direction.z*direction.z));
    }
    private static bool Active(Surface surface)
    {
        if(!surface.Part.gameObject.activeInHierarchy)return false;
        foreach(var c in surface.Colliders)if(c!=null&&c.enabled&&c.gameObject.activeInHierarchy)return true;
        return false;
    }
    internal static int EntryFacing(VehicleDamagablePart part,Vector3 point,Vector3 direction)
    {
        var surface=For(part);if(surface?.Entry==null||direction.sqrMagnitude<1e-8f)return 0;
        direction.Normalize();Local(surface,point,direction,out var o,out var d);o-=d*.003f;
        return surface.Entry.Geometry.FirstHit(o,d,out float at,out float facing)&&Math.Abs(at-.003f)<.001f?
            facing<-.0001f?-1:facing>.0001f?1:0:0;
    }
    internal static VehicleDamagablePart? Backing(Surface source,Vector3 point,Vector3 direction,float entryLimit=3)
    {
        if(direction.sqrMagnitude<1e-8f)return null;
        direction.Normalize();
        float nearest=Math.Min(12,entryLimit);VehicleDamagablePart? found=null;
        if(nearest<=.0001f)return null; // already entered the finite crew region
        if(source.Entry!=null)
        {
            // Find the FIRST crossing of each real entity, across all its query
            // chunks. Skipping exits while searching for an entry can select
            // an inward rendering skin on the opposite wall of an open turret.
            foreach(var entity in source.Entities)
            {
                if(entity[0].Entity==source.Entity||GroundLayeredArmor.PassedEntity(entity[0].EntityKey))continue;
                float first=nearest,facing=0;Surface? barrier=null;
                IntPtr frame=IntPtr.Zero;float scale=0;NV o=default,d=default;
                foreach(var candidate in entity)
                {
                    if(candidate.Role==2||!Active(candidate)||!AcceptBacking(candidate,direction))continue;
                    if(frame!=candidate.Frame.Pointer||scale!=candidate.Entry!.Scale)
                    {Local(candidate,point,direction,out o,out d);frame=candidate.Frame.Pointer;scale=candidate.Entry!.Scale;}
                    if(candidate.Entry!.Geometry.FirstHit(o-d*.0015f,d,out float at,out float sign)&&at>=0&&
                        (at<first-1e-6f||Math.Abs(at-first)<=1e-6f&&sign>facing))
                    {first=at;facing=sign;barrier=candidate;}
                }
                if(barrier!=null&&facing>0){nearest=first;found=barrier.Part;}
            }
            return found;
        }
        const float rewind=GroundLayeredArmor.Rewind;
        var ray=new Ray(point-direction*rewind,direction);
        nearest+=rewind;
        foreach(var candidate in source.Assembly)
        {
            // Same assembly walls are not independently layered. Outer supports
            // require a real shield/compartment behind them, not another support.
            if(candidate.Role==source.Role||candidate.Role==2||candidate.Part==null||candidate.Axis==null||
                !candidate.Part.gameObject.activeInHierarchy||GroundLayeredArmor.Traversed(candidate.Part.Pointer))continue;
            foreach(var collider in candidate.Colliders)
                if(collider!=null&&collider.enabled&&collider.gameObject.activeInHierarchy&&
                    // Slanted shield wings still belong to its front. Reject
                    // horizontal roofs, lateral edges and rear faces instead
                    // of discarding the visible slanted armor at 60 degrees.
                    collider.Raycast(ray,out var hit,nearest)&&GroundLayeredArmor.Forward(hit.distance-rewind)&&
                    Vector3.Dot(hit.normal,candidate.Axis.forward)>.15f)
                {nearest=hit.distance;found=candidate.Part;}
        }
        return found;
    }
}
