using UnityEngine;
namespace ERRFO;

// Rigid cartridges on a shared skinned mesh: no rigid bodies, joints or collision.
// The native weapon still owns ammunition, reload timing and every firing event.
internal sealed class GermanRoofBelt
{
    private const int Capacity=150;
    private const float Step=1f/30f;
    private static Mesh? shared,farMesh;
    private const int ExposedLinks=18;
    private static Vector3[][]? path;
    private static Quaternion[][]? rotations;
    private readonly Transform[] bones;
    internal readonly SkinnedMeshRenderer Renderer;
    private readonly SkinnedMeshRenderer distant;
    private int count=Capacity,fromCount=Capacity,lastDrawn=-1;
    private float nextUpdate,nextRangeCheck,travelStart,advance;
    private bool near=true,initialized;
    internal static void Warm()=>Load();
    private static Mesh Load()
    {
        if(shared!=null&&farMesh!=null)return shared;
        using var r=RoofMeshCache.Open("ERRFO.GermanRoofBeltRound");
        int nv=r.ReadInt32(),ni=r.ReadInt32();
        if(nv!=230||ni!=498)throw new InvalidDataException("MG34 cartridge geometry changed");
        var one=new Vector3[nv];var normals=new Vector3[nv];var uv=new Vector2[nv];
        for(int i=0;i<nv;i++){one[i]=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());normals[i]=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());uv[i]=new(r.ReadSingle(),r.ReadSingle());}
        var indices=new int[ni];for(int i=0;i<ni;i++)indices[i]=r.ReadInt32();
        var vertices=new Vector3[nv*Capacity];var ns=new Vector3[vertices.Length];var uvs=new Vector2[vertices.Length];
        var weights=new BoneWeight[vertices.Length];var ts=new int[ni*Capacity];var bind=new Matrix4x4[Capacity];
        for(int b=0;b<Capacity;b++)
        {
            Array.Copy(one,0,vertices,b*nv,nv);Array.Copy(normals,0,ns,b*nv,nv);Array.Copy(uv,0,uvs,b*nv,nv);
            for(int i=0;i<nv;i++)weights[b*nv+i]=new BoneWeight{boneIndex0=b,weight0=1};
            for(int i=0;i<ni;i++)ts[b*ni+i]=indices[i]+b*nv;
            bind[b]=Matrix4x4.identity;
        }
        using var p=RoofMeshCache.Open("ERRFO.GermanRoofBeltPath");
        if(p.ReadInt32()!=Capacity)throw new InvalidDataException("MG34 feed capacity changed");
        path=new Vector3[Capacity+1][];rotations=new Quaternion[Capacity+1][];
        for(int c=0;c<=Capacity;c++)
        {
            path[c]=new Vector3[c];rotations[c]=new Quaternion[c];
            for(int i=0;i<c;i++){path[c][i]=new(p.ReadSingle(),p.ReadSingle(),p.ReadSingle());rotations[c][i]=new(p.ReadSingle(),p.ReadSingle(),p.ReadSingle(),p.ReadSingle());}
        }
        var mesh=new Mesh{name="ERRFO MG34 150 linked rounds",vertices=vertices,normals=ns,uv=uvs,triangles=ts,boneWeights=weights,bindposes=bind};
        mesh.RecalculateTangents();mesh.bounds=new Bounds(new(-.08f,-.20f,-.14f),new(.35f,.65f,.25f));
        farMesh=new Mesh{name="ERRFO MG34 exposed feed LOD",vertices=vertices.Take(nv*ExposedLinks).ToArray(),normals=ns.Take(nv*ExposedLinks).ToArray(),uv=uvs.Take(nv*ExposedLinks).ToArray(),triangles=ts.Take(ni*ExposedLinks).ToArray(),boneWeights=weights.Take(nv*ExposedLinks).ToArray(),bindposes=bind.Take(ExposedLinks).ToArray()};
        farMesh.RecalculateTangents();farMesh.bounds=mesh.bounds;RoofMeshCache.Keep(farMesh);
        RoofMeshCache.Keep(mesh);return shared=mesh;
    }
    internal GermanRoofBelt(Transform parent,Material material,int layer)
    {
        var mesh=Load();var go=M4SplitHatch.Child("ERRFO MG34 150-round feed",parent);go.layer=layer;
        bones=new Transform[Capacity];for(int i=0;i<Capacity;i++)bones[i]=M4SplitHatch.Child("link "+i,go.transform).transform;
        Renderer=go.AddComponent<SkinnedMeshRenderer>();Renderer.sharedMesh=mesh;Renderer.sharedMaterial=material;
        Renderer.bones=bones;Renderer.rootBone=go.transform;Renderer.quality=SkinQuality.Bone1;
        Renderer.localBounds=mesh.bounds;Renderer.updateWhenOffscreen=false;
        var far=M4SplitHatch.Child("ERRFO MG34 feed LOD",parent);far.layer=layer;
        distant=far.AddComponent<SkinnedMeshRenderer>();distant.sharedMesh=farMesh;distant.sharedMaterial=material;
        distant.bones=bones.Take(ExposedLinks).ToArray();distant.rootBone=go.transform;distant.localBounds=mesh.bounds;
        distant.quality=SkinQuality.Bone1;distant.updateWhenOffscreen=false;distant.forceRenderingOff=true;
        Draw(1);initialized=true;
    }
    private void Draw(float fraction)
    {
        for(int i=0;i<(near?Capacity:ExposedLinks);i++)
        {
            if(i>=count)
            {if(!initialized||i<lastDrawn)bones[i].localScale=Vector3.zero;continue;}
            if(!initialized||i>=lastDrawn)bones[i].localScale=Vector3.one;
            var pos=path![count][i];var rot=rotations![count][i];
            if(fraction<1&&fromCount>count)
            {
                // Surviving link i was link i+consumed before firing. Lower folded
                // rows stay put; only the released fold rises towards the inlet.
                int old=i+fromCount-count;
                pos=Vector3.LerpUnclamped(path[fromCount][old],pos,fraction);
                rot=Quaternion.SlerpUnclamped(rotations[fromCount][old],rot,fraction);
            }
            bones[i].SetLocalPositionAndRotation(pos,rot);
        }
        lastDrawn=count;
    }
    internal void Tick(int loaded,bool show)
    {
        loaded=Math.Clamp(loaded,0,Capacity);float now=Time.unscaledTime;
        if(loaded!=count){fromCount=count;advance=loaded<count&&count-loaded<=4?1:0;count=loaded;travelStart=now;}
        Renderer.forceRenderingOff=!show||!near;distant.forceRenderingOff=!show||near;
        if(!show||(!Renderer.isVisible&&!distant.isVisible)||now<nextUpdate)return;
        if(now>=nextRangeCheck)
        {
            nextRangeCheck=now+.5f;var player=PlayerController.currentController?.ControlledCharacter;
            bool close=player!=null&&(player.transform.position-Renderer.transform.position).sqrMagnitude<=12f*12f;
            if(close!=near){near=close;initialized=false;lastDrawn=-1;}
        }
        nextUpdate=now+(near?Step:.5f);
        Renderer.forceRenderingOff=!near;distant.forceRenderingOff=near;
        float fraction=near&&advance>0?Mathf.Clamp01((now-travelStart)/.055f):1;
        if(count==lastDrawn&&advance==0)return;
        Draw(fraction);initialized=true;
        if(fraction>=1)advance=0;
    }
}
