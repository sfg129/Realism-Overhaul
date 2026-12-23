using System.Text.Json;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal sealed record StuartRoofMesh(string path,string name,int count,int slots);
internal sealed record StuartRoofLayout(string style,int baseIndex,float[] center,float[] hinge,float[] mount,float openAngle,bool roomy,
    StuartRoofMesh? near,StuartRoofMesh? far,string? resource)
{
    private static readonly Dictionary<string,StuartRoofLayout> layouts=Read();
    private static Dictionary<string,StuartRoofLayout> Read()
    {
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.StuartRoofLayouts.json")
            ??throw new InvalidDataException("Stuart mount layouts missing");
        return JsonSerializer.Deserialize<Dictionary<string,StuartRoofLayout>>(stream)!;
    }

    internal static StuartRoofLayout? For(string id)=>layouts.GetValueOrDefault(id);
    internal Vector3 Center=>Vector(center);
    internal Vector3 Hinge=>Vector(hinge);
    internal Vector3 Mount=>Vector(mount);
    internal Vector3 BearingOffset=>baseIndex switch
    {
        0=>new(.011f,0,.067f),1=>new(.005f,0,.066f),2=>new(-.002f,0,.066f),_=>new(.006f,0,-.031f)
    };
    internal float TraverseCentre=>Mathf.Atan2(Mount.x+BearingOffset.x-Center.x,Mount.z+BearingOffset.z-Center.z)*Mathf.Rad2Deg;
    private (float Left,float Right) Traverse=>roomy?(35,23):baseIndex switch
    {
        0=>(26,11),1=>(27,12),_=>(28,12)
    };
    internal float Clamp(float current,float requested)
    {
        float relative=Mathf.DeltaAngle(TraverseCentre,requested);
        float old=Mathf.DeltaAngle(TraverseCentre,current);
        // Stay at the same stop while looking through the inaccessible rear sector.
        var (left,right)=Traverse;
        if((relative < -left||relative>right) && (old<=-left+1||old>=right-1) && Mathf.Abs(relative-old)>180)
            relative=old;
        return TraverseCentre+Mathf.Clamp(relative,-left,right);
    }
    private static Vector3 Vector(float[] p)=>new(p[0],p[1],p[2]);
}

internal sealed class StuartRoofHatch:RoofHatch
{
    private sealed record Parts(Mesh Roof,Mesh Leaf,Mesh Lining,Mesh Lod);
    private static readonly Dictionary<string,Parts> parts=new();
    private readonly StuartRoofLayout layout;
    private readonly Transform turret;
    private readonly Transform? hinge;
    private readonly MeshFilter? near,far;
    private readonly Mesh? nativeNear,nativeFar;
    private readonly MeshRenderer? roof,leaf;
    private readonly MaterialPropertyBlock? paint;
    private readonly Parts? cut;
    private bool installed;
    private readonly Renderer lining;

    private static Parts Load(StuartRoofLayout layout)
    {
        string key=layout.resource!;
        if(parts.TryGetValue(key,out var old)&&old.Roof!=null)return old;
        using var reader=RoofMeshCache.Open("ERRFO."+key);
        if(reader.ReadInt32()!=2||reader.ReadInt32()!=layout.near!.slots)throw new InvalidDataException(key);
        var roof=M4SplitHatch.ReadMesh(reader,layout.near.slots,key+" roof");
        var leaf=M4SplitHatch.ReadMesh(reader,1,key+" cover");
        M4SplitHatch.AddBackFaces(leaf);
        var lining=M4SplitHatch.ReadMesh(reader,1,key+" interior");
        if(reader.ReadInt32()!=layout.far!.slots)throw new InvalidDataException(key);
        var far=M4SplitHatch.ReadMesh(reader,layout.far.slots,key+" roof LOD");
        foreach(var mesh in new[]{roof,leaf,lining,far})RoofMeshCache.Keep(mesh);
        return parts[key]=new(roof,leaf,lining,far);
    }

    internal static void Warm(StuartRoofLayout layout)=>Load(layout);

