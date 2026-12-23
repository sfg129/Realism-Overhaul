using System.Text.Json;
using BepInEx;
namespace ERRFO;

internal static class AircraftSourceContracts
{
    private sealed class Model{public string name{get;set;}="";public string bundle{get;set;}="";public string[] objects{get;set;}=Array.Empty<string>();}
    private sealed class Source{public long id{get;set;}public int type{get;set;}public string hash{get;set;}="";public string[] acceptedHashes{get;set;}=Array.Empty<string>();}
    private sealed class Catalog{public Dictionary<string,Model> models{get;set;}=new();public Dictionary<string,Dictionary<string,Source>> sources{get;set;}=new();}
    private static readonly HashSet<string> allowed=new(StringComparer.Ordinal);
    internal static bool Accepts(string primary,string[] alternatives,string observed)
        =>observed==primary||Array.IndexOf(alternatives,observed)>=0;
    private static bool ValidHash(string value)=>value.Length==64&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal static void Initialize()
    {
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.AircraftSourceContracts.json")??throw new InvalidDataException("Aircraft source contracts missing");
        var data=JsonSerializer.Deserialize<Catalog>(stream)??throw new InvalidDataException("Invalid aircraft source contracts");
        foreach(var source in data.sources.Values.SelectMany(s=>s.Values))
            if(!ValidHash(source.hash)||source.acceptedHashes.Length>4||source.acceptedHashes.Any(h=>!ValidHash(h)))
                throw new InvalidDataException("Invalid aircraft source hash contract");
        Clear();
        foreach(var group in data.models.GroupBy(m=>m.Value.bundle))
        {
            try
            {
                using var source=new UnityAssetSource(Path.Combine(Paths.GameRootPath,"Easy Red 2_Data","StreamingAssets","CorvoBundles",group.Key));
                var checkedSources=new Dictionary<string,(bool Good,string Detail)>();
                (bool Good,string Detail) Check(string key)
                {
                    if(checkedSources.TryGetValue(key,out var prior))return prior;
                    var record=data.sources[group.Key][key];
                    (bool Good,string Detail) result;
                    try
                    {
                        string observed=source.Hash(record.id,record.type);
                        result=(Accepts(record.hash,record.acceptedHashes,observed),"id="+record.id+";observed.sha256="+observed+";verified="+record.hash);
                    }
                    catch(Exception error){result=(false,"id="+record.id+";"+error.GetType().Name+": "+error.Message);}
                    checkedSources.Add(key,result);return result;
                }
                foreach(var model in group)
                {
                    var objects=model.Value.objects;
                    int count=objects.Count(k=>Check(k).Good);
                    bool pass=objects.Length>0&&count==objects.Length;
                    if(pass)allowed.Add(model.Key);
                    bool absent=!pass&&objects.All(k=>!source.Contains(data.sources[group.Key][k].id));
                    string differences=pass?"":";source differences="+string.Join(" | ",objects.Where(k=>!Check(k).Good).Take(3).Select(k=>Check(k).Detail));
                    Compatibility.Report("AircraftArmorPreset",model.Value.name,pass?"APPLIED":absent?"MISSING":"CHANGED_BLOCKED",$"verified transform/collider source objects={count}/{objects.Length};action="+(pass?"allow-compiled-armor":"native-armor; current geometry damage rules and HP changes retained")+differences);
                }
            }
            catch(Exception error){foreach(var model in group)Compatibility.Report("AircraftArmorPreset",model.Value.name,"DEPENDENCY_BLOCKED",CompatibilityLedger.Describe(error)+";native armor retained");}
        }
    }
    internal static bool Allowed(string? id)=>allowed.Contains(AircraftArmorLayout.Key(id));
    internal static void Clear()=>allowed.Clear();
}
