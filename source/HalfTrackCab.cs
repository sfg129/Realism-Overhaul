using UnityEngine;

namespace ERRFO;

// The native cab meshes are not CPU-readable. Refit the existing renderers
// with the edited local models, preserving their materials and LOD bindings.
internal sealed class HalfTrackCab
{
    private sealed class Binding
    {
        public string path {get;set;}="";
        public string id {get;set;}="";
        public int vertices {get;set;}
    }
    private sealed class Model
    {
        public string name {get;set;}="";
        public int count {get;set;}
        public int stride {get;set;}
        public byte[] points {get;set;}=Array.Empty<byte>();
        public int[][] faces {get;set;}=Array.Empty<int[]>();
        internal void Validate()
        {
            if(count is <100 or >16000 || stride is not (14 or 16) ||
               points.Length!=count*stride*4 || faces.Length is <1 or >16 ||
               faces.Any(f=>f.Length%3!=0||f.Any(i=>i<0||i>=count)))
                throw new InvalidDataException("Invalid cab mesh: "+name);
        }
        internal Mesh Build()
        {
            Validate();
            var v=new Vector3[count];var n=new Vector3[count];var t=new Vector4[count];
            var uv=new Vector2[count];var uv2=new Vector2[count];var uv3=stride==16?new Vector2[count]:null;
            using var reader=new BinaryReader(new MemoryStream(points,false));
            float F()=>reader.ReadSingle();
            for(int i=0;i<count;i++)
            {
                v[i]=new(F(),F(),F());n[i]=new(F(),F(),F());t[i]=new(F(),F(),F(),F());
                uv[i]=new(F(),F());uv2[i]=new(F(),F());if(uv3!=null)uv3[i]=new(F(),F());
            }
            var mesh=new Mesh();
            try
            {
                mesh.name=name;mesh.vertices=v;mesh.normals=n;mesh.tangents=t;
                mesh.uv=uv;mesh.uv2=uv2;if(uv3!=null)mesh.uv3=uv3;
                mesh.subMeshCount=faces.Length;
                for(int i=0;i<faces.Length;i++)mesh.SetTriangles(faces[i],i,false);
                mesh.RecalculateBounds();
                return mesh;
            }
            catch { UnityEngine.Object.Destroy(mesh);throw; }
        }
    }
    private static readonly Dictionary<string,Mesh> cache=new();
    private static readonly Dictionary<string,Binding[]> paths=new();
    private readonly List<(MeshFilter Filter,Mesh Edited,Mesh Original)> changes=new(2);
    internal static HalfTrackCab Prepare(Vehicle vehicle,string key)
    {
        if(!paths.TryGetValue(key,out var rows))
            paths[key]=rows=VehicleGeometryStore.Read<Binding>("CabVisual",key);
        if(rows.Length!=2)throw new InvalidDataException("Missing cab LOD: "+key);
        var plan=new HalfTrackCab();
        foreach(var row in rows)
        {
            var node=vehicle.transform.Find(row.path);
            var filter=node==null?null:node.GetComponent<MeshFilter>();
            var original=filter==null?null:filter.sharedMesh;
            if(!cache.TryGetValue(row.id,out var edited)||edited==null)
                cache[row.id]=edited=VehicleGeometryStore.Read<Model>("CabMesh",row.id).Single().Build();
            // The Priest adds the through-slit and its reveal to both LODs.
            // Keep the source mesh check independent of the edited LOD count.
            int sourceCount=key=="M7PRIEST"?row.vertices:edited.vertexCount;
            if(filter==null||original==null||original.name!=edited.name||
               (original.Pointer!=edited.Pointer&&original.vertexCount!=sourceCount)||original.subMeshCount!=edited.subMeshCount)
                throw new InvalidDataException("Changed cab model: "+key+"/"+row.path);
            plan.changes.Add((filter,edited,original));
        }
        return plan;
    }
    internal void Commit(Vehicle vehicle,string key)
    {
        try {foreach(var item in changes)item.Filter.sharedMesh=item.Edited;}
        catch
        {
            foreach(var item in changes)if(item.Filter!=null)item.Filter.sharedMesh=item.Original;
            throw;
        }
        try { AlignViews(vehicle,key); }
        catch(Exception e){Compatibility.Error("Cab view",key,e);}
    }

    // These heights are local to the two closed shutter meshes. Leave seat
    // transforms, weapon sights and any added crew positions alone.
    private static void AlignViews(Vehicle vehicle,string key)
    {
        var seats=vehicle.seats;
        if(seats==null || seats.Length==0)return;
        var root=vehicle.transform;
        if(key=="M7PRIEST")
        {
            var driver=seats[0];
            if(driver==null || !driver.isDriver || driver.connectedTurret!=null || driver.visionPort!=null)return;
            // The stock driver looks from the soldier's head. The closed
            // reveal passes horizontal rays only at 1.8891 to 1.9012 m.
            var eye=new GameObject("RO Priest driver view");
            try
            {
                eye.SetActive(false);
                eye.transform.SetParent(root,false);
                eye.transform.localPosition=new(-.489f,1.8975f,1.55f);
                var port=eye.AddComponent<VehViewPort>();
                port.camPos=eye.transform;
                port.camShiftOnRotate=0;
                eye.SetActive(true);
                driver.visionPort=port;
            }
            catch { UnityEngine.Object.Destroy(eye);throw; }
            return;
        }
        float height=key is "M3HALFTRACKM45QUADMOUNT" or "M3HALFTRACK75CMGMC" ? 1.738f : 1.724f;
        foreach(string name in new[]{"view_driver","view_passenger"})
        {
            var eye=root.Find(name);
            var port=eye==null?null:eye.GetComponent<VehViewPort>();
            if(port?.camPos==null || port.camPos.Pointer!=eye!.Pointer)continue;
            var point=eye.localPosition;
            point.y=height;
            eye.localPosition=point;
            // The 75 mm GMC has a right-hand port but no reference to it.
            if(name=="view_passenger" && key=="M3HALFTRACK75CMGMC" && seats.Length>3)
            {
                var rider=seats[3];
                if(rider!=null && !rider.isDriver && rider.connectedTurret==null && rider.visionPort==null &&
                   rider.seat!=null && rider.seat.name=="Seat0 (3)")rider.visionPort=port;
            }
        }
    }
}
