using UnityEngine;
using NV=System.Numerics.Vector3;
namespace ERRFO;

// Exposed weapons may lead into an open crew compartment. Only the first
// crossing of a real main-armor entity is relevant: an entry must still be
// penetrated; an exit needs an interior region or transverse confirmation.
// This never turns the opposite wall into another required armor layer.
internal static class GroundMechanismEntry
{
    internal sealed class Region {public string path{get;set;}="";public float[][] planes{get;set;}=Array.Empty<float[]>();}
    private sealed record Boundary(VehicleDamagablePart Part,Transform Frame,GroundArmorOverlap.EntryShape Shape,Collider[] Colliders);
    private sealed record Binding(Boundary[][] Main,Boundary[][] Extras,(Transform Frame,float[][] Planes)[] Regions)
    {
        internal List<(VehicleDamagablePart Part,float[][] Ports)>? Covers;
    }
    private sealed record Cover(Binding Binding,Transform Root,Boundary Deck,float[][] Ports);
    private static readonly Dictionary<IntPtr,Cover> covers=new();
    internal static bool IsDeckCover(VehicleDamagablePart part)=>covers.ContainsKey(part.Pointer);
    // On the rim of the housing the sheets can meet less than 2 mm apart.
    internal const float DeckAdvance=.00002f;
    private static readonly Dictionary<IntPtr,Binding> parts=new();
    private static readonly Dictionary<IntPtr,VehicleDamagablePart> liveParts=new();
    private static readonly Dictionary<IntPtr,IntPtr[]> vehicles=new();
    private static readonly Dictionary<IntPtr,Binding> owners=new();
    private static readonly Dictionary<IntPtr,List<VehicleDamagablePart>> pending=new();
    internal static bool Contains(VehicleDamagablePart part)=>parts.ContainsKey(part.Pointer);
    internal static void Forget(Vehicle vehicle)
    {
        if(vehicles.Remove(vehicle.Pointer,out var ids))foreach(var id in ids){parts.Remove(id);liveParts.Remove(id);}
        if(owners.Remove(vehicle.Pointer,out var old)&&old.Covers!=null)
            foreach(var c in old.Covers)covers.Remove(c.Part.Pointer);
        pending.Remove(vehicle.Pointer);
    }
    internal static void Add(Vehicle vehicle,VehicleDamagablePart part)
    {
        if(!GroundArmorGeometry.Applies(vehicle.gameObject.name)||parts.ContainsKey(part.Pointer))return;
        if(!owners.TryGetValue(vehicle.Pointer,out var binding))
        {if(!pending.TryGetValue(vehicle.Pointer,out var list))pending[vehicle.Pointer]=list=new();if(!list.Any(p=>p.Pointer==part.Pointer))list.Add(part);return;}
        parts.Add(part.Pointer,binding);liveParts[part.Pointer]=part;
        var ids=vehicles.GetValueOrDefault(vehicle.Pointer)??Array.Empty<IntPtr>();vehicles[vehicle.Pointer]=ids.Append(part.Pointer).ToArray();
    }
    internal static void Install(Vehicle vehicle,IEnumerable<(VehicleDamagablePart Part,Transform Frame,GroundArmorOverlap.EntryShape Shape,string Entity,bool Layer)> boundaries,IEnumerable<VehicleDamagablePart> mechanisms,IEnumerable<(Transform Frame,float[][] Planes)> regions,
        VehicleDamagablePart? deck,List<(VehicleDamagablePart Part,float[][] Ports)>? deckCovers,Dictionary<VehicleDamagablePart,Collider[]> shapes)
    {
        var previous=(vehicles.GetValueOrDefault(vehicle.Pointer)??Array.Empty<IntPtr>()).Select(id=>liveParts.GetValueOrDefault(id)).Where(p=>p!=null).Select(p=>p!);
        var weapons=mechanisms.Concat(previous).Concat(pending.GetValueOrDefault(vehicle.Pointer)??Enumerable.Empty<VehicleDamagablePart>()).Where(p=>p!=null).DistinctBy(p=>p.Pointer).ToArray();Forget(vehicle);
        var source=boundaries.ToArray();
        Boundary[][] Prepare(bool layer)=>source.Where(r=>r.Layer==layer).GroupBy(r=>(r.Frame.Pointer,r.Entity)).Select(g=>g.Select(r=>new Boundary(r.Part,r.Frame,r.Shape,shapes.TryGetValue(r.Part,out var added)?added:r.Part.GetComponents<Collider>().ToArray())).ToArray()).ToArray();
        var main=Prepare(false);var extra=Prepare(true);
        if(main.Length==0||weapons.Any(p=>p.rootVeh?.Pointer!=vehicle.Pointer)||main.Concat(extra).SelectMany(g=>g).Any(p=>p.Part.rootVeh?.Pointer!=vehicle.Pointer||p.Colliders.Length==0))
            throw new InvalidDataException("Exposed weapon main-boundary ownership");
        var air=regions.ToArray();foreach(var r in air)GroundDamageRegion.Validate(r.Planes);
        var binding=new Binding(main,extra,air);owners.Add(vehicle.Pointer,binding);
        if(deckCovers!=null)
        {
            if(deck==null)throw new InvalidDataException("Rear deck has no internal sheet");
            var sheet=main.SelectMany(g=>g).Single(s=>s.Part.Pointer==deck.Pointer);
            binding.Covers=deckCovers;
            foreach(var c in deckCovers)covers.Add(c.Part.Pointer,new(binding,vehicle.transform,sheet,c.Ports));
        }
        // The geometry owner already registered the display category. A
        // conditional damage path can belong to either an outer or a main part.
        foreach(var weapon in weapons){parts.Add(weapon.Pointer,binding);liveParts[weapon.Pointer]=weapon;}
        vehicles.Add(vehicle.Pointer,weapons.Select(p=>p.Pointer).ToArray());
    }
    internal static bool OpenDeck(VehicleDamagablePart part,Vector3 point,Vector3 direction,out float entry)
    {
        entry=float.NaN;
        if(!covers.TryGetValue(part.Pointer,out var c)||c.Root==null||direction.sqrMagnitude<1e-12f||
           c.Deck.Part==null||c.Deck.Frame==null||!c.Deck.Part.gameObject.activeInHierarchy)return false;
        bool active=false;
        foreach(var collider in c.Deck.Colliders)
            if(collider!=null&&collider.enabled&&collider.gameObject.activeInHierarchy){active=true;break;}
        if(!active)return false;
        direction.Normalize();
        var w=c.Root.localToWorldMatrix;var inv=c.Root.worldToLocalMatrix;
        double x=(double)point.x-w.m03,y=(double)point.y-w.m13,z=(double)point.z-w.m23;
        var o=new NV((float)(inv.m00*x+inv.m01*y+inv.m02*z),(float)(inv.m10*x+inv.m11*y+inv.m12*z),(float)(inv.m20*x+inv.m21*y+inv.m22*z));
        var v=inv.MultiplyVector(direction);
        if(!RearDeckGate.Cross(c.Ports,o,new NV(v.x,v.y,v.z),out float below))return false;
        // Match the continuation origin; surfaces already passed must not
        // masquerade as a downstream plate when sheets meet along an edge.
        First(c.Binding.Main,part,point,direction,below,out _,out var inner,advance:DeckAdvance);
        if(inner!=null)return false;
        First(c.Binding.Extras,part,point,direction,below,out _,out var outer,advance:DeckAdvance);
        if(outer!=null)return false;
        entry=below;
        return true;
    }
    internal static bool Decision(float distance,float facing,out float entry)
    {
        entry=float.NaN;
        if(!float.IsFinite(distance)||distance<0||distance>12||!float.IsFinite(facing)||Math.Abs(facing)<.00001f)return false;
        entry=facing>0?distance+.003f:0;return true;
    }
    internal static bool Resolve(float distance,float facing,float interior,out float entry,out bool blocked)
    {
        blocked=false;entry=float.NaN;
        bool surface=Decision(distance,facing,out float boundary);
        bool air=float.IsFinite(interior)&&interior>=0&&interior<=12;
        if(air&&(!surface||distance>interior+.0015f||facing<0)){entry=interior;return true;}
        if(!surface||facing<0)return false;
        entry=boundary;blocked=facing>0;return true;
    }
    private static float First(Boundary[][] groups,VehicleDamagablePart part,Vector3 point,Vector3 direction,float limit,out float sign,out VehicleDamagablePart? owner,bool entriesOnly=false,float advance=-.0015f)
    {
        float nearest=limit;sign=0;owner=null;
        foreach(var entity in groups)
        {
            float at=nearest,facing=0;VehicleDamagablePart? candidate=null;
            foreach(var surface in entity)
            {
                if(surface.Part==null||surface.Part.Pointer==part.Pointer||surface.Frame==null||!surface.Part.gameObject.activeInHierarchy)continue;
                bool active=false;foreach(var c in surface.Colliders)if(c!=null&&c.enabled&&c.gameObject.activeInHierarchy){active=true;break;}if(!active)continue;
                var w=surface.Frame.localToWorldMatrix;var inv=surface.Frame.worldToLocalMatrix;
                double x=(double)point.x-w.m03,y=(double)point.y-w.m13,z=(double)point.z-w.m23;
                float scale=surface.Shape.Scale;
                var o=new NV((float)(inv.m00*x+inv.m01*y+inv.m02*z)*scale,(float)(inv.m10*x+inv.m11*y+inv.m12*z)*scale,(float)(inv.m20*x+inv.m21*y+inv.m22*z)*scale);
                var v=inv.MultiplyVector(direction);var d=new NV(v.x*scale,v.y*scale,v.z*scale);
                if(surface.Shape.Geometry.FirstHit(o+d*advance,d,out float hit,out float normal)&&hit>=0&&
                    (hit<at-1e-6f||Math.Abs(hit-at)<=1e-6f&&normal>facing))
                {at=hit;facing=normal;candidate=surface.Part;}
            }
            if(candidate!=null&&(!entriesOnly||facing>0)&&(at<nearest-1e-6f||Math.Abs(at-nearest)<=1e-6f&&facing>sign)){nearest=at;sign=facing;owner=candidate;}
        }
        return nearest;
    }
    internal static bool TryEntry(VehicleDamagablePart part,Vector3 point,Vector3 direction,out float entry,out VehicleDamagablePart? backing)
    {
        entry=float.NaN;backing=null;
        if(!parts.TryGetValue(part.Pointer,out var binding)||direction.sqrMagnitude<1e-12f)return false;
        direction.Normalize();float nearest=First(binding.Main,part,point,direction,12,out float sign,out var owner);
        float interior=float.PositiveInfinity;
        foreach(var region in binding.Regions)
        {
            if(region.Frame==null||!region.Frame.gameObject.activeInHierarchy)continue;
            var w=region.Frame.localToWorldMatrix;var inv=region.Frame.worldToLocalMatrix;
            double x=(double)point.x-w.m03,y=(double)point.y-w.m13,z=(double)point.z-w.m23;
            var o=new NV((float)(inv.m00*x+inv.m01*y+inv.m02*z),(float)(inv.m10*x+inv.m11*y+inv.m12*z),(float)(inv.m20*x+inv.m21*y+inv.m22*z));
            var ray=inv.MultiplyVector(direction);
            float start=GroundDamageRegion.Entry(region.Planes,o,new(ray.x,ray.y,ray.z));
            if(!float.IsNaN(start))interior=Math.Min(interior,start);
        }
        // An exposed return or the back of a neighbouring mount can present an
        // outward crossing even when the shot never traverses the hull. Require
        // evidence of enclosed space on both sides of the actual segment.
        if(owner!=null&&sign<0&&interior>nearest)
        {
            var across=Vector3.Cross(direction,part.rootVeh.transform.up);
            if(across.sqrMagnitude<.01f)across=Vector3.Cross(direction,part.rootVeh.transform.right);
            across.Normalize();
            float probe=Math.Max(0,nearest-Math.Min(.025f,nearest*.5f));
            var sample=point+direction*probe;
            First(binding.Main,part,sample,across,12,out var left,out var leftWall);
            First(binding.Main,part,sample,-across,12,out var right,out var rightWall);
            if(leftWall==null||rightWall==null||left>=0||right>=0)return false;
            interior=probe;
        }
        if(!Resolve(owner==null?float.NaN:nearest,sign,interior,out entry,out bool blocked))return false;
        if(!blocked&&entry>.002f)
        {
            // A real external plate before the proven interior is also paid
            // through normal nearest-hit continuation, never skipped by a gun.
            First(binding.Extras,part,point,direction,entry+.0015f,out float extraFacing,out var extraOwner,true);
            if(extraOwner!=null&&extraFacing>0){backing=extraOwner;return true;}
        }
        if(blocked)backing=owner;
        return true;
    }
}