    internal StuartRoofHatch(Vehicle vehicle,Transform turret,Transform holder,StuartRoofLayout layout)
    {
        this.layout=layout;this.turret=turret;
        MeshFilter Find(StuartRoofMesh data)
        {
            var direct=vehicle.transform.Find(data.path)?.GetComponent<MeshFilter>();
            var filter=direct??turret.Find(data.path["TurretPivot/Turret1/".Length..])?.GetComponent<MeshFilter>();
            var mesh=filter?.sharedMesh;
            if(mesh==null||mesh.name!=data.name||mesh.vertexCount!=data.count||mesh.subMeshCount!=data.slots)
                throw new InvalidDataException("Stuart hatch mesh changed: "+data.path);
            return filter!;
        }
        near=Find(layout.near!);far=Find(layout.far!);
        nativeNear=near.sharedMesh;nativeFar=far.sharedMesh;cut=Load(layout);
        roof=near.GetComponent<MeshRenderer>();paint=new();
        hinge=M4SplitHatch.Child("ERRFO Stuart hatch hinge",holder).transform;
        hinge.localPosition=layout.Hinge;
        var lid=M4SplitHatch.Child("ERRFO Stuart hatch cover",hinge);
        lid.transform.localPosition=-layout.Hinge;
        lid.AddComponent<MeshFilter>().sharedMesh=cut.Leaf;
        leaf=lid.AddComponent<MeshRenderer>();
        leaf.sharedMaterial=roof.sharedMaterials[0];
        lining=M4HatchInterior.Attach(holder,roof.sharedMaterials[0],vehicle.gameObject.layer,Vector3.zero,fitted:cut.Lining);
    }

    internal override Vector3 BodyCenter(Transform bearing)=>bearing.InverseTransformPoint(turret.TransformPoint(layout.Center));
    internal override bool NativeElbows=>true;
    internal override float BodyRadius=>layout.roomy?.125f:.048f;
    internal override bool UsesOpeningHand(int index,Transform bearing)=>index==0;
    internal bool WideHatch=>layout.roomy;
    internal float BearingOffsetFromRest(Transform bearing)
        =>Mathf.DeltaAngle(layout.TraverseCentre,bearing.localEulerAngles.y);
    internal Vector3 Brace(Transform bearing,Quaternion torso)
    {
        var centre=BodyCenter(bearing);
        return centre+torso*new Vector3(WideHatch?-.20f:-.16f,.035f,.09f);
    }
    internal override Vector3 HandContact(int index)
    {
        var point=layout.Center+new Vector3(index==0?-.10f:.10f,.024f,-.13f);
        return hinge!=null?hinge.TransformPoint(point-layout.Hinge):turret.TransformPoint(point);
    }
    internal override void SetPosition(float amount)
    {
        if(hinge==null)return;
        if(!installed){near!.sharedMesh=cut!.Roof;far!.sharedMesh=cut.Lod;installed=true;SyncPaint();}
        hinge.localRotation=Quaternion.Euler(layout.openAngle*Mathf.SmoothStep(0,1,amount),0,0);
        lining.enabled=amount>.01f;
    }
    internal override void RegisterPaint(Vehicle vehicle)
    {
        var manager=vehicle.GetComponent<CamouflageManager>();
        if(leaf!=null&&manager?.targetMeshes!=null)
            manager.targetMeshes=manager.targetMeshes.Append(leaf).ToArray();
        SyncPaint();
    }
    internal override void SyncPaint()
    {
        if(roof==null||leaf==null)return;
        leaf.sharedMaterial=roof.sharedMaterials[0];roof.GetPropertyBlock(paint!,0);leaf.SetPropertyBlock(paint!,0);
    }
    internal void Rollback()
    {
        if(!installed)return;
        near!.sharedMesh=nativeNear;far!.sharedMesh=nativeFar;
    }
}

internal sealed class StuartRoofHardware
{
    internal const int Capacity=250;
    internal const float ArmorThickness=12.7f;
    internal const string Ammo="browning_30cal_belt";
    internal const string Donor="Browning 30Cal Stationary";
    internal const string AnimatorId="OnVehicleSeat_MG_1_NoLean";
    internal const string AnimatorPath="assets/er2 assets/prefabs/animation controllers/mgs/onvehicleseat_mg_1_nolean.overridecontroller";
    internal static bool CommanderHatchEnabled { get; } = false;
    private static Mesh[]? meshes;
    private static readonly Dictionary<string,Material> materials=new();
    private static GameObject? donor;
    private readonly GameObject box;
    private readonly StuartRoofBelt belt;
    private readonly Renderer[] nativeBelt;
    private bool visible=true;

    internal static GameObject Prefab()
    {
        if(donor!=null)return donor;
        donor=ItemsDatabase.GetPropPrefabCached(Donor)
            ??ItemsDatabase.GetAssetBundle("er2vehicles",null!)?.LoadAsset("assets/er2 assets/prefabs/vehicles/mgs/browning 30cal stationary.prefab")?.TryCast<GameObject>();
        return donor??throw new InvalidDataException("Native fixed M1919A4 unavailable");
    }

