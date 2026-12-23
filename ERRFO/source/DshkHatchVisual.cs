using System.IO.Compression;
using UnityEngine;

namespace ERRFO;

internal sealed class DshkHatchVisual
{
    private readonly Vehicle vehicle;
    private readonly HatchOpening aperture;
    private readonly List<VehicleDamagablePart> lidParts=new();
    private static readonly Dictionary<(int Count,string Hull),Mesh[]> cache=new();
    private readonly Transform[,] hinges=new Transform[2,2];
    private readonly List<MeshRenderer> painted=new(6);
    private readonly List<(MeshRenderer Renderer,int Slot)> fittings=new();
    private readonly MeshRenderer skinRenderer;
    private readonly MaterialPropertyBlock block=new();
    private Material? hatchFinish;
    private Material? finishSource;
    private Texture? appliedCamo;
    private readonly MaterialPropertyBlock paintBlock=new();
    private readonly Vector3[] axis=new Vector3[2];
    internal DshkHatchVisual(Vehicle vehicle,Transform bearing)
    {
        this.vehicle=vehicle;
        var turret=vehicle.transform.Find("MainTurret/AxisY/ER2_IS2_Turret");
        string hull=turret!=null?"IS2":vehicle.gameObject.name.Contains("122")?"ISU122":"ISU152";
        bool rebuiltRoof=GroundArmorGeometry.HasApplied(vehicle);
        var roofImpact=rebuiltRoof?(turret??vehicle.transform.Find("ER2_ISU_152_Hull_COLL_TOP"))
            ?.GetComponent<VehicleDamagablePart>():null;
        skinRenderer=(turret!=null?turret:vehicle.transform.Find("ER2_ISU_152_Hull")).GetComponent<MeshRenderer>();
        var hi=bearing.Find("DSHK_Mounted_PivotY");
        var filters=new[]{hi.GetComponent<MeshFilter>(),hi.Find("DSHK_Mounted_PivotY_LOD").GetComponent<MeshFilter>()};
        var mesh=new Mesh[2][];
        for(int i=0;i<2;i++)
        {
            int n=i==0?904:323;
            var native=filters[i].sharedMesh;
            if(native==null || native.vertexCount!=n || native.subMeshCount!=2 || native.name!=filters[i].name)
                throw new InvalidDataException("Unexpected DShK ring mesh "+filters[i].name);
            var pieces=Get(n,hull,native.name);
            mesh[i]=pieces;
        }
        var lod=vehicle.GetComponent<LODGroup>();
        var levels=lod.GetLODs();
        var extras=new Dictionary<IntPtr,Renderer[]>();
        for(int i=0;i<2;i++)
        {
            var parent=filters[i].transform;
            var original=parent.GetComponent<MeshRenderer>();
            painted.Add(original);fittings.Add((original,0));
            var leaves=new Renderer[2];
            axis[i]=parent.InverseTransformDirection(bearing.forward);
            for(int k=0;k<2;k++)
            {
                float x=k==0?-.232f:.232f;
                var h=M4SplitHatch.Child("ERRFO DShK hinge",parent).transform;
                h.localPosition=parent.InverseTransformPoint(bearing.TransformPoint(new Vector3(x,.011f,0)));
                hinges[i,k]=h;
                var leaf=M4SplitHatch.Child("ERRFO DShK hatch leaf",h);
                leaf.transform.localPosition=-h.localPosition;
                leaf.layer=parent.gameObject.layer;
                leaf.AddComponent<MeshFilter>().sharedMesh=mesh[i][k+1];
                var r=leaf.AddComponent<MeshRenderer>();
                r.sharedMaterials=original.sharedMaterials;r.shadowCastingMode=original.shadowCastingMode;r.receiveShadows=original.receiveShadows;
                // Some prefabs put only one of these renderers into the vehicle LOD list.
                r.enabled=original.enabled;leaves[k]=r;painted.Add(r);
                if(i==0)
                {
                    leaf.SetActive(false);
                    // Only the panels move around the two hinge axes.
                    RoofMeshCache.AddCollision(leaf,rebuiltRoof?GroundArmorGeometry.DshkLidSurface(k):mesh[i][k+1]);
                    var part=RoofGunArmor.Armor(vehicle,leaf,rebuiltRoof?30:25,!rebuiltRoof);lidParts.Add(part);
                    if(roofImpact!=null)RoofGunArmor.CopyImpactRules(part,roofImpact);
                    VehicleDebrisSurfaces.Lid(leaf.transform);
                    leaf.SetActive(true);
                }
            }
            extras.Add(original.Pointer,leaves);
        }
        for(int i=0;i<levels.Length;i++)
        {
            var level=levels[i];var renderers=level.renderers.ToList();
            foreach(var renderer in level.renderers)
                if(renderer!=null && extras.TryGetValue(renderer.Pointer,out var leaves))renderers.AddRange(leaves);
            level.renderers=renderers.ToArray();levels[i]=level;
        }
        foreach(string name in new[]{"xAxis/DSHK_Mounted","xAxis/DSHK_Mounted/DSHK_Mounted_LOD"})
        {
            var gun=bearing.Find(name)?.GetComponent<MeshRenderer>();
            if(gun!=null && gun.sharedMaterials.Length>1 && gun.sharedMaterials[1].name.StartsWith("ER2_IS2",StringComparison.Ordinal))
                fittings.Add((gun,1));
        }
        if(rebuiltRoof)
        {
            // The opening has flat sides at the hinges. The metal between
            // those edges and the circular roof cut turns with the bearing.
            var seat=M4SplitHatch.Child("RO DShK hatch rim",hi);
            seat.SetActive(false);
            try
            {
                RoofMeshCache.AddCollision(seat,GroundArmorGeometry.DshkLidSurface(2));
                var part=RoofGunArmor.Armor(vehicle,seat,30,false);
                if(roofImpact!=null)RoofGunArmor.CopyImpactRules(part,roofImpact);
                ArmorViewerQueries.Register(vehicle,part,false,false);
                seat.SetActive(true);
            }
            catch { UnityEngine.Object.Destroy(seat);throw; }
        }
        aperture=new(vehicle,bearing,Vector3.zero,hull);
        lod.SetLODs(levels);
        for(int i=0;i<2;i++)filters[i].sharedMesh=mesh[i][0];
        Place(0);
        try{SyncPaint();}
        catch(Exception e){Compatibility.Error("DShK initial camouflage",hull,e);}
    }

