using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static partial class ArmorMotionBatch
{
    private readonly record struct MeshSnapshot(Vector3[] Vertices,int[] Indices,byte[] Hash);
    private readonly record struct BuildInput(MeshSnapshot Geometry,Matrix4x4 Matrix);
    private static readonly Dictionary<string,string> descriptors=new(StringComparer.Ordinal);
    private static bool bulkVerified,bulkRejected;
    private static readonly bool bulkLayout=BulkContract();
    private static bool BulkContract()
    {
        try{return BitConverter.IsLittleEndian&&System.Runtime.CompilerServices.Unsafe.SizeOf<Vector3>()==12&&Marshal.SizeOf<Vector3>()==12
            &&Marshal.OffsetOf<Vector3>(nameof(Vector3.x)).ToInt32()==0
            &&Marshal.OffsetOf<Vector3>(nameof(Vector3.y)).ToInt32()==4
            &&Marshal.OffsetOf<Vector3>(nameof(Vector3.z)).ToInt32()==8;}
        catch{return false;}
    }

    private sealed class MeshReadBatch:IDisposable
    {
        private static readonly Stack<MeshReadBatch> pool=new();
        private readonly Dictionary<IntPtr,MeshSnapshot> rows=new();
        internal static MeshReadBatch Rent()=>pool.Count>0?pool.Pop():new();
        internal MeshSnapshot Read(Mesh mesh)
        {if(!rows.TryGetValue(mesh.Pointer,out var result))rows.Add(mesh.Pointer,result=ReadMesh(mesh));return result;}
        public void Dispose(){foreach(var x in rows.Values){ArmorReadBuffers<Vector3>.Return(x.Vertices);ArmorReadBuffers<int>.Return(x.Indices);}rows.Clear();if(pool.Count<4)pool.Push(this);}
    }
    // The caller owns both exact-length arrays. They never alias an active
    // MeshReadBatch or a buffer that has been returned to the pool.
    internal static (Vector3[] V,int[] T) ReadLanding(Mesh mesh)
    {
        var snap=SnapshotMesh(mesh,true);
        return (snap.Vertices,snap.Indices);
    }
    private static MeshSnapshot ReadMesh(Mesh mesh)=>SnapshotMesh(mesh,false);
    private static MeshSnapshot SnapshotMesh(Mesh mesh,bool landing)
    {
        var nativeV=mesh.vertices;var nativeT=mesh.triangles;
        Vector3[] vertices=null!;int[] indices=null!;bool copied=false,success=false;
        try
        {
        try
        {
            if(bulkLayout&&!bulkRejected)
            {
                try
                {
                    // Public interop span API owns array layout. Retain both GC
                    // roots; never cache pointers into an IL2CPP array.
                    vertices=ArmorReadBuffers<Vector3>.Rent(nativeV.Length);indices=ArmorReadBuffers<int>.Rent(nativeT.Length);nativeV.AsSpan().CopyTo(vertices);nativeT.AsSpan().CopyTo(indices);
                    if(!bulkVerified)
                    {
                        for(int i=0;i<vertices.Length;i++)
                        {var old=nativeV[i];var v=vertices[i];if(Bits(old.x)!=Bits(v.x)||Bits(old.y)!=Bits(v.y)||Bits(old.z)!=Bits(v.z))throw new InvalidDataException("bulk vertex mismatch");}
                        for(int i=0;i<indices.Length;i++)if(indices[i]!=nativeT[i])throw new InvalidDataException("bulk index mismatch");
                        bulkVerified=true;
                    }
copied=true;
                }
                catch{if(vertices!=null)ArmorReadBuffers<Vector3>.Return(vertices);if(indices!=null)ArmorReadBuffers<int>.Return(indices);vertices=null!;indices=null!;bulkRejected=true;bulkVerified=false;}
            }
            if(!copied)
            {
                vertices=ArmorReadBuffers<Vector3>.Rent(nativeV.Length);indices=ArmorReadBuffers<int>.Rent(nativeT.Length);
                for(int i=0;i<vertices.Length;i++)vertices[i]=nativeV[i];
                for(int i=0;i<indices.Length;i++)indices[i]=nativeT[i];
            }
        }
        finally{GC.KeepAlive(nativeV);GC.KeepAlive(nativeT);}
        if(landing&&(vertices.Length==0||indices.Length==0))
        {success=true;return new(vertices,indices,Array.Empty<byte>());}
        if(vertices.Length==0||indices.Length==0||indices.Length%3!=0)throw new InvalidDataException("Invalid sheet topology");
        foreach(var v in vertices)if(!DebrisRestPolicy.Finite(v))throw new InvalidDataException("Nonfinite sheet");
        foreach(int i in indices)if((uint)i>=(uint)vertices.Length)throw new InvalidDataException("Sheet index out of bounds");
        if(landing){success=true;return new(vertices,indices,Array.Empty<byte>());}
        using var hashLease=ArmorHashLease.Rent();var hash=hashLease.Hash;
        hash.AppendData(MemoryMarshal.AsBytes(vertices.AsSpan()));hash.AppendData(MemoryMarshal.AsBytes(indices.AsSpan()));
        var result=new MeshSnapshot(vertices,indices,hash.GetHashAndReset());success=true;return result;
        }finally{if(!success){if(vertices!=null)ArmorReadBuffers<Vector3>.Return(vertices);if(indices!=null)ArmorReadBuffers<int>.Return(indices);}}
    }
    private static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
    private static string Descriptor(IReadOnlyList<BuildInput> input)
    {
        using var hashLease=ArmorHashLease.Rent();var hash=hashLease.Hash;
        Span<int> header=stackalloc int[19];header[0]=input.Count;
        hash.AppendData(MemoryMarshal.AsBytes(header[..1]));
        foreach(var item in input)
        {
            hash.AppendData(item.Geometry.Hash);
            header[0]=item.Geometry.Vertices.Length;header[1]=item.Geometry.Indices.Length;
            // Explicit field order, independent of CLR matrix layout.
            var m=item.Matrix;
            header[2]=Bits(m.m00);header[3]=Bits(m.m01);header[4]=Bits(m.m02);header[5]=Bits(m.m03);
            header[6]=Bits(m.m10);header[7]=Bits(m.m11);header[8]=Bits(m.m12);header[9]=Bits(m.m13);
            header[10]=Bits(m.m20);header[11]=Bits(m.m21);header[12]=Bits(m.m22);header[13]=Bits(m.m23);
            header[14]=Bits(m.m30);header[15]=Bits(m.m31);header[16]=Bits(m.m32);header[17]=Bits(m.m33);
            hash.AppendData(MemoryMarshal.AsBytes(header[..18]));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    // Same bytes and order as the old per-four-byte incremental hash.
    internal static string CombinedHash(int members,Vector3[] vertices,ArmorBatchTree.Triangle[] triangles,int[] indices)
    {
        using var hashLease=ArmorHashLease.Rent();var hash=hashLease.Hash;
        using var writer=new ArmorHashWriter(hash);
        writer.Add(members);writer.Add(vertices.Length);writer.Add(triangles.Length);
        foreach(var v in vertices){writer.Add(Bits(v.x));writer.Add(Bits(v.y));writer.Add(Bits(v.z));}
        foreach(var t in triangles){writer.Add(t.Owner);writer.Add(t.Face);}foreach(int n in indices)writer.Add(n);
        writer.Flush();return Convert.ToHexString(hash.GetHashAndReset());
    }
    private static Asset? PrepareAsset(IReadOnlyList<BuildInput> input,bool preload,string? templateTag=null)
    {
        string descriptor;
descriptor=Descriptor(input);
        if(descriptors.TryGetValue(descriptor,out var cached)&&assets.TryGetValue(cached,out var found)&&found.Mesh!=null)
        {
            found.LastUse=++assetClock;return found;
        }
        Vector3[] vertices;int[] indices;ArmorBatchTree.Triangle[] triangles;
        {
            int vc=0,ic=0;foreach(var item in input){vc=checked(vc+item.Geometry.Vertices.Length);ic=checked(ic+item.Geometry.Indices.Length);}
            if(vc>250000||ic/3>250000){return null;}
            vertices=new Vector3[vc];indices=new int[ic];triangles=new ArmorBatchTree.Triangle[ic/3];int offset=0,face=0;
            for(int owner=0;owner<input.Count;owner++)
            {
                var item=input[owner];var v=item.Geometry.Vertices;var t=item.Geometry.Indices;
                for(int i=0;i<v.Length;i++){var p=item.Matrix.MultiplyPoint3x4(v[i]);if(!DebrisRestPolicy.Finite(p))throw new InvalidDataException("Nonfinite batch geometry");vertices[offset+i]=p;}
                for(int j=0;j<t.Length;j+=3)
                {
                    int a=offset+t[j],b=offset+t[j+1],c=offset+t[j+2];int at=face*3;
                    indices[at]=a;indices[at+1]=b;indices[at+2]=c;triangles[face++]=new(V(vertices[a]),V(vertices[b]),V(vertices[c]),owner,j/3);
                }
                offset+=v.Length;
            }
        }
        string key;
key=CombinedHash(input.Count,vertices,triangles,indices);
        if(!assets.TryGetValue(key,out var asset)||asset.Mesh==null)
        {
            if(asset!=null){assets.Remove(key);cachedVertices-=asset.Vertices;cachedTriangles-=asset.Tree.Triangles.Length;}
            if(!ReserveAsset(vertices.Length,triangles.Length)){return null;}
            ArmorBatchTree tree;
{tree=new(triangles);}
            Mesh? mesh=null;
            try
            {
                mesh=new Mesh{name="ERRFO motion batch "+key[..12],indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,vertices=vertices,triangles=indices};
                mesh.RecalculateBounds();mesh.hideFlags|=HideFlags.DontUnloadUnusedAsset;
                Physics.BakeMesh(mesh.GetInstanceID(),false,MeshColliderCookingOptions.None);
                asset=new(mesh,tree,vertices.Length);assets.Add(key,asset);cachedVertices+=vertices.Length;cachedTriangles+=triangles.Length;
            }
            catch{if(mesh!=null)UnityEngine.Object.Destroy(mesh);throw;}
        }
        if(descriptors.Count>=1024)descriptors.Clear();descriptors[descriptor]=key;
        asset.LastUse=++assetClock;return asset;
    }
    internal static void PreloadMeshes(IReadOnlyList<Mesh> meshes,string? templateTag=null)
    {
        if(!allowed||failed||meshes.Count<2)return;
        try
        {
            using var snapshots=MeshReadBatch.Rent();var input=new BuildInput[meshes.Count];
            for(int i=0;i<meshes.Count;i++)
            {var mesh=meshes[i];var geometry=snapshots.Read(mesh);input[i]=new(geometry,Matrix4x4.TRS(Vector3.zero,Quaternion.identity,Vector3.one));}
            PrepareAsset(input,true,templateTag);
        }
        catch(Exception error){Plugin.Logger.LogWarning("ARMOR TEMPLATE deferred: "+error.GetType().Name+"; "+error.Message);}
    }
}

internal sealed class ArmorHashWriter:IDisposable
{
    private readonly IncrementalHash hash;
    private readonly byte[] buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(4096);private int length;
    internal ArmorHashWriter(IncrementalHash hash)=>this.hash=hash;
    internal void Add(int n){if(length==4096)Flush();System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(length,4),n);length+=4;}
    internal void Flush(){if(length==0)return;hash.AppendData(buffer.AsSpan(0,length));length=0;}
    public void Dispose()=>System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
}