    private static Mesh[] Load()
    {
        if(meshes!=null&&meshes[0]!=null)return meshes;
        using var reader=RoofMeshCache.Open("ERRFO.StuartHardware");
        if(reader.ReadInt32()!=1)throw new InvalidDataException("Stuart mount mesh format");
        var result=new Mesh[11];
        for(int i=0;i<result.Length;i++)
        {
            result[i]=M4SplitHatch.ReadMesh(reader,1,"ERRFO Stuart M1919 hardware "+i);
            result[i].RecalculateTangents();RoofMeshCache.Keep(result[i]);
        }
        return meshes=result;
    }

    private const string NativeBelt="browning_m1919/ammobelt_animated_1";
    private static Material GunMaterial(Transform pitch)
        =>pitch.Find("browning_m1919").GetComponentsInChildren<MeshRenderer>(true).First(r=>r.sharedMaterial!=null).sharedMaterial;
    private static Material Finish(Material stock,string file)
    {
        if(materials.TryGetValue(file,out var material)&&material!=null)return material;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO."+file+".jpg")!;
        using var memory=new MemoryStream();stream.CopyTo(memory);
        var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
        if(!ImageConversion.LoadImage(texture,memory.ToArray(),true))throw new InvalidDataException(file);
        RoofMeshCache.Keep(texture);
        return materials[file]=GermanRoofHardware.CloneFinish(stock,"ERRFO "+file,texture,Color.white,.15f);
    }

    internal static void Warm()
    {
        Load();StuartRoofBelt.Warm();GroundArmorGeometry.WarmLateStuartMounts();
        var pitch=Prefab().transform.Find("yAxis/xAxis");
        var stock=GunMaterial(pitch);
        foreach(string name in new[]{"StuartEarly","StuartLate","StuartBox"})Finish(stock,name);
    }

    internal static TurretGun MakeGun(Vehicle vehicle,Transform holder,StuartRoofLayout layout)
    {
        var copy=Object.Instantiate(Prefab(),holder,false);
        copy.name="ERRFO Stuart M1919A4";
        var gun=copy.GetComponent<TurretGun>();
        if(gun==null||gun.yAxis==null||gun.xAxis==null||gun.weapons?.Length!=1||gun.scopePosition==null)
            throw new InvalidDataException("Fixed M1919A4 donor layout changed");
        // Keep the weapon rig but remove the donor's independent stationary vehicle.
        foreach(var component in copy.GetComponents<Component>())
            if(component!=null&&component.Pointer!=gun.Pointer&&component.Pointer!=copy.transform.Pointer)
                Object.DestroyImmediate(component);
        for(int i=copy.transform.childCount-1;i>=0;i--)
        {
            var child=copy.transform.GetChild(i);
            if(child.Pointer!=gun.yAxis.transform.Pointer)child.gameObject.SetActive(false);
        }
        var yaw=gun.yAxis.transform;
        foreach(string path in new[]{"mouny","seat","main.003"})
            if(yaw.Find(path) is {} child&&child!=null)child.gameObject.SetActive(false);
        copy.transform.localPosition=layout.Mount;
        copy.transform.localRotation=Quaternion.identity;
        yaw.localPosition=layout.BearingOffset;yaw.localRotation=Quaternion.identity;
        gun.xAxis.transform.localPosition=-layout.BearingOffset;gun.xAxis.transform.localRotation=Quaternion.identity;
        foreach(var renderer in gun.xAxis.GetComponentsInChildren<Renderer>(true))
            if(renderer.name.EndsWith("_LOD",StringComparison.OrdinalIgnoreCase))renderer.enabled=false;
        gun.rootVehicle=vehicle;gun.lookPosition=null!;
        gun.yAxisBond=180;gun.xAxisBond=60;gun.xAxisBondDown=60;
        gun.rotationSpeed=GroundTraversePolicy.StandSpeed;gun.independentLookRotation=true;gun.isAA=true;
        return gun;
    }

