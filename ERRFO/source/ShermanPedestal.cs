using System.IO.Compression;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// Small, shared meshes; paint follows the owning tank through repaint events.
// No texture readback, per-frame search, duplicated camouflage image or material.
internal sealed class ShermanPedestal
{
    private static Mesh[]? meshes;
    private readonly MeshRenderer source,stand,fork;
    private readonly MaterialPropertyBlock block=new();
    private readonly LODGroup? lod;
    private LOD[]? originalLods;
    private readonly MeshFilter forkFilter;
    private readonly Mesh originalFork;
    private readonly Material[] originalMaterials;
    private readonly GameObject holder;

    private static int Kind(RearDeckGeometry.Layout layout)=>layout switch
    {RearDeckGeometry.Layout.T23=>0,RearDeckGeometry.Layout.Howitzer=>1,RearDeckGeometry.Layout.Jumbo=>2,_=>throw new ArgumentException("Not a Sherman pedestal")};
    internal static void Warm()=>Load();
    private static Mesh[] Load()
    {
        if(meshes!=null && meshes.All(m=>m!=null))return meshes;
        using var rd=RoofMeshCache.Open("ERRFO.ShermanPedestal");
        if(rd.ReadInt32()!=206)throw new InvalidDataException("Pedestal geometry header");
        var result=new Mesh[6];
        try
        {
            for(int i=0;i<result.Length;i++)
            {
                var mesh=result[i]=M4SplitHatch.ReadMesh(rd,1,"ERRFO Sherman pedestal "+i);
                mesh.RecalculateTangents();
            }
            return meshes=result;
        }
        catch{foreach(var mesh in result)if(mesh!=null)Object.Destroy(mesh);throw;}
    }
    internal ShermanPedestal(Vehicle vehicle,Transform parent,Transform pitch,RearDeckGeometry.Layout layout)
    {
        int kind=Kind(layout);
        source=parent.parent.Find("m4_erla_tower").GetComponent<MeshRenderer>();
        var native=source.GetComponent<MeshFilter>().sharedMesh;
        string expected=kind==0?"mk23_turret":kind==1?"m4_high_bustle_turret":"mk23_turret.002";
        if(native==null || native.name!=expected || source.sharedMaterials.Length==0)
            throw new InvalidDataException("Sherman paint source changed: "+expected);
        fork=pitch.Find("mg_pivot").GetComponent<MeshRenderer>();
        forkFilter=fork.GetComponent<MeshFilter>();originalFork=forkFilter.sharedMesh;originalMaterials=fork.sharedMaterials;
        if(originalFork==null || originalFork.name!="mg_pivot" || originalFork.vertexCount!=228)
            throw new InvalidDataException("Scott cradle geometry changed");
        var geometry=Load();var p=RearDeckGeometry.Pivot(layout);
        holder=M4SplitHatch.Child("ERRFO detailed Sherman pedestal",parent);holder.SetActive(false);
        holder.transform.localPosition=new(p.X,0,p.Z);holder.layer=vehicle.gameObject.layer;
        stand=holder.AddComponent<MeshRenderer>();holder.AddComponent<MeshFilter>().sharedMesh=geometry[kind];
        stand.shadowCastingMode=source.shadowCastingMode;stand.receiveShadows=source.receiveShadows;
        lod=vehicle.GetComponent<LODGroup>();
        try
        {
            // Attach the matching offline exterior surface to the same transform as the stand.
            if(!RoofGunSurfaces.Mount(vehicle,holder.transform))AddCollision(vehicle,layout);
            forkFilter.sharedMesh=geometry[kind+3];
            SyncPaint();
            if(lod!=null)
            {
                var levels=lod.GetLODs();originalLods=levels.ToArray();
                // Retain the native last-level disappearance. The pedestal is
                // one draw, replacing 3-8 primitive draws in the old support.
                for(int i=0;i<levels.Length;i++)
                {
                    if(levels[i].renderers.Length==0)continue;
                    var renderers=levels[i].renderers.ToList();renderers.Add(stand);
                    levels[i].renderers=renderers.ToArray();
                }
                lod.SetLODs(levels);
            }
            holder.SetActive(true);
            Compatibility.Report("Sherman pedestal",vehicle.name_id,"APPLIED","folding socket mesh; turret paint + native material/property blocks; one support renderer");
        }
        catch{Rollback();throw;}
    }
    private void AddCollision(Vehicle vehicle,RearDeckGeometry.Layout layout)
    {
        float bottom=layout==RearDeckGeometry.Layout.Howitzer?.905f:layout==RearDeckGeometry.Layout.Jumbo?.856f:.829f;
        float top=RearDeckGeometry.MountHeight(layout)+.29f;
        var post=holder.AddComponent<BoxCollider>();post.center=new(0,(bottom+top)*.5f,-.012f);post.size=new(.12f,top-bottom,.14f);
        if(layout==RearDeckGeometry.Layout.Howitzer)
            for(int i=0;i<3;i++)
            {
                float a=i*120*Mathf.Deg2Rad;
                var foot=new Vector3(Mathf.Sin(a)*.23f,i==0?.790f:.752f,Mathf.Cos(a)*.23f);
                var head=new Vector3(Mathf.Sin(a)*.045f,.915f,Mathf.Cos(a)*.045f);
                var leg=M4SplitHatch.Child("ERRFO bridge leg collision",holder.transform);
                leg.transform.localPosition=(foot+head)*.5f;leg.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(head-foot).normalized);
                leg.AddComponent<BoxCollider>().size=new(.046f,(head-foot).magnitude,.030f);
                RoofGunArmor.Armor(vehicle,leg,25,true);
            }
        RoofGunArmor.Armor(vehicle,holder,25,true);
    }
    internal void SyncPaint()
    {
        if(source==null || stand==null || fork==null)return;
        var materials=source.sharedMaterials;
        if(materials.Length==0 || materials[0]==null)return;
        var material=materials[0];
        source.GetPropertyBlock(block,0);
        if(block.isEmpty)source.GetPropertyBlock(block);
        stand.sharedMaterial=material;fork.sharedMaterial=material;
        // Both UV channels sample a solid painted roof region. Copy the
        // actual painted/burnt state, including native tint and texture scale.
        stand.SetPropertyBlock(block);stand.SetPropertyBlock(block,0);
        fork.SetPropertyBlock(block);fork.SetPropertyBlock(block,0);
    }
    private void Rollback()
    {
        if(lod!=null && originalLods!=null)lod.SetLODs(originalLods);
        if(forkFilter!=null)forkFilter.sharedMesh=originalFork;
        if(fork!=null)fork.sharedMaterials=originalMaterials;
        if(holder!=null){holder.SetActive(false);Object.Destroy(holder);}
    }
}
