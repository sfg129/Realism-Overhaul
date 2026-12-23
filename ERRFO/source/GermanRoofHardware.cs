using UnityEngine;
using Object=UnityEngine.Object;
namespace ERRFO;

// Shared mount geometry/materials; native ammunition drives the preset 150-round belt.
internal sealed class GermanRoofHardware
{
    private static Mesh[]? meshes;
    private static Mesh? nativeGun;
    private static int nativeVertices,nativeSlots;
    private static Material? paint,beltMaterial;
    private readonly GameObject bag;
    private readonly GermanRoofBelt belt;
    private bool visible=true;
    internal static void Warm(){Load();WarmNativeGun();GermanRoofBelt.Warm();}
    private static void WarmNativeGun()
    {
        if(nativeGun!=null)return;
        using var reader=RoofMeshCache.Open("ERRFO.GermanRoofNativeMG34");
        int count=reader.ReadInt32(),slots=reader.ReadInt32();
        var mesh=M4SplitHatch.ReadMesh(reader,slots,"ERRFO native MG34 bag-fed");
        nativeVertices=count;nativeSlots=slots;nativeGun=mesh;
    }
    internal static void WarmAppearance(GameObject donor,GameObject beltDonor)
    {
        var pitch=donor.transform.Find("MG42")?.GetComponent<TurretGun>()?.xAxis?.transform;
        var stock=pitch?.Find("MG34_HD_VEH")?.GetComponent<MeshRenderer>()?.sharedMaterial;
        if(stock==null)throw new InvalidDataException("Native MG34 material unavailable");
        Material(stock);ReadBeltMaterial(beltDonor);
    }
    internal static void ReplaceDrum(Transform pitch)
    {
        var filter=pitch.Find("MG34_HD_VEH")?.GetComponent<MeshFilter>();
        if(filter?.sharedMesh==null)throw new InvalidDataException("Native MG34 mesh unavailable");
        WarmNativeGun();
        if(filter.sharedMesh.name!="MG34_HD_VEH"||filter.sharedMesh.vertexCount!=nativeVertices||filter.sharedMesh.subMeshCount!=nativeSlots)
            throw new InvalidDataException("Native MG34 mesh changed");
        filter.sharedMesh=nativeGun;
    }
    private static Mesh[] Load()
    {
        if(meshes!=null&&meshes[0]!=null)return meshes;
        using var reader=RoofMeshCache.Open("ERRFO.GermanRoofMount");
        int n=reader.ReadInt32();if(n!=4)throw new InvalidDataException("MG34 mount meshes changed");
        var result=new Mesh[n];for(int i=0;i<n;i++){result[i]=M4SplitHatch.ReadMesh(reader,1,"ERRFO MG34 mount "+i);result[i].RecalculateTangents();}
        return meshes=result;
    }
    internal static Material CloneFinish(Material stock,string name,Texture texture,Color tint,float metallic)
    {
        // ER2 ships its own shader; standard Unity/URP shader names are stripped.
        // Copy a renderer's live material instead of relying on Shader.Find.
        if(stock==null||stock.shader==null)throw new InvalidDataException("Native MG34 material unavailable");
        var result=new Material(stock){name=name};
        try
        {
            foreach(string key in new[]{"_BaseMap","_MainTex"})
                if(result.HasProperty(key)){result.SetTexture(key,texture);result.SetTextureScale(key,Vector2.one);result.SetTextureOffset(key,Vector2.zero);}
            foreach(string key in new[]{"_BaseColor","_Color"})if(result.HasProperty(key))result.SetColor(key,tint);
            // The MG34's normal and metal textures have a different UV layout.
            foreach(string key in new[]{"_BumpMap","_MetallicSpecGlossMap","_SmoothnessMap","_HeightMap","_MaskLayerTexture","_MaskLayerMask"})
                if(result.HasProperty(key))result.SetTexture(key,null);
            foreach(string key in new[]{"_BumpScale","_NormalMapToggle","_OcclusionToggle","_MaskLayerOn","_MaskLayerBlend","_AlphaTestToggle","_AlphaClip","_CrossfadeOn","_Blood","_Burns"})
                if(result.HasProperty(key))result.SetFloat(key,0);
            foreach(string key in new[]{"_NORMALMAP","_ALPHATEST_ON","_CROSSFADE_ON"})result.DisableKeyword(key);
            foreach(string key in new[]{"_Smoothness","_Glossiness"})if(result.HasProperty(key))result.SetFloat(key,.22f);
            if(result.HasProperty("_Metallic"))result.SetFloat("_Metallic",metallic);
            RoofMeshCache.Keep(result);return result;
        }
        catch{Object.Destroy(result);throw;}
    }
    private static Material Material(Material stock)
    {
        if(paint!=null)return paint;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GermanRoofMount.jpg")!;
        using var memory=new MemoryStream();stream.CopyTo(memory);
        var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
        if(!ImageConversion.LoadImage(texture,memory.ToArray(),true))throw new InvalidDataException("MG34 mount texture");
        texture.name="ERRFO MG34 mount texture";
        try{paint=CloneFinish(stock,"ERRFO MG34 mount",texture,Color.white,.15f);RoofMeshCache.Keep(texture);return paint;}
        catch{Object.Destroy(texture);throw;}
    }
    internal GermanRoofHardware(Vehicle v,Transform bearing,Transform pitch,float distance,float height,TurretGun gun)
    {
        var data=Load();
        var stock=pitch.Find("MG34_HD_VEH")?.GetComponent<MeshRenderer>()?.sharedMaterial;
        if(stock==null)throw new InvalidDataException("Native MG34 renderer material unavailable");
        var material=Material(stock);
        GameObject? ammoBag=null;
        for(int i=0;i<data.Length;i++)
        {
            var obj=M4SplitHatch.Child(i==3?"ERRFO MG34 loaded bag":"ERRFO MG34 mount "+i,bearing);
            obj.transform.localPosition=new(0,height,distance);
            obj.AddComponent<MeshFilter>().sharedMesh=data[i];obj.AddComponent<MeshRenderer>().sharedMaterial=material;
            obj.layer=v.gameObject.layer;
            if(i==3)ammoBag=obj;
            else if(!RoofGunSurfaces.Mount(v,obj.transform))
                throw new InvalidDataException("MG34 mount surface missing: "+i);
        }
        bag=ammoBag!;
        // The bag and feed tray move with the gun, preserving belt alignment at every elevation.
        bag.transform.SetParent(pitch,true);
        var bagBounds=data[3].bounds;
        RoofGunArmor.AmmoBox(v,bag.transform,bagBounds.center,bagBounds.size);
        belt=new GermanRoofBelt(pitch,GetBeltMaterial(),v.gameObject.layer);
        if(!RoofGunSurfaces.Install(v,pitch))
        {var steel=M4SplitHatch.Child("ERRFO MG34 receiver steel",pitch);var hit=steel.AddComponent<BoxCollider>();hit.center=new(0,.018f,-.18f);hit.size=new(.10f,.11f,.42f);var part=RoofGunArmor.Armor(v,steel,5,true);GroundLayeredArmor.Add(v,part);ArmorViewerQueries.Register(v,part,true,false);}
    }
    private static Material GetBeltMaterial()
    {
        if(beltMaterial!=null)return beltMaterial;
        var prefab=ItemsDatabase.GetPropPrefabCached("MG34 Stationary")
            ??ItemsDatabase.GetAssetBundle("er2vehicles",null!)?.LoadAsset("assets/er2 assets/prefabs/vehicles/mgs/mg34 stationary.prefab")?.TryCast<GameObject>();
        if(prefab==null)throw new InvalidDataException("Native ground MG34 donor unavailable");
        return ReadBeltMaterial(prefab);
    }
    private static Material ReadBeltMaterial(GameObject prefab)
    {
        if(beltMaterial!=null)return beltMaterial;
        var donor=prefab?.transform.Find("yAxis/xAxis/mg42_body/mg34/ammobelt_animated_2");
        if(donor==null)throw new InvalidDataException("Native ground MG34 belt unavailable");
        var materialSource=donor.GetComponentInChildren<SkinnedMeshRenderer>();
        if(materialSource?.sharedMaterial==null)throw new InvalidDataException("Native ground MG34 belt material unavailable");
        beltMaterial=materialSource.sharedMaterial;RoofMeshCache.Keep(beltMaterial);return beltMaterial;
    }
    internal void Tick(Seats seat,TurretWeapon weapon)
    {
        bool show=seat.reloadEndTime<Time.time&&weapon.loadedAmmoCount>0;
        belt.Tick(weapon.loadedAmmoCount,show);
        if(show==visible)return;
        visible=show;bag.SetActive(show);
    }
}
