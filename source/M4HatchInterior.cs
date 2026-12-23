using UnityEngine;

namespace ERRFO;

// One inward-facing well on the stationary rim. No convex cooking or query
// batching: either would risk closing the mouth or losing the open/closed state.
internal sealed class HatchOpening
{
    private static readonly Dictionary<int,Mesh> wells=new();
    private readonly GameObject plate;
    private bool open;
    private static Mesh Build(int id)
    {
        var rim=HatchRims.Points(id);
        int n=rim.Length/5;
        var vertices=new Vector3[3*n+1];
        var faces=new List<int>(15*n);
        float floor=rim[1]-.25f;
        vertices[3*n]=Vector3.up*floor;
        for(int i=0;i<n;i++)
        {
            int k=i*5;
            vertices[i]=new(rim[k],rim[k+1],rim[k+2]);
            vertices[n+i]=new(rim[k+3],rim[k+1]-.045f,rim[k+4]);
            vertices[2*n+i]=new(rim[k+3],floor,rim[k+4]);
            int j=(i+1)%n;
            for(int k0=0;k0<2*n;k0+=n)
            {
                int a=i+k0,b=j+k0;
                faces.AddRange(new[]{a,a+n,b,b,a+n,b+n});
            }
            faces.AddRange(new[]{3*n,2*n+j,2*n+i});
        }
        var mesh=new Mesh{name="ERRFO open hatch well "+id,vertices=vertices,triangles=faces.ToArray()};
        mesh.RecalculateBounds();mesh.RecalculateNormals();
        RoofMeshCache.TriangleMesh(mesh);return mesh;
    }
    internal HatchOpening(Vehicle vehicle,Transform frame,Vector3 center,string profile)
    {
        int id=HatchRims.Index(profile);
        if(!wells.TryGetValue(id,out var mesh)||mesh==null)wells[id]=mesh=Build(id);
        var anchor=VehicleMotionFrames.ParentOnSource(vehicle,frame,GroundArmorQueryBatch.RootName);
        plate=M4SplitHatch.Child("ERRFO open hatch interior",anchor.View);
        plate.SetActive(false);
        try
        {
            plate.transform.localPosition=center;
            RoofMeshCache.AddCollision(plate,mesh);
            var part=RoofGunArmor.Armor(vehicle,plate,6,false);
            ArmorViewerQueries.Register(vehicle,part,false,false);
        }
        catch{UnityEngine.Object.Destroy(plate);throw;}
    }
    internal void Set(float travel)
    {
        bool next=travel>.01f;
        if(next==open)return;
        plate.SetActive(next);open=next;
    }
}

internal static class M4HatchInterior
{
    private static Mesh? well,sealedWell;
    private static Material? finish;
    private const int Sides=32;

    private static Mesh Build(bool sealRim=false)
    {
        // The narrowest stock turret section here measures 0.378 m from the hatch axis.
        // Inward-facing walls meet the opening; exterior views see only native turret surfaces.
        const float radius=.345f,bottom=-.55f;
        float top=sealRim?.005f:-.065f;
        var vertices=new Vector3[(sealRim?3:2)*Sides+1];
        var triangles=new List<int>(Sides*9);
        for(int i=0;i<Sides;i++)
        {
            float a=i*Mathf.PI*2/Sides;
            vertices[i]=new(radius*Mathf.Cos(a),top,radius*Mathf.Sin(a));
            vertices[i+Sides]=new(vertices[i].x,bottom,vertices[i].z);
            int next=(i+1)%Sides;
            triangles.AddRange(new[]{i,next+Sides,next,i,i+Sides,next+Sides,2*Sides,next+Sides,i+Sides});
            if(sealRim)
            {
                int outer=2*Sides+1+i,outerNext=2*Sides+1+next;
                vertices[outer]=new((radius+.04f)*Mathf.Cos(a),top,(radius+.04f)*Mathf.Sin(a));
                triangles.AddRange(new[]{i,next,outer,outer,next,outerNext});
            }
        }
        vertices[2*Sides]=new Vector3(0,bottom,0);
        var mesh=new Mesh{name="ERRFO M4 turret inner wall",vertices=vertices,triangles=triangles.ToArray()};
        mesh.RecalculateBounds();mesh.RecalculateNormals();
        if(sealRim){int count=triangles.Count;for(int i=0;i<count;i+=3)triangles.AddRange(new[]{triangles[i],triangles[i+2],triangles[i+1]});mesh.triangles=triangles.ToArray();}
        RoofMeshCache.Keep(mesh);return mesh;
    }
    internal static MeshRenderer Attach(Transform parent,Material stock,int layer,Vector3 center,bool sealRim=false,Mesh? fitted=null)
    {
        if(finish==null)
        {
            var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Color");
            finish=shader!=null?new Material(shader):new Material(stock);
            finish.name="ERRFO black turret interior";
            foreach(string key in new[]{"_BaseColor","_Color","_EmissionColor","_SpecColor"})
                if(finish.HasProperty(key))finish.SetColor(key,Color.black);
            foreach(string key in new[]{"_MaskLayerBlend","_Smoothness","_SpecularHighlights","_EnvironmentReflections"})
                if(finish.HasProperty(key))finish.SetFloat(key,0);
            RoofMeshCache.Keep(finish);
        }
        if(fitted==null)
        {
            if(well==null)well=Build();
            if(sealRim&&sealedWell==null)sealedWell=Build(true);
        }
        var mesh=fitted??(sealRim?sealedWell!:well!);
        var go=M4SplitHatch.Child(mesh.name,parent);go.layer=layer;
        go.transform.localPosition=center;
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=finish;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return renderer;
    }
}