    internal StuartRoofHardware(Vehicle vehicle,TurretGun gun,StuartRoofLayout layout)
    {
        var geometry=Load();
        var yaw=gun.yAxis.transform;var pitch=gun.xAxis.transform;
        var stock=GunMaterial(pitch);
        bool late=layout.baseIndex==3;
        var finish=Finish(stock,late?"StuartLate":"StuartEarly");
        GameObject Part(int i,Transform parent,string name,Material material)
        {
            var obj=M4SplitHatch.Child(name,parent);obj.layer=vehicle.gameObject.layer;
            obj.AddComponent<MeshFilter>().sharedMesh=geometry[i];
            obj.AddComponent<MeshRenderer>().sharedMaterial=material;return obj;
        }
        int support=layout.baseIndex switch {0=>0,1=>2,2=>6,_=>8};
        // Each stock turret already includes the fixed socket, including the
        // three early types. Only fit the extracted rotating bracket onto it.
        var bracket=Part(late?8:support+1,yaw,"ERRFO M1919 traverse bracket",finish);
        bracket.transform.localPosition=-layout.BearingOffset;
        var cradle=Part(late?9:4,pitch,"ERRFO M1919 cradle",finish);
        AddBracketArmor(vehicle,layout,bracket.transform,cradle.transform);
        box=Part(late?10:5,pitch,"ERRFO M1919 ammunition box",Finish(stock,"StuartBox"));
        RoofGunArmor.AmmoBox(vehicle,box.transform,new(late?-.130f:-.155f,late?-.0325f:-.0295f,-.0535f),
            new(.232f,.167f,.089f),thickness:1);
        var beltObject=pitch.Find(NativeBelt);
        var native=beltObject?.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if(native?.sharedMaterial==null)throw new InvalidDataException("Native M1919 belt unavailable");
        nativeBelt=beltObject!.GetComponentsInChildren<Renderer>(true).ToArray();
        foreach(var renderer in nativeBelt)renderer.forceRenderingOff=true;
        belt=new StuartRoofBelt(pitch,native.sharedMaterial,vehicle.gameObject.layer,late);
        if(!RoofGunSurfaces.Install(vehicle,pitch))
        {
            var steel=M4SplitHatch.Child("ERRFO M1919 receiver steel",pitch);
            var part=RoofGunArmor.Armor(vehicle,steel,5,true);GroundLayeredArmor.Add(vehicle,part);ArmorViewerQueries.Register(vehicle,part,true,false);
            Box(steel,new(0,.02f,-.16f),new(.11f,.10f,.40f));
            Box(steel,new(-.004f,.027f,.268f),new(.026f,.026f,.457f));
        }
    }

    private static void AddBracketArmor(Vehicle vehicle,StuartRoofLayout layout,Transform bracket,Transform cradle)
    {
        bool fitted=GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(vehicle))=="M5A11944STUART"&&
            GroundArmorGeometry.SurfaceApplied(vehicle);
        var bearing=AttachLayer(bracket,"M1919 traverse bracket");
        var fork=AttachLayer(cradle,"M1919 elevation cradle");
        int bearingIndex=layout.baseIndex switch {0=>1,1=>3,2=>7,_=>8};
        GroundArmorGeometry.LateStuartMount(vehicle,bearing,bearingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
        GroundArmorGeometry.LateStuartMount(vehicle,fork,layout.baseIndex==3?"9":"4");

        GameObject AttachLayer(Transform parent,string name)
        {
            // Both moving parts use non-convex surfaces. Keep each on its own
            // kinematic source frame before the inactive pedestal is enabled.
            var binding=VehicleMotionFrames.ParentOnSource(vehicle,parent,GroundArmorQueryBatch.RootName);
            var body=binding.Frame.LogicalBody??binding.Frame.Body;
            if(body==null||!body.isKinematic||binding.Frame.IsolationFailed)
                throw new InvalidOperationException("Missing kinematic Stuart query frame: "+name);
            var part=M4SplitHatch.Child(GroundArmorGeometry.LayerPrefix+name,binding.View);
            bool layered=GroundLayeredArmor.Available;
            RoofGunArmor.Armor(vehicle,part,fitted?1:ArmorThickness,!layered);
            if(layered)GroundLayeredArmor.Add(vehicle,part.GetComponent<VehicleDamagablePart>());
            return part;
        }
    }

    private static void Box(GameObject part,Vector3 center,Vector3 size)
    {
        var collision=part.AddComponent<BoxCollider>();
        ArmorCollision.QueryOnly(collision);
        collision.center=center;
        collision.size=size;
    }

    internal void Fallback()
    {
        belt.Hide();box.SetActive(true);
        foreach(var renderer in nativeBelt)renderer.forceRenderingOff=false;
    }

    internal void Tick(Seats seat,TurretWeapon weapon)
    {
        bool show=seat.reloadEndTime<Time.time;
        if(show!=visible){visible=show;box.SetActive(show);}
        belt.Tick(weapon.loadedAmmoCount,show);
    }
}
