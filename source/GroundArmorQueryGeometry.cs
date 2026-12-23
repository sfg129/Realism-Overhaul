using System.IO.Compression;
using System.Text.Json;

namespace ERRFO;

// Development-baked convex hulls: the same hull cooking formerly performed
// per convex collider, now stored as triangles for shared indexed queries.
// No external file/config reader and no runtime hull generation.
internal static class GroundArmorQueryGeometry
{
    private sealed class Shape
    {
        public float[][] v{get;set;}=Array.Empty<float[]>();
        public int[][] t{get;set;}=Array.Empty<int[]>();
    }
    private sealed class Layout
    {
        public string name{get;set;}="";
        public ulong hash{get;set;}
        public int[] pieces{get;set;}=Array.Empty<int>();
    }
    private sealed class Data
    {
        public Shape[] shapes{get;set;}=Array.Empty<Shape>();
        public Layout[] layouts{get;set;}=Array.Empty<Layout>();
    }
    private static Dictionary<string,Layout>? layouts;
    private static readonly List<Shape> shapes=new();
    private static readonly HashSet<string> readRoots=new(StringComparer.Ordinal);
    private static void Load(string name)
    {
        layouts??=new(StringComparer.Ordinal);
        int slash=name.IndexOf('/');if(slash<=0)return;
        string root=GroundWeaponPolicy.Normalize(name[..slash]);
        if(readRoots.Contains(root))return;
        try
        {
            var chunks=VehicleGeometryStore.Read<Data>("GroundArmorQueryGeometry",root);
            foreach(var data in chunks)
            foreach(var row in data.layouts)
                if(row.pieces.Length is <2 or >9||row.pieces.Any(i=>i<0||i>=data.shapes.Length)
                    ||GroundWeaponPolicy.Normalize(row.name.Split('/')[0])!=root||layouts.ContainsKey(row.name))
                    throw new InvalidDataException("Indexed armor resource indices: "+row.name);
            foreach(var data in chunks)
            {
                int offset=shapes.Count;shapes.AddRange(data.shapes);
                foreach(var row in data.layouts){row.pieces=row.pieces.Select(i=>i+offset).ToArray();layouts.Add(row.name,row);}
            }
        }
        catch(Exception e){Compatibility.Error("GroundArmorQueryGeometry",root+" embedded hulls; native fallback retained",e);}
        readRoots.Add(root);
    }
    internal static ulong Hash((float[][] V,int[][] T)[] pieces)
    {
        ulong hash=14695981039346656037;
        void Add(uint value)
        {for(int i=0;i<4;i++){hash=unchecked((hash^(byte)value)*1099511628211);value>>=8;}}
        Add((uint)pieces.Length);
        foreach(var p in pieces)
        {
            Add((uint)p.V.Length);Add((uint)p.T.Length);
            foreach(var v in p.V)foreach(float n in v)Add((uint)BitConverter.SingleToInt32Bits(n));
            foreach(var t in p.T)foreach(int i in t)Add((uint)i);
        }
        return hash;
    }
    private static Layout? Find(string name,(float[][] V,int[][] T)[] pieces)
    {
        Load(name);return layouts!.TryGetValue(name,out var row)&&row.pieces.Length==pieces.Length&&row.hash==Hash(pieces)?row:null;
    }
    internal static bool CanIndex(string name,(float[][] V,int[][] T)[] pieces)=>
        Find(name,pieces)!=null||GroundArmorQueryBatch.CanIndex(pieces);
    internal static (float[][] V,int[][] T)[] Geometry(string name,(float[][] V,int[][] T)[] pieces)=>
        Find(name,pieces) is {} row?row.pieces.Select(i=>(shapes[i].v,shapes[i].t)).ToArray():pieces;
}
