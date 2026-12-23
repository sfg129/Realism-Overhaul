using UnityEngine;
using Object=UnityEngine.Object;
namespace ERRFO;

internal sealed class GermanRoofHatch:RoofHatch
{
    private sealed record Geometry(Mesh Near,Mesh Far,Mesh[] Leaves);
    private static readonly Dictionary<string,Geometry> cache=new();
    private readonly GermanRoofLayout layout;
    private readonly HatchOpening aperture;
    private readonly Vehicle vehicle;
    private readonly List<VehicleDamagablePart> lidParts=new();
    private readonly Transform turret;
    private readonly MeshFilter near,far;
    private readonly Mesh nativeNear,nativeFar;
    private readonly MeshRenderer skin;
    private readonly Transform[] hinges;
    private readonly MeshRenderer[] leaves;
    private readonly GameObject? staticLid;
    private readonly MaterialPropertyBlock block=new();
    internal const string PlateId="Swivel hatch plate",FittingId="Swivel hatch fittings";
    private readonly Transform? swivelCarrier;
    private const string CarrierName="ERRFO swivel query carrier";
    private const string MovingPath="ERRFO German roof MG/ERRFO hatch hinge 0/ERRFO native hatch leaf/"+CarrierName;
    internal static Transform? FindCarrier(Transform turret)=>turret.Find(CarrierName)??turret.Find(MovingPath);
    internal static Transform SwivelParent(Transform turret)
    {
        // Both non-convex sheets must have a kinematic owner BEFORE activation,
        // even when there is no roof mount or installation fails.
        var existing=FindCarrier(turret);
        if(existing!=null)
        {
            if(existing.GetComponent<Rigidbody>() is not {} rb||!rb.isKinematic)
                throw new InvalidDataException("Invalid swivel query carrier");
            return existing;
        }
        var go=M4SplitHatch.Child(CarrierName,turret);
        try
        {
            go.layer=turret.gameObject.layer;
            var body=go.AddComponent<Rigidbody>();
            body.isKinematic=true;body.useGravity=false;body.interpolation=RigidbodyInterpolation.None;
            return go.transform;
        }
        catch{Object.Destroy(go);throw;}
    }
    private bool installed;
    internal GermanRoofHatch(Vehicle vehicle,Transform turret,Transform holder,GermanRoofLayout layout)
    {
        this.layout=layout;this.turret=turret;this.vehicle=vehicle;
        staticLid=GroundArmorGeometry.CupolaLid(turret)?.gameObject;
        var lidSource=staticLid?.GetComponent<VehicleDamagablePart>();
        float lidArmor=lidSource?.armorThickness??
            (layout.root.Contains("Tiger")?40:16);
        MeshFilter Require(GermanRoofMesh source)
        {
            var mf=vehicle.transform.Find(source.path)?.GetComponent<MeshFilter>();var mesh=mf?.sharedMesh;
            if(mesh==null||mesh.name!=source.name||mesh.vertexCount!=source.count||mesh.subMeshCount!=source.slots)
                throw new InvalidDataException("German hatch mesh changed: "+source.path);
            return mf!;
        }
        near=Require(layout.near);far=Require(layout.far);nativeNear=near.sharedMesh;nativeFar=far.sharedMesh;
        var impactSource=lidSource??near.GetComponentInParent<VehicleDamagablePart>();
        skin=near.GetComponent<MeshRenderer>();var geometry=Load(layout);
        var lining=M4SplitHatch.Child("ERRFO German cupola interior",holder).transform;lining.localPosition=layout.Center-Vector3.up*layout.liningDrop;
        float scale=(layout.radius-.025f)/.345f;lining.localScale=new(scale,1,scale);
        M4HatchInterior.Attach(lining,skin.sharedMaterials[0],vehicle.gameObject.layer,Vector3.zero,true);
        aperture=new(vehicle,holder,layout.Center,layout.root);
        int count=geometry.Leaves.Length;hinges=new Transform[count];leaves=new MeshRenderer[count];
        for(int i=0;i<count;i++)
        {
            var pivot=layout.Hinge;if(layout.kind=="split"&&i==1)pivot.x=2*layout.Center.x-pivot.x;
            var h=M4SplitHatch.Child("ERRFO hatch hinge "+i,holder).transform;h.localPosition=pivot;hinges[i]=h;
            var leaf=M4SplitHatch.Child("ERRFO native hatch leaf",h);leaf.transform.localPosition=-pivot;
            leaf.AddComponent<MeshFilter>().sharedMesh=geometry.Leaves[i];var mr=leaf.AddComponent<MeshRenderer>();mr.sharedMaterial=skin.sharedMaterials[0];leaves[i]=mr;
            if(layout.Ring)
            {
                var carrier=FindCarrier(turret);
                var plate=carrier?.Find(GroundArmorGeometry.Prefix+PlateId);
                var fittings=carrier?.Find(GroundArmorGeometry.LayerPrefix+FittingId);
                if(plate!=null||fittings!=null)
                {
                    var lid=plate?.GetComponent<VehicleDamagablePart>();
                    var hardware=fittings?.GetComponent<VehicleDamagablePart>();
                    if(count!=1||lid==null||hardware==null||hardware.armorThickness!=1f||
                        plate!.GetComponent<MeshCollider>()==null||fittings!.GetComponent<MeshCollider>()==null)
                        throw new InvalidDataException("Incomplete moving hatch surface pair: "+layout.root);
                    swivelCarrier=SwivelParent(turret);
                    lidParts.Add(lid);
                    VehicleDebrisSurfaces.Lid(plate);
                    continue;
                }
            }
            RoofMeshCache.AddCollision(leaf,geometry.Leaves[i]);
            var part=RoofGunArmor.Armor(vehicle,leaf,lidArmor,false);lidParts.Add(part);
            VehicleDebrisSurfaces.Lid(leaf.transform);
            if(impactSource!=null)RoofGunArmor.CopyImpactRules(part,impactSource);
        }
    }
    internal static void Warm(GermanRoofLayout layout)=>Load(layout);
    private static Geometry Load(GermanRoofLayout layout)
    {
        if(cache.TryGetValue(layout.resource,out var ready)&&ready.Near!=null)return ready;
        using var r=RoofMeshCache.Open("ERRFO."+layout.resource);
        if(r.ReadInt32()!=20261108)throw new InvalidDataException("German roof mesh format");
        int slots=r.ReadInt32(),n=r.ReadInt32();
        if(slots!=layout.near.slots||n!=(layout.kind=="split"?2:1))throw new InvalidDataException("German hatch counts");
        var near=M4SplitHatch.ReadMesh(r,slots,layout.resource+" open");var leaves=new Mesh[n];
        for(int i=0;i<n;i++){leaves[i]=M4SplitHatch.ReadMesh(r,1,layout.resource+" leaf "+i);M4SplitHatch.AddBackFaces(leaves[i]);leaves[i].RecalculateTangents();if(layout.Ring)RoofMeshCache.TriangleMesh(leaves[i]);else RoofMeshCache.Bake(leaves[i]);}
        slots=r.ReadInt32();int count=r.ReadInt32();if(slots!=layout.far.slots||count!=n)throw new InvalidDataException("German hatch LOD counts");
        var far=M4SplitHatch.ReadMesh(r,slots,layout.resource+" LOD open");
        // Small lid meshes remain visible with the native LOD body; no second lid is needed.
        return cache[layout.resource]=new(near,far,leaves);
    }
    internal override Vector3 BodyCenter(Transform bearing)=>bearing.InverseTransformPoint(turret.TransformPoint(layout.Center));
    internal override bool NativeElbows=>true;
    internal override float BodyRadius=>Mathf.Max(.04f,layout.radius-.22f);
    internal override bool UsesOpeningHand(int index,Transform bearing)
    {
        if(layout.kind=="split")return true;
        float side=(bearing.InverseTransformPoint(turret.TransformPoint(layout.Hinge))-BodyCenter(bearing)).x;
        return index==(side<=0?0:1);
    }
    internal override Vector3 HandContact(int index)
    {
        int i=Math.Min(index,hinges.Length-1);var p=layout.Center;
        p.x+=(index==0?-.11f:.11f);p.y+=.025f;
        var pivot=layout.Hinge;if(layout.kind=="split"&&i==1)pivot.x=2*layout.Center.x-pivot.x;
        return hinges[i].TransformPoint(p-pivot);
    }
    internal override void SetPosition(float amount)
    {
        if(!installed)
        {
            var geometry=Load(layout);
            near.sharedMesh=geometry.Near;far.sharedMesh=geometry.Far;installed=true;
            if(staticLid!=null)staticLid.SetActive(false);
            if(swivelCarrier!=null)
            {
                // Pivot and leaf translations cancel at rest. Keep the original local
                // coordinates and never toggle the fitting with the plate's role.
                swivelCarrier.SetParent(leaves[0].transform,false);
            }
            SyncPaint();
        }
        foreach(var part in lidParts)GroundLayeredArmor.SetHatchOpen(vehicle,part,amount>.01f);
        aperture.Set(amount);
        float t=Mathf.SmoothStep(0,1,amount);
        for(int i=0;i<hinges.Length;i++)
        {
            var pivot=layout.Hinge;if(layout.kind=="split"&&i==1)pivot.x=2*layout.Center.x-pivot.x;
            // Lift clear before swivelling, then lower onto the open stop.
            // Reversing the same curve raises an open lid before closing it.
            float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.20f,t))
                *(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.80f,1,t)));
            hinges[i].localPosition=pivot+(layout.Ring?Vector3.up*(layout.hatchLift*lift):Vector3.zero);
            hinges[i].localRotation=layout.Ring?Quaternion.Euler(0,layout.hatchOpenYaw*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.20f,.80f,t)),0)
                :layout.hingeX?Quaternion.Euler(-105*t,0,0):Quaternion.Euler(0,0,(i==0?105:-105)*t);
        }
    }
    internal override void RegisterPaint(Vehicle vehicle)
    {
        var cm=vehicle.GetComponent<CamouflageManager>();
        if(cm?.targetMeshes!=null)cm.targetMeshes=cm.targetMeshes.Concat(leaves.Cast<Renderer>()).ToArray();
        SyncPaint();
    }
    internal override void SyncPaint()
    {
        skin.GetPropertyBlock(block,0);
        foreach(var leaf in leaves){leaf.sharedMaterial=skin.sharedMaterials[0];leaf.SetPropertyBlock(block,0);}
    }
    internal void Rollback()
    {
        aperture.Set(0);
        if(swivelCarrier!=null)
        {
            swivelCarrier.SetParent(turret,false);
            GroundLayeredArmor.SetHatchOpen(vehicle,lidParts[0],false);
        }
        near.sharedMesh=nativeNear;far.sharedMesh=nativeFar;
        if(staticLid!=null)staticLid.SetActive(true);
    }
}
