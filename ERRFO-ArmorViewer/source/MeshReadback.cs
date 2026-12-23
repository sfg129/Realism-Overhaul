using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using V=System.Numerics.Vector3;

namespace ERRFOArmorViewer;

// Some shipped physics meshes discard their CPU copy. Read the existing GPU
// buffers once, asynchronously, while building the viewer. Never alter asset
// readability, request writable buffer targets, wait on the GPU, or invent a box.
internal sealed class MeshReadback : IDisposable
{
    internal readonly record struct Section(int Start,int Count,int BaseVertex);
    private GraphicsBuffer? vertices,indices;
    private Transfer? vertexRequest,indexRequest;
    private readonly int count,stride,offset,format,indexSize,vertexBytes,indexBytes;
    private readonly Section[] sections;
    private readonly float started;
    // Submission hands one buffer to one completion callback. Closing the viewer
    // can cancel the CPU copy but never disposes an in-flight buffer.
    private sealed class Transfer
    {
        private static readonly HashSet<Transfer> pending=new();
        private GraphicsBuffer? buffer;
        private readonly int length;
        private Il2CppSystem.Action<AsyncGPUReadbackRequest>? callback;
        private volatile bool cancelled;
        private volatile bool complete;
        private Exception? error;
        private byte[]? bytes;
        internal Transfer(ref GraphicsBuffer? source,int size)
        {
            length=size;
            callback=Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action<AsyncGPUReadbackRequest>>(
                (Action<AsyncGPUReadbackRequest>)Complete);
            buffer=source;source=null;
            lock(pending)pending.Add(this);
            try{AsyncGPUReadback.Request(buffer!,callback);}
            catch{Release();throw;}
        }
        private void Release()
        {
            var owned=System.Threading.Interlocked.Exchange(ref buffer,null);
            try{owned?.Dispose();}
            catch(Exception e){error??=e;}
            finally{lock(pending)pending.Remove(this);callback=null;}
        }
        private void Complete(AsyncGPUReadbackRequest request)
        {
            try
            {
                if(cancelled)return;
                if(request.hasError||!request.done||request.layerDataSize<length)
                    throw new InvalidDataException("Incomplete collision mesh GPU readback");
                var ptr=request.GetDataRaw(0);
                if(ptr==IntPtr.Zero)throw new InvalidDataException("Empty collision mesh GPU readback");
                var data=new byte[length];Marshal.Copy(ptr,data,0,length);
                if(!cancelled)bytes=data;
            }
            catch(Exception e){error=e;}
            finally{Release();complete=true;}
        }
        internal byte[]? Data
        {
            get
            {
                if(!complete)return null;
                if(error!=null)throw new InvalidDataException("Collision mesh GPU readback failed",error);
                return bytes;
            }
        }
        internal void Cancel(){cancelled=true;bytes=null;}
    }
    internal bool Poll()
    {
        var verticesReady=vertexRequest?.Data!=null;
        var indicesReady=indexRequest?.Data!=null;
        if(verticesReady&&indicesReady)return true;
        if(Time.realtimeSinceStartup-started>5)throw new TimeoutException("Collision mesh GPU readback timed out");
        return false;
    }
    internal MeshReadback(Mesh mesh)
    {
        started=Time.realtimeSinceStartup;
        if(!SystemInfo.supportsAsyncGPUReadback)throw new NotSupportedException("GPU mesh readback unavailable");
        if(!mesh.HasVertexAttribute(VertexAttribute.Position)||mesh.GetVertexAttributeDimension(VertexAttribute.Position)<3)
            throw new InvalidDataException("Mesh position attribute missing");
        format=(int)mesh.GetVertexAttributeFormat(VertexAttribute.Position);
        if(format is not (0 or 1))throw new NotSupportedException("Mesh position format "+format);
        int stream=mesh.GetVertexAttributeStream(VertexAttribute.Position);
        count=mesh.vertexCount;stride=mesh.GetVertexBufferStride(stream);offset=mesh.GetVertexAttributeOffset(VertexAttribute.Position);
        indexSize=mesh.indexFormat==IndexFormat.UInt16?2:4;
        var parts=new List<Section>();
        for(int i=0;i<mesh.subMeshCount;i++)
        {
            var sub=mesh.GetSubMesh(i);
            if(sub.topology!=MeshTopology.Triangles)throw new NotSupportedException("Non-triangle collision mesh");
            parts.Add(new(sub.indexStart,sub.indexCount,sub.baseVertex));
        }
        sections=parts.ToArray();
        try
        {
            vertices=mesh.GetVertexBuffer(stream);indices=mesh.GetIndexBuffer();
            vertexBytes=checked(vertices.count*vertices.stride);indexBytes=checked(indices.count*indices.stride);
            if(vertexBytes<=0||indexBytes<=0||vertexBytes>64*1024*1024||indexBytes>64*1024*1024)
                throw new InvalidDataException("Collision mesh buffer size out of bounds");
            vertexRequest=new Transfer(ref vertices,vertexBytes);
            indexRequest=new Transfer(ref indices,indexBytes);
        }
        catch{Dispose();throw;}
    }
    internal Geometry.Data Read(bool convex)
    {
        var vertexData=vertexRequest?.Data;var indexData=indexRequest?.Data;
        if(vertexData==null||indexData==null)throw new InvalidDataException("Collision mesh readback not completed");
        var data=Decode(vertexData,count,stride,offset,format,indexData,indexSize,sections);
        return convex?(Geometry.Hull(data.Vertices)??data):data;
    }
    // Pure parser also exercised against interleaved/half/16+32-bit fixtures.
    internal static Geometry.Data Decode(byte[] vertexData,int count,int stride,int offset,int format,
        byte[] indexData,int indexSize,Section[] sections)
    {
        int scalar=format==0?4:format==1?2:throw new InvalidDataException("Unsupported position format");
        if(count<1||stride<offset+scalar*3||offset<0||(long)(count-1)*stride+offset+scalar*3>vertexData.Length||indexSize is not (2 or 4))
            throw new InvalidDataException("Invalid collision vertex buffer layout");
        var points=new V[count];
        for(int i=0;i<count;i++)
        {
            int p=i*stride+offset;
            float Component(int at)=>format==0?BitConverter.ToSingle(vertexData,at):(float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(vertexData,at));
            points[i]=new(Component(p),Component(p+scalar),Component(p+scalar*2));
            if(!float.IsFinite(points[i].X)||!float.IsFinite(points[i].Y)||!float.IsFinite(points[i].Z))
                throw new InvalidDataException("Non-finite collision vertex");
        }
        var triangles=new List<int>();
        foreach(var section in sections)
        {
            if(section.Start<0||section.Count<0||section.Count%3!=0||((long)section.Start+section.Count)*indexSize>indexData.Length)
                throw new InvalidDataException("Invalid collision index section");
            for(int i=0;i<section.Count;i++)
            {
                int p=(section.Start+i)*indexSize;
                long index=(indexSize==2?BitConverter.ToUInt16(indexData,p):BitConverter.ToUInt32(indexData,p))+(long)section.BaseVertex;
                if(index<0||index>=count)throw new InvalidDataException("Collision index out of bounds");
                triangles.Add((int)index);
            }
        }
        if(triangles.Count==0)throw new InvalidDataException("Collision mesh contains no triangles");
        return new(points,triangles.ToArray());
    }
    public void Dispose()
    {
        vertexRequest?.Cancel();indexRequest?.Cancel();vertexRequest=indexRequest=null;
        try{vertices?.Dispose();}finally{vertices=null;indices?.Dispose();indices=null;}
    }
}
