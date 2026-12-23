using System.Text.Json;
namespace ERRFO;

// Only the frozen, reviewed ER2-prefab contracts opt into the German rebuild.
internal static class GermanArmorSurfaceScope
{
    private sealed class Contract
    {
        public string root{get;set;}="";
        public int mainCount{get;set;}
        public bool open{get;set;}
        public bool preserveNativeRules{get;set;}
        public string[] volumeIds{get;set;}=Array.Empty<string>();
    }
    private static Dictionary<string,Contract>? contracts;
    private static Dictionary<string,Contract> Load()
    {
        if(contracts!=null)return contracts;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GermanSurfaceScope.json")
            ??throw new InvalidDataException("Missing German surface contracts");
        var rows=JsonSerializer.Deserialize<Contract[]>(stream)??throw new InvalidDataException("Empty German surface contracts");
        if(rows.Length!=76||rows.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length>24||r.preserveNativeRules&&r.volumeIds.Length!=0)||
            rows.Select(r=>GroundWeaponPolicy.Normalize(r.root)).Distinct().Count()!=rows.Length||
            rows.SelectMany(r=>r.volumeIds).Distinct().Count()!=rows.Sum(r=>r.volumeIds.Length))
            throw new InvalidDataException("German surface contract scope");
        return contracts=rows.ToDictionary(r=>GroundWeaponPolicy.Normalize(r.root));
    }
    internal static bool Contains(string root)=>Load().ContainsKey(GroundWeaponPolicy.Normalize(root));
    internal static bool Matches(string root,int count)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&row.mainCount==count;
    internal static bool PreserveNativeRules(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&row.preserveNativeRules;
    internal static int VolumeCount(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)?row.volumeIds.Length:0;
    internal static bool Volume(string root,string id)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&Array.IndexOf(row.volumeIds,id)>=0;
}
