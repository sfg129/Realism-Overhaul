using System.Text.Json;
namespace ERRFO;

// Offline representative material sections for visualization only. These
// values never enter penetration, ricochet, air loss, collision or damage.
internal static class T34ArmorColors
{
    private sealed class Field
    {
        public float[] xyz{get;set;}=Array.Empty<float>();
        public float[] mm{get;set;}=Array.Empty<float>();
        public string key{get;set;}="";
    }
    private static Dictionary<string,Field>? fields;
    private static readonly HashSet<string> warmed=new(StringComparer.Ordinal),failed=new(StringComparer.Ordinal);
    internal static void Warm()=>fields??=new(StringComparer.Ordinal);
    internal static void Warm(string root)
    {
        Warm();string key=GroundWeaponPolicy.Normalize(root);
        if(warmed.Contains(key)||failed.Contains(key))return;
        try
        {
            var staged=new Dictionary<string,Field>(StringComparer.Ordinal);
            foreach(var resource in new[]{"T34VolumeColors","USVolumeColors","SovietVolumeColors","GermanVolumeColors"})
            foreach(var chunk in VehicleGeometryStore.Read<Dictionary<string,Field>>(resource,key))
            foreach(var item in chunk)
            {
                var v=item.Value;
                if(v.mm.Length is <3 or >1100||v.xyz.Length!=v.mm.Length*3||v.mm.Any(mm=>!float.IsFinite(mm)||mm<=0)||v.xyz.Any(x=>!float.IsFinite(x))
                    ||(key=="T3485"?item.Key is not("casting" or "mantlet" or "cupola" or "hull_mg" or "driver"):
                       !(USArmorSurfaceScope.Volume(key,item.Key)||SovietArmorSurfaceScope.Volume(key,item.Key)||GermanArmorSurfaceScope.Volume(key,item.Key))))
                    throw new InvalidDataException("Invalid per-vehicle color field: "+key+"/"+item.Key);
                staged.Add(item.Key,v);
            }
            if(key=="T3485"&&staged.Count!=5)throw new InvalidDataException("T34 color field scope");
            foreach(var row in staged)fields!.Add(row.Key,row.Value);
            warmed.Add(key);
        }
        catch(Exception error){failed.Add(key);Compatibility.Error("ArmorColors",key+" display field disabled; ballistics unchanged",error);}
    }
    internal static bool TryGet(string root,string id,out float[] xyz,out float[] mm)
    {
        Warm(root);xyz=mm=Array.Empty<float>();
        if(fields==null||!fields.TryGetValue(id,out var field))return false;
        xyz=field.xyz;mm=field.mm;return true;
    }
}
