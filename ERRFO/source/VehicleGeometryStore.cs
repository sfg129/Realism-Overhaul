using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace ERRFO;

// Pure data only. One seekable embedded pack, with independently compressed
// vehicle records. Neither a catalog lookup nor an unknown vehicle reads meshes.
internal static class VehicleGeometryStore
{
    private sealed class Chunk
    {
        public string resource {get;set;}="";
        public string root {get;set;}="";
        public long offset {get;set;}
        public int bytes {get;set;}
        public int rows {get;set;}
        public string hash {get;set;}="";
    }
    private static Dictionary<string,Dictionary<string,Chunk>>? catalog;
    private static Dictionary<string,Dictionary<string,Chunk>> Catalog()
    {
        if(catalog!=null)return catalog;
        using var index=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.VehicleGeometryIndex.json")
            ??throw new InvalidDataException("Missing vehicle geometry index");
        var rows=JsonSerializer.Deserialize<Chunk[]>(index)??throw new InvalidDataException("Empty vehicle geometry index");
        using var pack=Open();
        var result=new Dictionary<string,Dictionary<string,Chunk>>(StringComparer.Ordinal);
        long end=0;
        foreach(var row in rows)
        {
            if(row.resource.Length==0||row.root!=GroundWeaponPolicy.Normalize(row.root)||row.root.Length==0
                ||row.offset!=end||row.bytes is <1 or >33554432||row.rows is <1 or >128||row.hash.Length!=64
                ||row.offset>pack.Length-row.bytes)throw new InvalidDataException("Invalid vehicle geometry index range");
            if(!result.TryGetValue(row.resource,out var roots))result.Add(row.resource,roots=new(StringComparer.Ordinal));
            if(!roots.TryAdd(row.root,row))throw new InvalidDataException("Duplicate vehicle geometry chunk");
            end+=row.bytes;
        }
        if(end!=pack.Length)throw new InvalidDataException("Vehicle geometry pack/index mismatch");
        return catalog=result;
    }
    private static Stream Open()=>typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.VehicleGeometryChunks")
        ??throw new InvalidDataException("Missing vehicle geometry chunks");
    internal static IEnumerable<string> Roots(string resource)
        =>Catalog().TryGetValue(resource,out var roots)?roots.Keys:throw new InvalidDataException("Unknown geometry resource: "+resource);
    internal static T[] Read<T>(string resource,string root)
    {
        if(!Catalog().TryGetValue(resource,out var roots))throw new InvalidDataException("Unknown geometry resource: "+resource);
        if(!roots.TryGetValue(GroundWeaponPolicy.Normalize(root),out var chunk))return Array.Empty<T>();
        using var pack=Open();pack.Position=chunk.offset;
        var bytes=new byte[chunk.bytes];int read=0;
        while(read<bytes.Length){int n=pack.Read(bytes,read,bytes.Length-read);if(n<=0)throw new EndOfStreamException("Vehicle geometry chunk");read+=n;}
        if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(chunk.hash,StringComparison.Ordinal))throw new InvalidDataException("Vehicle geometry chunk hash: "+resource+"/"+root);
        using var compressed=new MemoryStream(bytes,false);
        using var json=new GZipStream(compressed,CompressionMode.Decompress);
        var data=JsonSerializer.Deserialize<T[]>(json)??throw new InvalidDataException("Empty vehicle geometry chunk");
        if(data.Length!=chunk.rows)throw new InvalidDataException("Vehicle geometry row count");
        return data;
    }
}