    internal static void Warm(string hull)
    {
        foreach(int count in new[]{904,323})
        {
            var pieces=Get(count,hull,"ERRFO DShK "+hull);
            if(count==904){RoofMeshCache.Bake(pieces[1]);RoofMeshCache.Bake(pieces[2]);}
        }
    }
    private static Mesh[] Get(int count,string hull,string name)
    {
        if(cache.TryGetValue((count,hull),out var pieces)&&pieces.All(p=>p!=null))return pieces;
        try{pieces=Load(count,hull,name);}
        catch(Exception e){Compatibility.Error("DShK hatch camouflage mesh",hull+"/"+count,e);pieces=Load(count,"",name);}
        return cache[(count,hull)]=pieces;
    }

    private static Mesh[] Load(int count,string hull,string name)
    {
        using var rd=RoofMeshCache.Open("ERRFO.DshkHatch"+count+hull);
        return Enumerable.Range(0,3).Select(part=>M4SplitHatch.ReadMesh(rd,2,name+" part "+part,paintedCamoUvs:hull.Length!=0)).ToArray();
    }

    internal void Dispose()
    {
        if(hatchFinish!=null)UnityEngine.Object.Destroy(hatchFinish);
        hatchFinish=null;finishSource=null;appliedCamo=null;
    }

    internal void SyncPaint(Texture? selected=null)
    {
        var skin=skinRenderer.sharedMaterials[0];
        int tex=CamouflageManager.MaskLayerTextureId,st=CamouflageManager.MaskLayerTexture_STId;
        skinRenderer.GetPropertyBlock(block,0);
        if(block.isEmpty)skinRenderer.GetPropertyBlock(block);
        // The texture argument is the actual selected scheme, including workshop paint.
        // On late creation, recover the assignment already made to the vehicle.
        if(selected!=null)appliedCamo=selected;
        var active=appliedCamo??block.GetTexture(tex);
        if(active==null && skin.HasProperty(tex))active=skin.GetTexture(tex);
        if(active==null)return;
        if(hatchFinish==null || finishSource!=skin)
        {
            var finish=new Material(skin){name="ERRFO DShK hatch paint"};
            foreach(string keyword in new[]{"_MASK_LAYER_ON","_MASK_LAYER_G_CHANNEL","_MASK_LAYER_UV2","_NORMALMAP","_METALLICSPECGLOSSMAP","_ALPHATEST_ON"})
                finish.DisableKeyword(keyword);
            finish.SetFloat("_MaskLayerBlend",0);
            if(finish.HasProperty("_MetallicSpecGlossMap"))finish.SetTexture("_MetallicSpecGlossMap",null);
            if(finish.HasProperty("_Metallic"))finish.SetFloat("_Metallic",0);
            if(finish.HasProperty("_BumpMap"))finish.SetTexture("_BumpMap",null);
            if(hatchFinish!=null)UnityEngine.Object.Destroy(hatchFinish);
            hatchFinish=finish;finishSource=skin;
        }
        var scale=skin.HasProperty(tex)?skin.GetTextureScale("_MaskLayerTexture"):Vector2.one;
        var offset=skin.HasProperty(tex)?skin.GetTextureOffset("_MaskLayerTexture"):Vector2.zero;
        var transform=block.HasVector(st)?block.GetVector(st):new Vector4(scale.x,scale.y,offset.x,offset.y);
        paintBlock.Clear();
        paintBlock.SetTexture("_BaseMap",active);
        paintBlock.SetVector("_BaseMap_ST",transform);
        paintBlock.SetColor("_BaseColor",block.HasColor("_BaseColor")?block.GetColor("_BaseColor"):
            skin.HasProperty("_BaseColor")?skin.GetColor("_BaseColor"):Color.white);
        foreach(var r in painted)
        {
            var slots=r.sharedMaterials;
            if(slots[1]!=hatchFinish){slots[1]=hatchFinish;r.sharedMaterials=slots;}
            r.SetPropertyBlock(paintBlock,1);
        }
        // Mechanical fittings keep their original base maps and metal masks.
        block.SetTexture(tex,active);block.SetVector(st,transform);
        foreach(var fitting in fittings)fitting.Renderer.SetPropertyBlock(block,fitting.Slot);
        Compatibility.Report("DShK hatch paint",skinRenderer.name,"APPLIED","active camouflage texture="+active.name);
    }

    internal void Place(float opening)
    {
        aperture.Set(opening>0?1f:0f);
        foreach(var part in lidParts)GroundLayeredArmor.SetHatchOpen(vehicle,part,opening>.01f);
        float shut=1-Mathf.SmoothStep(0,1,opening);
        for(int i=0;i<2;i++)
        {
            hinges[i,0].localRotation=Quaternion.AngleAxis(-135*shut,axis[i]);
            hinges[i,1].localRotation=Quaternion.AngleAxis(138*shut,axis[i]);
        }
    }
}
