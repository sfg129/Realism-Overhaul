using NV=System.Numerics.Vector3;
namespace ERRFO;

// An authored straight path inside steel, inferred from the three penetration
// nodes. This is not a reconstruction of a unique physical curved trajectory.
internal static class VolumeDeflection
{
    private readonly record struct Nodes(float At30,float At60);
    private static readonly Dictionary<FinalAmmoTables.Rule,Nodes> nodes=new();
    internal static void Clear()=>nodes.Clear();
    internal static void Prepare(IEnumerable<FinalAmmoTables.Rule> rules)
    {
        foreach(var rule in rules)
            if(((rule.Type is 0 or 3)||rule.ArmorAp)&&rule.Angles.Length==3)ExtraAngle(rule,0);
    }
    internal static bool Covered(NV start,NV direction,float end,NV point,NV incoming)
    {
        if(NV.Dot(direction,incoming)<=.9999f)return false;
        var delta=point-start;float along=NV.Dot(delta,direction);
        return along>=-.001f&&along<=end+.002f&&(delta-direction*along).LengthSquared()<=.000004f;
    }
    internal static FinalAmmoTables.Rule? Rule(BulletData? ammo)
        =>ammo!=null&&ammo.shellType is ShellType.AP or ShellType.APHE
            &&FinalAmmoTables.Find(ammo,out var rule)&&rule.Angles.Length==3?rule:null;
    internal static float ExtraAngle(FinalAmmoTables.Rule rule,float physicalAngle)
    {
        if(!nodes.TryGetValue(rule,out var n))
        {
            var a=rule.Angles;
            if(a.Length!=3||!a.All(float.IsFinite)||a[0]<=0||a.Any(v=>v<0||v>a[0]))
                throw new InvalidDataException("Invalid volume deflection nodes: "+rule.Name);
            const float degrees=180/MathF.PI;
            n=new(MathF.Acos(a[1]/a[0])*degrees-30,MathF.Acos(a[2]/a[0])*degrees-60);
            nodes.Add(rule,n);
        }
        float angle=Math.Clamp(physicalAngle,0,90);
        // 0 and 90 degrees have zero EXTRA angle. At the grazing endpoint the
        // total steel angle remains 90, rather than wrapping through the plate.
        return angle<=30?n.At30*angle/30:angle<=60?n.At30+(n.At60-n.At30)*(angle-30)/30:
            n.At60*(90-angle)/30;
    }
    internal static bool Direction(FinalAmmoTables.Rule rule,NV incoming,NV outward,out NV result,out float extra)
    {
        result=incoming;extra=0;
        if(incoming.LengthSquared()<1e-12f||outward.LengthSquared()<1e-12f)
            throw new InvalidDataException("Invalid volume entry direction/normal");
        var d=NV.Normalize(incoming);var n=NV.Normalize(outward);
        if(NV.Dot(d,n)>0)n=-n;
        float cosine=Math.Clamp(-NV.Dot(d,n),0,1),angle=MathF.Acos(cosine)*180/MathF.PI;
        extra=ExtraAngle(rule,angle);
        if(Math.Abs(extra)<.00001f)return false;
        var inward=-n;var tangent=d-inward*cosine;
        if(tangent.LengthSquared()<1e-12f)return false;
        float beta=Math.Clamp(angle+extra,0,90)*MathF.PI/180;
        result=NV.Normalize(inward*MathF.Cos(beta)+NV.Normalize(tangent)*MathF.Sin(beta));
        return true;
    }
}
