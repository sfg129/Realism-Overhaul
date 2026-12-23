using System.Text.Json;
using UnityEngine;
namespace ERRFO;

// Offline simplified native surfaces. No runtime mesh readback, convex hull
// across the whole gun, contact collider or per-frame discovery is introduced.
internal static class RoofGunSurfaces
{
    private sealed class Piece {public float[][] v{get;set;}=Array.Empty<float[]>();public int[][] t{get;set;}=Array.Empty<int[]>();internal Mesh? Mesh;}
    private sealed class Part {public int mm{get;set;}public Piece[] pieces{get;set;}=Array.Empty<Piece>();}
    private sealed class Data {public string name{get;set;}="";public int count{get;set;}public bool core{get;set;}public bool mount{get;set;}public Part[] parts{get;set;}=Array.Empty<Part>();internal RoofGunDropGeometry.Box[]? Drop;internal bool BatchWarmed;}
    private static Dictionary<(string,int),Data>? rows;
    private const string Marker="ERRFO roof gun surface ";
    private static void Load()
    {
        if(rows==null)
        {
            using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.RoofGunSurfaceGeometry.json")??throw new InvalidDataException("Missing roof gun surfaces");
            var data=JsonSerializer.Deserialize<Data[]>(stream)??throw new InvalidDataException("Empty roof gun surfaces");
            rows=data.ToDictionary(d=>(d.name,d.count));
            foreach(var d in data)if(d.parts.Length==0||d.parts.Sum(p=>p.pieces.Length)>9||d.parts.Any(p=>p.mm is not(1 or 5 or 10 or 12 or 25 or 30))||d.mount&&d.core)throw new InvalidDataException("Roof gun surface budget: "+d.name);
            // The yaw renderer may already have been split by DshkHatchVisual.
            // Both mesh identities share one support, without either hinged leaf.
            rows.Add(("DSHK_Mounted_PivotY part 0",648),rows[("DSHK_Mounted_PivotY",904)]);
            // A cached split mesh keeps the name assigned by the first preload.
            foreach(var hull in new[]{"IS2","ISU122","ISU152"})
                rows.Add(("ERRFO DShK "+hull+" part 0",648),rows[("DSHK_Mounted_PivotY",904)]);
        }
    }
    private static RoofGunDropGeometry.Box[] Loose(Data d)=>d.Drop??=RoofGunDropGeometry.Build(d.parts.Where(p=>p.mm==5).SelectMany(p=>p.pieces).Select(p=>(p.v,p.t)).ToArray());
    internal static bool Loose(Mesh mesh,out RoofGunDropGeometry.Box[] boxes)
    {
        Load();boxes=Array.Empty<RoofGunDropGeometry.Box>();
        if(!rows!.TryGetValue((mesh.name,mesh.vertexCount),out var row)||!row.core)return false;
        boxes=Loose(row);return boxes.Length>0;
    }
    private static void Warm(Data d)
    {
        if(d.core)Loose(d);
        foreach(var part in d.parts)for(int i=0;i<part.pieces.Length;i++)
        {
            var p=part.pieces[i];
            if(p.Mesh==null)p.Mesh=GroundArmorQueryBatch.SurfaceMesh("Roof-gun/"+d.name,d.name+"/"+d.count+"/"+part.mm+"/"+i,p.v,p.t);
            RoofMeshCache.Bake(p.Mesh);
        }
        if(!d.BatchWarmed&&ArmorMotionBatch.CanPreload&&ResourcesManager.isLoadingScene)
        {
            var meshes=new List<Mesh>();foreach(var part in d.parts)foreach(var piece in part.pieces)meshes.Add(piece.Mesh!);
            if(meshes.Count>1)ArmorMotionBatch.PreloadMeshes(meshes,"roof-gun|"+d.name+"|"+d.count);
            d.BatchWarmed=true;
        }
    }
    internal static void Warm(){Load();foreach(var d in rows!.Values.Distinct())Warm(d);}
    internal static bool Ammo(Vehicle vehicle,Transform source)
    {
        Load();var mesh=source.GetComponent<MeshFilter>()?.sharedMesh??source.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
        if(mesh!=null)Attach(vehicle,source,mesh);
        return VehicleMotionFrames.Find(source,Marker+1)!=null;
    }
    internal static bool Mount(Vehicle vehicle,Transform? source)
    {
        if(source==null)return false;Load();
        var mesh=source.GetComponent<MeshFilter>()?.sharedMesh;
        if(mesh==null||!rows!.TryGetValue((mesh.name,mesh.vertexCount),out var row)||!row.mount)return false;
        Attach(vehicle,source,mesh);
        return VehicleMotionFrames.Find(source,Marker+row.parts[0].mm)!=null;
    }
    internal static bool Install(Vehicle vehicle,Transform pitch)
    {
        try
        {
            Load();bool applied=false;
            foreach(var filter in pitch.GetComponentsInChildren<MeshFilter>(true))
                if(filter.sharedMesh is {} mesh)applied|=Attach(vehicle,filter.transform,mesh);
            foreach(var renderer in pitch.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if(renderer.sharedMesh is {} mesh)applied|=Attach(vehicle,renderer.transform,mesh);
            return applied;
        }
        catch(Exception error){Compatibility.Error("Roof gun surfaces",vehicle.name_id,error);return false;}
    }
    private static bool Attach(Vehicle vehicle,Transform source,Mesh mesh)
    {
        if(source.name.Contains("LOD",StringComparison.OrdinalIgnoreCase)||!rows!.TryGetValue((mesh.name,mesh.vertexCount),out var row))return false;
        bool landingGun=row.name=="M2_Browning_Body" &&
            GroundWeaponPolicy.Normalize(vehicle.gameObject.name) is "LVT2MGS" or "LVT2MGSDRIVABLE" or "LVT4MGS" or "LVT4MGSDRIVABLE";
        if(landingGun)row=rows[("LVT M2",mesh.vertexCount)];
        bool mechanism=!landingGun && (row.core ||
            (row.name is "lid" or "bolt" or "sight" or "sight leaf" &&
             GroundWeaponPolicy.Normalize(vehicle.gameObject.name)=="LVT4MGSDRIVABLE"));
        var binding=VehicleMotionFrames.Parent(vehicle,source,VehicleMotionFrames.Role.Armor,GroundArmorQueryBatch.RootName);
        if(binding.View.Find(Marker+row.parts[0].mm)!=null)
        {
            if(mechanism)foreach(var p in row.parts)if(p.mm==5&&binding.View.Find(Marker+p.mm)?.GetComponent<VehicleDamagablePart>()is {} old)GroundMechanismEntry.Add(vehicle,old);
            return row.core;
        }
        Warm(row);
        var made=new List<GameObject>();var colliders=new List<MeshCollider>();
        try
        {
            foreach(var p in row.parts)
            {
                // The rebuilt ISU and IS-2 host roofs own the opening rim.
                if(p.mm==30&&row.name=="DSHK_Mounted_PivotY"&&GroundArmorGeometry.SurfaceApplied(vehicle))continue;
                var obj=M4SplitHatch.Child(Marker+p.mm,binding.View);made.Add(obj);obj.SetActive(false);
                foreach(var piece in p.pieces)
                {
                    var collider=RoofMeshCache.AddCollisionWithFilter(obj,piece.Mesh!,null,null);colliders.Add(collider);
                    GroundArmorQueryBatch.RegisterCollider(vehicle,collider);
                }
                var armor=RoofGunArmor.Armor(vehicle,obj,p.mm,true);
                GroundLayeredArmor.Add(vehicle,armor);ArmorViewerQueries.Register(vehicle,armor,true,false);
                if(mechanism&&p.mm==5)GroundMechanismEntry.Add(vehicle,armor);
            }
            // Retire only colliders on this precise gun renderer, preserving
            // their existing physical contact shape on the non-projectile layer.
            foreach(var old in source.GetComponents<Collider>())if(old.enabled)
            {if(!old.isTrigger&&!ArmorCollision.IsQueryOnly(old))ArmorCollision.CopyContact(old);old.enabled=false;}
            foreach(var obj in made)obj.SetActive(true);
            return row.core;
        }
        catch
        {
            foreach(var c in colliders){binding.Shapes.Remove(c);GroundArmorQueryBatch.RemoveCollider(vehicle,c);c.enabled=false;}
            foreach(var obj in made){obj.SetActive(false);UnityEngine.Object.Destroy(obj);}
            throw;
        }
    }
    internal static void Native(Vehicle vehicle)
    {
        string unit=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id)?vehicle.gameObject.name:vehicle.name_id);
        string root=GroundWeaponPolicy.Normalize(vehicle.gameObject.name);
        foreach(var gun in vehicle.GetComponentsInChildren<TurretGun>(true))
        {
            if(gun.xAxis==null)continue;
            var station=GroundWeaponPolicy.Normalize(gun.gameObject.name);
            var deck=OpenMountSpace.Landing(root,station);
            if(deck==null&&!GroundRoofGunnerPose.IsOpenMount(unit,station)&&
                !GroundRoofGunnerPose.IsOpenMount(root,station))continue;
            if(!Install(vehicle,gun.xAxis.transform)&&deck!=null)
                Compatibility.Report("Landing gun surfaces",root+"/"+station,"MISSING","unrecognized gun model");
            if(gun.yAxis!=null){Mount(vehicle,gun.yAxis.transform.Find("mg_seat"));Mount(vehicle,gun.yAxis.transform.Find("DSHK_Mounted_PivotY"));}
        }
    }
}
