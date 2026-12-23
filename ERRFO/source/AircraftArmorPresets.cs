using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace ERRFO;

// Compiled, verified editor defaults. No Downloads paths, runtime file reads,
// per-frame parsing, or dependence on the editor being present on the user's PC.
internal static class AircraftArmorPresets
{
    internal sealed record Shell(string Id,string Name,string SourcePrimitive,Vector3[][] Faces,float Armor);
    internal sealed record NativeArmor(string Name,string Kind,int[] ChildIndices,int ComponentTypeIndex,float Armor)
    {internal bool Minimum{get;init;}}
    internal sealed record Definition(AircraftArmorPanel[] Panels,Shell[] Shells,NativeArmor[] NativeArmor)
    {internal NativeArmor[] NativeDisabled{get;init;}=Array.Empty<NativeArmor>();}
    private static readonly Dictionary<string,Definition> definitions=Read();
    internal static Definition? Find(string? id)
    {
        string key=AircraftArmorLayout.Key(id);
        if(definitions.TryGetValue(key,out var value))return value;
        return key.StartsWith("P51",StringComparison.Ordinal)&&definitions.TryGetValue("P51",out value)?value:null;
    }
    private static Vector3 V(JsonElement e)
    {
        var a=e.EnumerateArray().Select(x=>x.GetSingle()).ToArray();
        if(a.Length!=3||a.Any(x=>!float.IsFinite(x)))throw new InvalidOperationException("Invalid aircraft editor vector");
        return new(a[0],a[1],a[2]);
    }
    private static float Number(JsonElement e,string name,float min=0,float max=10000)
    {
        float value=e.GetProperty(name).GetSingle();
        if(!float.IsFinite(value)||value<min||value>max)throw new InvalidOperationException("Invalid aircraft editor "+name);
        return value;
    }
    private static AircraftArmorPanel Panel(JsonElement e)
    {
        var normal=V(e.GetProperty("normal"));var right=V(e.GetProperty("right"));
        if(MathF.Abs(normal.Length()-1)>.001f||MathF.Abs(right.Length()-1)>.001f||MathF.Abs(Vector3.Dot(normal,right))>.001f)
            throw new InvalidOperationException("Invalid aircraft editor plate frame");
        normal=Vector3.Normalize(normal);right=Vector3.Normalize(right-normal*Vector3.Dot(normal,right));
        Vector2[]? polygon=null;
        if(e.TryGetProperty("polygon2D",out var pp))
        {
            polygon=pp.EnumerateArray().Select(v=>{var a=v.EnumerateArray().Select(x=>x.GetSingle()).ToArray();
                if(a.Length!=2||a.Any(x=>!float.IsFinite(x)||MathF.Abs(x)>.5001f))throw new InvalidOperationException("Invalid editor polygon");return new Vector2(a[0],a[1]);}).ToArray();
            if(polygon.Length<3||polygon.Length>64)throw new InvalidOperationException("Invalid editor polygon size");
            float area=0;
            for(int i=0;i<polygon.Length;i++)
            {
                var a=polygon[i];var b=polygon[(i+1)%polygon.Length];area+=a.X*b.Y-a.Y*b.X;
                foreach(var c in polygon)if((b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X)<-1e-6f)
                    throw new InvalidOperationException("Editor polygon must be convex");
            }
            if(area<=1e-7f)throw new InvalidOperationException("Empty editor polygon");
        }
        return new(e.GetProperty("name").GetString()!,V(e.GetProperty("center")),normal,right,
            Number(e,"width",.00001f,1000),Number(e,"height",.00001f,1000),Number(e,"armor"),e.GetProperty("exterior").GetBoolean())
        {PhysicalOverride=e.GetProperty("physical").GetBoolean(),ClipGroup=e.GetProperty("clipGroup").GetString()??"",Polygon2D=polygon};
    }
    private static Shell[] Shells(JsonElement array)
    {
        return array.EnumerateArray().Where(e=>e.GetProperty("enabled").GetBoolean()).Select(e=>
        {
            var m=e.GetProperty("matrix").EnumerateArray().Select(x=>x.GetSingle()).ToArray();
            if(m.Length!=16||m.Any(x=>!float.IsFinite(x)))throw new InvalidOperationException("Invalid editor shell matrix");
            Vector3 Transform(Vector3 v)=>new(m[0]*v.X+m[1]*v.Y+m[2]*v.Z+m[3],m[4]*v.X+m[5]*v.Y+m[6]*v.Z+m[7],m[8]*v.X+m[9]*v.Y+m[10]*v.Z+m[11]);
            var faces=e.GetProperty("faces").EnumerateArray().Select(f=>f.EnumerateArray().Select(v=>Transform(V(v))).ToArray()).ToArray();
            if(faces.Length<4||faces.Any(f=>f.Length<3)||faces.Sum(f=>f.Length-2)>250)throw new InvalidOperationException("Invalid editor convex shell");
            return new Shell(e.GetProperty("id").GetString()!,e.GetProperty("name").GetString()!,e.GetProperty("sourcePrimitive").GetString()!,faces,Number(e,"armor"));
        }).ToArray();
    }
    private static Dictionary<string,Definition> Read()
    {
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("ERRFO.AircraftArmorPresets.json")
            ??throw new InvalidOperationException("Missing compiled aircraft armor presets");
        using var doc=JsonDocument.Parse(stream);var root=doc.RootElement;
        if(root.GetProperty("schema").GetString()!="ERRFO-Aircraft-Armor/1")throw new InvalidOperationException("Unknown aircraft armor preset schema");
        var shells=root.GetProperty("shellPresets").EnumerateObject().ToDictionary(p=>p.Name,p=>Shells(p.Value),StringComparer.Ordinal);
        var result=new Dictionary<string,Definition>(StringComparer.Ordinal);
        foreach(var model in root.GetProperty("models").EnumerateArray())
        {
            var panels=AircraftGlazingGeometry.Seal(model.GetProperty("panels").EnumerateArray().Where(e=>e.GetProperty("enabled").GetBoolean()).Select(Panel).ToArray());
            if(panels.Any(p=>AircraftGlazingGeometry.Outline(p).Length<3))throw new InvalidOperationException("Empty compiled aircraft plate");
            string? shell=model.GetProperty("shellPreset").GetString();
            NativeArmor[] Native(string field)=>model.TryGetProperty(field,out var na)?na.EnumerateArray().Select(e=>
            {
                var indices=e.GetProperty("childIndices").EnumerateArray().Select(x=>x.GetInt32()).ToArray();
                int index=e.GetProperty("componentTypeIndex").GetInt32();string kind=e.GetProperty("kind").GetString()!;
                if(indices.Length==0||indices.Any(x=>x<0)||index<0||kind is not ("BoxCollider" or "SphereCollider" or "CapsuleCollider"))
                    throw new InvalidOperationException("Invalid native armor locator");
                return new NativeArmor(e.GetProperty("name").GetString()!,kind,indices,index,Number(e,"armor"))
                {Minimum=e.TryGetProperty("minimum",out var floor)&&floor.GetBoolean()};
            }).ToArray():Array.Empty<NativeArmor>();
            result.Add(AircraftArmorLayout.Key(model.GetProperty("id").GetString()),new(panels,shell==null?Array.Empty<Shell>():shells[shell],Native("nativeArmor")){NativeDisabled=Native("nativeDisabled")});
        }
        if(result.Count==0)throw new InvalidOperationException("Empty compiled aircraft presets");
        return result;
    }
}
