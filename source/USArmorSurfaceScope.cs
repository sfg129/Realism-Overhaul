using System.Text.Json;
namespace ERRFO;

// An explicit, embedded per-prefab contract. No name-prefix or global vehicle
// fallback is allowed to opt another vehicle into this surface rebuild.
internal static class USArmorSurfaceScope
{
    internal static Stream OpenGeometry(string name)=>new System.IO.Compression.GZipStream(
        typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO."+name)??throw new InvalidDataException("Missing surface geometry: "+name),
        System.IO.Compression.CompressionMode.Decompress);
    private sealed class Contract
    {
        public string root{get;set;}="";
        public bool open{get;set;}
        public string[] volumeIds{get;set;}=Array.Empty<string>();
        public int mainCount{get;set;}
        public bool preserveNativeRules{get;set;}
    }
    private static Dictionary<string,Contract>? contracts;
    private static Dictionary<string,Contract> Load()
    {
        if(contracts!=null)return contracts;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.USSurfaceScope.json")
            ??throw new InvalidDataException("Missing American surface contracts");
        var rows=JsonSerializer.Deserialize<Contract[]>(stream)??throw new InvalidDataException("Empty American surface contracts");
        if(rows.Length!=46||rows.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length>9)||
            rows.Select(r=>GroundWeaponPolicy.Normalize(r.root)).Distinct().Count()!=rows.Length||
            rows.SelectMany(r=>r.volumeIds).Distinct().Count()!=rows.Sum(r=>r.volumeIds.Length))
            throw new InvalidDataException("American surface contract scope");
        using var additions=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.USAdditionalSurfaceScope.json")
            ??throw new InvalidDataException("Missing additional ground surface contracts");
        var extra=JsonSerializer.Deserialize<Contract[]>(additions)??throw new InvalidDataException("Empty additional ground surface contracts");
        if(extra.Length!=51||extra.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length!=0))
            throw new InvalidDataException("Additional ground surface contract scope");
        // British surface-only batches share the atomic replacement and validation path.
        using var uk=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.BritishSurfaceScope.json")
            ??throw new InvalidDataException("Missing British ground surface contracts");
        var british=JsonSerializer.Deserialize<Contract[]>(uk)??throw new InvalidDataException("Empty British ground surface contracts");
        if(british.Length!=24||british.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length!=0||
            r.open!=(r.root is "Crusader MK1 AA" or "Bren Carrier" or "Bren Carrier 100rnd" or "Bren Carrier Boys" or "Bren Carrier Vickers" or "Bren Carrier Wasp" or "Bedford MW" or "Bedford MW Cover")||
            r.preserveNativeRules!=(r.root is "Bedford MW" or "Bedford MW Cover")))
            throw new InvalidDataException("British ground surface contract scope");
        using var jp=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.JapaneseSurfaceScope.json")
            ??throw new InvalidDataException("Missing Japanese ground surface contracts");
        var japanese=JsonSerializer.Deserialize<Contract[]>(jp)??throw new InvalidDataException("Empty Japanese ground surface contracts");
        if(japanese.Length!=15||japanese.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length!=0||
            r.open!=r.preserveNativeRules||r.preserveNativeRules!=(r.root is "Type94 Truck" or "Type94 Truck Cover" or "Type95 Scout")||
            r.root is not ("Type 95 Tank" or "Type 97 Tank" or "Type 97 Tank 47mm" or "Type89 Yi-Go" or "Type 2 Tank" or "Type 2 Boat Tank" or "Type 4 Ke-Nu" or
                "Type94 tankette" or "Type 97 Te-Ke" or "Type 97 Te-Ke MG" or "Type93 Armoured Car" or "VickersCrossley" or
                "Type94 Truck" or "Type94 Truck Cover" or "Type95 Scout")))
            throw new InvalidDataException("Japanese ground surface contract scope");
        using var fr=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.FrenchSurfaceScope.json")
            ??throw new InvalidDataException("Missing French ground surface contracts");
        var french=JsonSerializer.Deserialize<Contract[]>(fr)??throw new InvalidDataException("Empty French ground surface contracts");
        if(french.Length!=10||french.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length!=0||r.open!=r.preserveNativeRules||
            r.preserveNativeRules!=(r.root is "Citroen 23R" or "Citroen 23R Cover" or "FrenchTraktor")||
            r.root is not ("FT-17" or "FT-17 MG" or "Char B1" or "Somua S35" or "RenaultR35_SA38" or "RenaultR35" or "RenaultR35 VDC" or
                "Citroen 23R" or "Citroen 23R Cover" or "FrenchTraktor")))
            throw new InvalidDataException("French ground surface contract scope");
        using var hu=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.ItHuSurfaceScope.json")
            ??throw new InvalidDataException("Missing ItHu ground surface contracts");
        var itHu=JsonSerializer.Deserialize<Contract[]>(hu)??throw new InvalidDataException("Empty ItHu ground surface contracts");
        if(itHu.Length!=33||itHu.Any(r=>r.mainCount is <1 or >29||r.volumeIds.Length!=0||r.open!=(r.preserveNativeRules||r.root is "Nimrod" or "AS42 Metropolitana" or "AS42 Metropolitana Breda37" or "AS42 Sahariana" or "AS42 Sahariana Breda37")||
            r.preserveNativeRules!=(r.root is "Fiat626" or "Fiat626_nocover1" or "Fiat626_nocover2")||
            r.root is not ("Csaba" or "Toldi I" or "Toldi II" or "Toldi IIA" or "Nimrod" or
                "Fiat626" or "Fiat626_nocover1" or "Fiat626_nocover2" or "Turan I" or "Turan I Skirts" or "Turan II" or "Turan II Skirts" or "Turan III" or "Turan III Skirts" or "Zrinyi I" or "Zrinyi I Skirts" or "Zrinyi II" or "Zrinyi II Skirts" or "M13_40" or "M14_41" or "SemoventeM40" or "SemoventeM41" or "SemoventeM42" or "SemoventeM42_34" or "CV33" or "CV33 Flamethrower" or "CV35" or "CV35 20mm" or "AB41" or "AS42 Metropolitana" or "AS42 Metropolitana Breda37" or "AS42 Sahariana" or "AS42 Sahariana Breda37")))
            throw new InvalidDataException("ItHu ground surface contract scope");
        var all=rows.Concat(extra).Concat(british).Concat(japanese).Concat(french).Concat(itHu).ToArray();
        if(all.Select(r=>GroundWeaponPolicy.Normalize(r.root)).Distinct().Count()!=all.Length)
            throw new InvalidDataException("Duplicate ground surface contract");
        return contracts=all.ToDictionary(r=>GroundWeaponPolicy.Normalize(r.root));
    }
    internal static bool Contains(string root)=>Load().ContainsKey(GroundWeaponPolicy.Normalize(root));
    internal static bool Matches(string root,int count)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&row.mainCount==count;
    internal static int VolumeCount(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)?row.volumeIds.Length:0;
    internal static bool PreserveNativeRules(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&row.preserveNativeRules;
    internal static bool Volume(string root,string id)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)&&Array.IndexOf(row.volumeIds,id)>=0;
    internal static string? Hatch(string root)=>Load().TryGetValue(GroundWeaponPolicy.Normalize(root),out var row)?M4HatchLayout.For(row.root)?.Resource:null;
}
