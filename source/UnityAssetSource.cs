using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
namespace ERRFO;

// Read-only, bounded UnityFS reader for source contracts. Reads only metadata
// and compressed blocks containing the requested serialized objects; never
// loads meshes/audio/prefabs into Unity. No dependency on Unity/BepInEx.
internal sealed class UnityAssetSource:IDisposable
{
    internal readonly record struct ObjectInfo(long Offset,int Size,int Class);
    private readonly FileStream file;
    private readonly record struct Block(long Offset,long FileOffset,long Size,long Compressed,int Flags);
    private readonly List<Block> blocks=new();
    private readonly Dictionary<int,byte[]> cache=new();
    private readonly Queue<int> fifo=new();
    private readonly Dictionary<long,ObjectInfo> objects=new();
    private long nodeOffset,nodeLength;
    internal UnityAssetSource(string path)
    {
        file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        try{ReadBundle();ReadObjects();}catch{file.Dispose();throw;}
    }
    private static string Zero(BinaryReader r)
    {var b=new List<byte>();byte x;while((x=r.ReadByte())!=0){if(b.Count>=4096)throw new InvalidDataException("Source string too long");b.Add(x);}return Encoding.UTF8.GetString(b.ToArray());}
    private static uint Be32(BinaryReader r)=>BinaryPrimitives.ReverseEndianness(r.ReadUInt32());
    private static long Be64(BinaryReader r)=>BinaryPrimitives.ReverseEndianness(r.ReadInt64());
    private static int Count(int n,int max){if(n<0||n>max)throw new InvalidDataException("Source count outside bound: "+n);return n;}
    private static byte[] Exact(BinaryReader r,int n){var b=r.ReadBytes(n);if(b.Length!=n)throw new EndOfStreamException();return b;}
    private void ReadBundle()
    {
        using var r=new BinaryReader(file,Encoding.UTF8,true);
        if(Zero(r)!="UnityFS")throw new InvalidDataException("Unsupported source bundle signature");
        uint version=Be32(r);if(version is <7 or >8)throw new InvalidDataException("Unsupported UnityFS version: "+version);
        Zero(r);Zero(r);long size=Be64(r);int compressed=Count((int)Be32(r),16*1024*1024),length=Count((int)Be32(r),32*1024*1024);int flags=(int)Be32(r);
        file.Position=(file.Position+15)&~15L;long start=file.Position;
        if((flags&128)!=0)file.Position=size-compressed;
        var info=Decode(Exact(r,compressed),length,flags);
        if((flags&128)!=0)file.Position=start;
        if((flags&512)!=0)file.Position=(file.Position+15)&~15L;
        long data=file.Position;
        using var b=new BinaryReader(new MemoryStream(info));b.ReadBytes(16);
        int count=Count((int)Be32(b),200000);long offset=0,physical=data;
        for(int i=0;i<count;i++)
        {
            long n=Be32(b),c=Be32(b);int f=BinaryPrimitives.ReverseEndianness(b.ReadUInt16());
            if((f&63)==0){if(n!=c)throw new InvalidDataException("Uncompressed source block sizes differ");}
            else if(n>64*1024*1024||c>64*1024*1024)throw new InvalidDataException("Compressed source block outside bound");
            blocks.Add(new(offset,physical,n,c,f));offset=checked(offset+n);physical=checked(physical+c);
        }

        int nodes=Count((int)Be32(b),1000);bool found=false;
        for(int i=0;i<nodes;i++)
        {long o=Be64(b),n=Be64(b);Be32(b);string name=Zero(b);if(name.EndsWith(".resS",StringComparison.Ordinal)||name.EndsWith(".resource",StringComparison.Ordinal))continue;if(found)throw new InvalidDataException("Ambiguous source serialized node");nodeOffset=o;nodeLength=n;found=true;}
        if(!found||nodeOffset<0||nodeLength<=0||nodeOffset+nodeLength>offset||physical>file.Length)throw new InvalidDataException("Invalid source node bounds");
    }
    private byte[] Read(long offset,int length)
    {
        if(offset<0||length<0||offset+length>nodeLength||length>64*1024*1024)throw new InvalidDataException("Source read outside node");
        long begin=checked(nodeOffset+offset),end=begin+length;var output=new byte[length];int written=0;
        // Binary search the first compressed block, then touch only overlapping blocks.
        int lo=0,hi=blocks.Count-1;
        while(lo<hi){int mid=(lo+hi)/2;if(blocks[mid].Offset+blocks[mid].Size<=begin)lo=mid+1;else hi=mid;}
        for(int i=lo;i<blocks.Count&&blocks[i].Offset<end;i++)
        {
            var b=blocks[i];long from=Math.Max(0,begin-b.Offset);int n=checked((int)(Math.Min(end,b.Offset+b.Size)-(b.Offset+from)));
            if(n<=0)continue;
            // Large vehicle/item bundles can be a SINGLE 4GB uncompressed block.
            // Seek directly to the requested slice; never allocate/read that block.
            if((b.Flags&63)==0)
            {
                file.Position=b.FileOffset+from;int got=0;
                while(got<n){int read=file.Read(output,written+got,n-got);if(read==0)throw new EndOfStreamException();got+=read;}
            }
            else
            {
                if(!cache.TryGetValue(i,out var bytes))
                {file.Position=b.FileOffset;using var r=new BinaryReader(file,Encoding.UTF8,true);bytes=Decode(Exact(r,checked((int)b.Compressed)),checked((int)b.Size),b.Flags);if(cache.Count>=8)cache.Remove(fifo.Dequeue());cache.Add(i,bytes);fifo.Enqueue(i);}
                Buffer.BlockCopy(bytes,checked((int)from),output,written,n);
            }
            written+=n;
        }
        if(written!=length)throw new EndOfStreamException();return output;
    }
    private void ReadObjects()
    {
        var header=Read(0,48);int version=BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(8));
        if(version is <17 or >22||header[16]!=0)throw new InvalidDataException("Unsupported serialized source layout: "+version);
        long data=version>=22?BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(32)):BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12));
        int meta=checked((int)data);Count(meta,16*1024*1024);
        using var r=new BinaryReader(new MemoryStream(Read(0,meta)));r.BaseStream.Position=version>=22?48:20;
        Zero(r);r.ReadInt32();bool tree=r.ReadBoolean();int types=Count(r.ReadInt32(),20000);var classes=new int[types];
        for(int i=0;i<types;i++)
        {
            int id=r.ReadInt32();classes[i]=id;r.ReadBoolean();r.ReadInt16();if(id==114)Exact(r,16);Exact(r,16);
            if(tree)
            {int nodes=Count(r.ReadInt32(),1000000),strings=Count(r.ReadInt32(),16*1024*1024);r.BaseStream.Position=checked(r.BaseStream.Position+(long)nodes*(version>=19?32:24)+strings);if(version>=21){int deps=Count(r.ReadInt32(),20000);r.BaseStream.Position+=deps*4L;}}
        }
        int count=Count(r.ReadInt32(),1000000);
        for(int i=0;i<count;i++)
        {
            r.BaseStream.Position=(r.BaseStream.Position+3)&~3L;long id=r.ReadInt64();long offset=version>=22?r.ReadInt64():r.ReadUInt32();int length=Count((int)r.ReadUInt32(),64*1024*1024),type=r.ReadInt32();
            if(type<0||type>=classes.Length||offset<0||offset+data+length>nodeLength)throw new InvalidDataException("Invalid source object record");
            objects.Add(id,new(offset+data,length,classes[type]));
        }
    }
    internal bool Contains(long id)=>objects.ContainsKey(id);
    internal string Hash(long id,int expectedClass)
    {
        if(!objects.TryGetValue(id,out var o))throw new KeyNotFoundException("Source object absent: "+id);
        if(o.Class!=expectedClass)throw new InvalidDataException("Source object changed class: "+id);
        return Convert.ToHexString(SHA256.HashData(Read(o.Offset,o.Size))).ToLowerInvariant();
    }
    internal static byte[] Decode(byte[] input,int length,int flags)
    {
        int mode=flags&63;if(mode==0){if(input.Length!=length)throw new InvalidDataException("Uncompressed source size differs");return input;}
        if(mode is not (2 or 3))throw new InvalidDataException("Unsupported source compression: "+mode);
        var output=new byte[length];int p=0,q=0;
        int Extra(int n){if(n!=15)return n;int b;do{if(p>=input.Length)throw new InvalidDataException("Truncated LZ4 length");b=input[p++];n=checked(n+b);}while(b==255);return n;}
        while(p<input.Length)
        {
            int token=input[p++],literals=Extra(token>>4);
            if(p+literals>input.Length||q+literals>length)throw new InvalidDataException("Invalid LZ4 literals");Buffer.BlockCopy(input,p,output,q,literals);p+=literals;q+=literals;if(p==input.Length)break;
            if(p+2>input.Length)throw new InvalidDataException("Truncated LZ4 offset");int distance=input[p]|input[p+1]<<8;p+=2;int match=checked(Extra(token&15)+4);
            if(distance==0||distance>q||q+match>length)throw new InvalidDataException("Invalid LZ4 match");for(int i=0;i<match;i++)output[q+i]=output[q+i-distance];q+=match;
        }
        if(q!=length)throw new InvalidDataException("LZ4 output differs");return output;
    }
    public void Dispose(){cache.Clear();fifo.Clear();file.Dispose();}
}
