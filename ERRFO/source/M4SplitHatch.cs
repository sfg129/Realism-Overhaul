using System.IO.Compression;
using UnityEngine;

namespace ERRFO;

internal sealed class M4SplitHatch : RoofHatch
{
    private sealed record Geometry(Mesh Near, Mesh Left, Mesh Right, Mesh Far);
    private static readonly Dictionary<string,Geometry> cache=new();
    private readonly M4HatchLayout layout;
    private readonly HatchOpening aperture;
    private readonly Vehicle vehicle;
    private readonly MeshFilter near,far;
    
    private readonly Transform lidRing;
    private readonly Transform[] hinges=new Transform[2];
    private readonly MeshRenderer[] leaves=new MeshRenderer[2];
    private readonly MeshRenderer originalRenderer;
    private readonly MaterialPropertyBlock block=new();
    private readonly MeshRenderer ringPaint;
    private bool showing;
    private readonly List<VehicleDamagablePart> lidParts=new();

    internal static GameObject Child(string name,Transform parent)
    {
        var obj=new GameObject(name);
        obj.transform.SetParent(parent,false);
        return obj;
    }
    internal static Mesh ReadMesh(BinaryReader reader,int slots,string name,bool paintedCamoUvs=false)
    {
        var points=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();
        var uv2=new List<Vector2>();var tangents=new List<Vector4>();var faces=new int[slots][];
        Vector3 Read3()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        for(int slot=0;slot<slots;slot++)
        {
            int count=reader.ReadInt32(),indexCount=reader.ReadInt32(),start=points.Count;
            for(int i=0;i<count;i++)
            {
                points.Add(Read3());normals.Add(Read3());
                var baseUV=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                var camoUV=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                uv.Add(paintedCamoUvs && slot==1?camoUV:baseUV);uv2.Add(camoUV);
                tangents.Add(new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()));
            }
            var triangles=faces[slot]=new int[indexCount];
            for(int i=0;i<indexCount;i++)triangles[i]=start+reader.ReadInt32();
        }
        var mesh=new Mesh{name=name,vertices=points.ToArray(),normals=normals.ToArray(),uv=uv.ToArray(),
            uv2=uv2.ToArray(),tangents=tangents.ToArray(),subMeshCount=slots};
        for(int i=0;i<slots;i++)mesh.SetTriangles(faces[i],i,false);
        mesh.RecalculateBounds();
        RoofMeshCache.Keep(mesh);
        return mesh;
    }
    internal static void AddBackFaces(Mesh mesh)
    {
        var vertices=mesh.vertices.ToArray();
        var normals=mesh.normals.ToArray();
        var uv=mesh.uv.ToArray();
        var uv2=mesh.uv2.ToArray();
        var tangents=mesh.tangents.ToArray();
        var front=mesh.triangles.ToArray();
        int count=vertices.Length;
        mesh.vertices=vertices.Concat(vertices).ToArray();
        mesh.normals=normals.Concat(normals.Select(n=>-n)).ToArray();
        mesh.uv=uv.Concat(uv).ToArray();
        mesh.uv2=uv2.Concat(uv2).ToArray();
        mesh.tangents=tangents.Concat(tangents.Select(t=>new Vector4(t.x,t.y,t.z,-t.w))).ToArray();
        var faces=new int[front.Length*2];
        Array.Copy(front,faces,front.Length);
        for(int i=0;i<front.Length;i+=3)
        {
            faces[front.Length+i]=front[i]+count;
            faces[front.Length+i+1]=front[i+2]+count;
            faces[front.Length+i+2]=front[i+1]+count;
        }
        mesh.triangles=faces;
        mesh.RecalculateBounds();
    }
    internal static void Warm(M4HatchLayout layout)
    { var geometry=Load(layout);RoofMeshCache.Bake(geometry.Left);RoofMeshCache.Bake(geometry.Right); }
    private static Geometry Load(M4HatchLayout layout)
    {
        if(cache.TryGetValue(layout.Resource,out var result) && result.Near!=null && result.Far!=null &&
            result.Left!=null && result.Right!=null)return result;
        using var reader=RoofMeshCache.Open("ERRFO."+layout.Resource);
        if(reader.ReadInt32()!=171)throw new InvalidDataException("M4 hatch header");
        string prefix="ERRFO "+layout.Resource;
        return cache[layout.Resource]=new(ReadMesh(reader,layout.NearMaterials,prefix),
            ReadMesh(reader,1,prefix+" left lid"),ReadMesh(reader,1,prefix+" right lid"),
            ReadMesh(reader,layout.FarMaterials,prefix+" LOD"));
    }

    private static void CheckMesh(Mesh mesh,string expected,int vertices,int materials)
    {
        if(mesh==null || mesh.name!=expected || mesh.vertexCount!=vertices || mesh.subMeshCount!=materials)
            throw new InvalidDataException("Unexpected M4 hatch source for "+expected+" ("+vertices+" vertices)");
    }

    internal M4SplitHatch(Vehicle vehicle,Transform turret,Transform holder,Transform ring,M4HatchLayout layout)
    {
        near=turret.Find("m4_erla_tower").GetComponent<MeshFilter>();
        far=near.transform.Find("m4_erla_tower.001").GetComponent<MeshFilter>();
        CheckMesh(near.sharedMesh,layout.NearName,layout.NearVertices,layout.NearMaterials);
        CheckMesh(far.sharedMesh,layout.FarName,layout.FarVertices,layout.FarMaterials);
        this.layout=layout;this.vehicle=vehicle;
        originalRenderer=near.GetComponent<MeshRenderer>();
        M4HatchInterior.Attach(holder,originalRenderer.sharedMaterials[0],near.gameObject.layer,layout.Center);
        aperture=new(vehicle,holder,layout.Center,layout.Resource);
        ringPaint=ring.Find("mg_seat").GetComponent<MeshRenderer>();
        lidRing=Child("ERRFO split hatch hinges",ring).transform;
        lidRing.localPosition=Vector3.zero;
        lidRing.gameObject.SetActive(false);
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var offset=new Vector3(side*.39f,0,0);
            var hinge=Child("hinge",lidRing).transform;
            hinges[i]=hinge; hinge.localPosition=offset;
            var obj=Child("lid",hinge);
            obj.transform.localPosition=-layout.Center-offset;
            obj.layer=near.gameObject.layer;
            obj.AddComponent<MeshFilter>();
            leaves[i]=obj.AddComponent<MeshRenderer>();
        }
        if(GroundArmorGeometry.SurfaceApplied(vehicle))SetPosition(0);
    }
    private void InstallLidArmor()
    {
        var turretArmor=near.GetComponentInParent<VehicleDamagablePart>();
        GameObject? addedRing=null;
        var contacts=new List<GameObject>();
        try
        {
        addedRing=GroundArmorGeometry.SurfaceRingArmor(vehicle,ringPaint.transform,layout.LoaderRing,turretArmor);
        for(int i=0;i<leaves.Length;i++)
        {
            var leaf=leaves[i];
            var obj=leaf.gameObject;
            var part=GroundArmorGeometry.SurfaceLidArmor(vehicle,leaf.transform,layout.Resource,i);
            if(part==null)
            {
                RoofMeshCache.AddCollision(obj,obj.GetComponent<MeshFilter>().sharedMesh);
                part=RoofGunArmor.Armor(vehicle,obj,25.4f,true);
            }
            lidParts.Add(part);
            if(turretArmor!=null)RoofGunArmor.CopyImpactRules(part,turretArmor);
            VehicleDebrisSurfaces.Lid(leaf.transform);
        }
        if(addedRing!=null)foreach(var old in ringPaint.GetComponents<Collider>())
            if(old.enabled&&!old.isTrigger&&!ArmorCollision.IsQueryOnly(old))contacts.Add(ArmorCollision.CopyContact(old));
        GroundArmorGeometry.RetireSurfaceHatchFallback(vehicle,near.transform.parent);
        // All replacement queries are ready before retiring the native bearing.
        if(addedRing!=null)foreach(var old in ringPaint.GetComponents<Collider>())old.enabled=false;
        }
        catch
        {
            foreach(var contact in contacts){contact.SetActive(false);UnityEngine.Object.Destroy(contact);}
            foreach(var part in lidParts)GroundArmorGeometry.DiscardHatchSurface(vehicle,part.gameObject);
            lidParts.Clear();
            if(addedRing!=null)GroundArmorGeometry.DiscardHatchSurface(vehicle,addedRing);
            throw;
        }
    }
    internal override void RegisterPaint(Vehicle vehicle)
    {
        var cm=vehicle.GetComponent<CamouflageManager>();
        var skin=originalRenderer.sharedMaterials[0];
        foreach(var leaf in leaves)leaf.sharedMaterial=skin;
        // Native repaint is asynchronous and works on a fixed renderer list, by material slot.
        if(cm!=null && cm.targetMeshes!=null)
            cm.targetMeshes=cm.targetMeshes.Concat(new Renderer[]{leaves[0],leaves[1],ringPaint}).ToArray();
        SyncPaint();
    }
    internal override void SyncPaint()
    {
        var skin=originalRenderer.sharedMaterials[0];
        originalRenderer.GetPropertyBlock(block,0);
        var texId=CamouflageManager.MaskLayerTextureId;
        if(block.GetTexture(texId)==null && skin.HasProperty(texId))
            block.SetTexture(texId,skin.GetTexture(texId));
        if(!block.HasVector(CamouflageManager.MaskLayerTexture_STId))
        {
            var scale=skin.GetTextureScale("_MaskLayerTexture");var offset=skin.GetTextureOffset("_MaskLayerTexture");
            block.SetVector(CamouflageManager.MaskLayerTexture_STId,new Vector4(scale.x,scale.y,offset.x,offset.y));
        }
        // Paint both faces and the Scott bearing, keeping the bearing's own normal/detail map.
        block.SetTexture("_MaskLayerMask",Texture2D.whiteTexture);
        foreach(string key in new[]{"_MaskLayerBrightness","_MaskLayerContrast","_MaskLayerBlend"})
            if(skin.HasProperty(key))block.SetFloat(key,skin.GetFloat(key));
        foreach(var leaf in leaves){leaf.sharedMaterial=skin;leaf.SetPropertyBlock(block,0);}
        ringPaint.SetPropertyBlock(block,0);
    }
    // Slightly aft of the midpoint on the inside face of each real hinged leaf.
    internal override Vector3 HandContact(int index)=>hinges[index].TransformPoint(new Vector3(index==0?.225f:-.225f,-.018f,-.06f));
    internal override void SetPosition(float amount)
    {
        if(!showing)
        {
            // Leave the native renderers, live paint materials and their overrides in place.
            var geometry=Load(layout);
            leaves[0].GetComponent<MeshFilter>().sharedMesh=geometry.Left;
            leaves[1].GetComponent<MeshFilter>().sharedMesh=geometry.Right;
            InstallLidArmor();
            near.sharedMesh=geometry.Near;far.sharedMesh=geometry.Far;
            SyncPaint();
            lidRing.gameObject.SetActive(true);showing=true;
        }
        // The bearing carries both leaves at every angle, including fully shut.
        foreach(var part in lidParts)GroundLayeredArmor.SetHatchOpen(vehicle,part,amount>.01f);
        aperture.Set(amount);
        float blend=Mathf.SmoothStep(0,1,amount);
        hinges[0].localRotation=Quaternion.Euler(0,0,100*blend);
        hinges[1].localRotation=Quaternion.Euler(0,0,-100*blend);
    }
}
