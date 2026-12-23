using System.Text.Json;
namespace ERRFO;

// Only explicitly reviewed prefabs may replace their native armor queries.
// Updating a model does not silently opt another vehicle into the rebuild.
internal static class SovietArmorSurfaceScope
{
    private sealed class Contract
    {
        public string root{get;set;}="";
        public int mainCount{get;set;}
        public bool replaceDrums{get;set;}
        public string[] volumeIds{get;set;}=Array.Empty<string>();
    }
    private static Dictionary<string,Contract>? contracts;
    private static Dictionary<string,Contract> Load()
    {
        if(contracts!=null)return contracts;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.SovietSurfaceScope.json")
            ??throw new InvalidDataException("Missing Soviet surface contracts");
        var rows=JsonSerializer.Deserialize<Contract[]>(stream)??throw new InvalidDataException("Empty Soviet surface contracts");
        if(rows.Length==0||rows.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length>24)||
            rows.Select(r=>GroundWeaponPolicy.Normalize(r.root)).Distinct().Count()!=rows.Length||
            rows.SelectMany(r=>r.volumeIds).Distinct().Count()!=rows.Sum(r=>r.volumeIds.Length))
            throw new InvalidDataException("Soviet surface contract scope");
        return contracts=rows.ToDictionary(r=>GroundWeaponPolicy.Normalize(r.root));
    }
    internal static bool Contains(string root)=>Load().ContainsKey(GroundWeaponPolicy.Normalize(root));
    internal static bool ReplacesDrums(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&row.replaceDrums;
    internal static bool Matches(string root,int count)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&row.mainCount==count;
    internal static int VolumeCount(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)?row.volumeIds.Length:0;
    internal static bool Volume(string root,string id)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&Array.IndexOf(row.volumeIds,id)>=0;
}
