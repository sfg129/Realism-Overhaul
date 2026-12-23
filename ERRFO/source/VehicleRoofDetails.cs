using System.Text.Json;
using UnityEngine;

namespace ERRFO;

// Fixed, development-baked model details. No external configuration or runtime
// mesh analysis. Meshes are shared; contacts are prepared on spawn and dormant at range.
internal static class VehicleRoofDetails
{
    internal sealed record Detail(string Label,string Path,Mesh Mesh);
    private static readonly Dictionary<string,Mesh> meshes=new(StringComparer.Ordinal);
    private static readonly HashSet<string> mismatches=new(StringComparer.Ordinal);
    private static JsonDocument? document;
    private static JsonElement Data
    {
        get
        {
            if(document==null)
            {
                using var input=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.VehicleRoofDetails")
                    ??throw new InvalidDataException("Missing fixed roof details");
                using var gzip=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress);
                document=JsonDocument.Parse(gzip);
            }
            return document.RootElement;
        }
    }
    internal static string Id(Transform root)=>root.name.Replace("(Clone)","",StringComparison.Ordinal).TrimEnd();
    internal static bool Compatible(Transform root)
    {
        string id=Id(root);
        if(!Data.GetProperty("models").TryGetProperty(id,out var model))return false;
        var guard=model.GetProperty("guard");
        var visual=root.Find(guard.GetProperty("path").GetString()!)?.GetComponent<MeshFilter>()?.sharedMesh;
        var split=M4HatchLayout.For(id);
        if(visual!=null&&(visual.name==guard.GetProperty("name").GetString()&&visual.vertexCount==guard.GetProperty("count").GetInt32()
            ||split!=null&&visual.name=="ERRFO "+split.Resource))return true;
        if(mismatches.Add(id))Compatibility.Error("Fixed roof details",id,new InvalidDataException("Native detail mesh changed; fitted details skipped"));
        return false;
    }
    internal static Detail[] Read(string id,string type,bool prepareTop=false)
    {
        if(!Data.GetProperty("models").TryGetProperty(id,out var model))return Array.Empty<Detail>();
        return model.GetProperty(type).EnumerateArray().Select(row=>
        {
            string key=row.GetProperty("key").GetString()!;
            if(!meshes.TryGetValue(key,out var shape)||shape==null)
            {
                var p=Data.GetProperty("meshes").GetProperty(key);
                var v=p.GetProperty("v").EnumerateArray().Select(q=>new Vector3(q[0].GetSingle(),q[1].GetSingle(),q[2].GetSingle())).ToArray();
                var t=p.GetProperty("t").EnumerateArray().SelectMany(q=>q.EnumerateArray().Select(x=>x.GetInt32())).ToArray();
                if(v.Length is <4 or >128||t.Length is <12 or >756)throw new InvalidDataException("Invalid fixed detail: "+key);
                shape=new Mesh{name="ERRFO roof detail "+key,vertices=v,triangles=t};shape.RecalculateBounds();
                RoofMeshCache.Keep(shape);meshes[key]=shape;
                if(prepareTop)VehicleDebrisSurfaces.WarmDetail(shape,v,t);
            }
            return new Detail(row.GetProperty("label").GetString()!,row.GetProperty("path").GetString()!,shape);
        }).ToArray();
    }
    internal static void Warm(string id)
    {foreach(string type in new[]{"details","cupola"})foreach(var row in Read(id,type,type=="details"&&DebrisSettings.GenerationEnabled))RoofMeshCache.Bake(row.Mesh);}

    internal static void InstallCupola(Vehicle vehicle)
    {
        // Successful surface reconstruction already follows the native cupola.
        // This legacy fitted shell is only a fallback, including on the direct
        // RoofGunSteelSpawn entry (which bypasses the debris surface branch).
        if(USArmorSurfaceScope.Contains(GroundArmorGeometry.LayoutRoot(vehicle))&&
            GroundArmorGeometry.SurfaceApplied(vehicle))return;
        string id=Id(vehicle.transform);
        var rows=Read(id,"cupola");if(rows.Length==0)return;
        if(!Compatible(vehicle.transform))return;
        var roof=vehicle.transform.Find("TurretData/TurretY");
        if(roof==null||roof.Find("ERRFO fitted Sherman cupola")!=null)return;
        var shell=roof.GetComponent<VehicleDamagablePart>();
        if(shell==null)throw new InvalidDataException("Missing cupola damage owner");
        var group=M4SplitHatch.Child("ERRFO fitted Sherman cupola",roof);group.SetActive(false);
        try
        {
            foreach(var rowsByThickness in rows.GroupBy(r=>r.Label.EndsWith("top",StringComparison.Ordinal)))
            {
                var part=M4SplitHatch.Child(rowsByThickness.Key?"Top 25.4 mm":"Vertical armor",group.transform);
                var damage=RoofGunArmor.Armor(vehicle,part,rowsByThickness.Key?25.4f:shell.armorThickness,false);
                RoofGunArmor.CopyImpactRules(damage,shell);
                foreach(var row in rowsByThickness)RoofMeshCache.AddCollision(part,row.Mesh);
            }
            group.SetActive(true);
            Plugin.Logger.LogInfo($"ROOF DETAIL ARMOR: vehicle={id}; cupolaShapes={rows.Length}; vertical={shell.armorThickness}; top=25.4; queryOnly=true");
        }
        catch{UnityEngine.Object.Destroy(group);throw;}
    }
}

internal sealed partial class VehicleDebrisSurfaces
{
    private bool FittedDetails(Transform root)
    {
        var rows=VehicleRoofDetails.Read(VehicleRoofDetails.Id(root),"details");
        if(rows.Length==0||!VehicleRoofDetails.Compatible(root))return false;
        bool refinedM5=USArmorSurfaceScope.Contains(VehicleRoofDetails.Id(root))&&
            root.GetComponent<Vehicle>() is {} owner&&GroundArmorGeometry.SurfaceApplied(owner);
        foreach(var row in rows)
        {
            // Refined metal fittings already have their surface supports.
            // Soft stowage must not acquire a separate debris collider.
            if(refinedM5||row.Label=="Stuart rear roll")continue;
            var frame=root.Find(row.Path);
            if(frame==null)throw new InvalidDataException("Missing debris detail frame: "+row.Path);
            var obj=CreateSurface(frame,Vector3.zero,Quaternion.identity);obj.name="ERRFO debris "+row.Label;
            var collider=obj.AddComponent<MeshCollider>();RoofMeshCache.Bind(collider,row.Mesh);
            EnableSurface(collider);Supports.Add(collider);optionalObjects.Add(collider.Pointer);
            Plugin.Logger.LogInfo($"DEBRIS DETAIL: vehicle={VehicleRoofDetails.Id(root)}; feature={row.Label}; frame={row.Path}; localCentre={row.Mesh.bounds.center}; size={row.Mesh.bounds.size}; contacts=15-only");
        }
        return rows.Length>0;
    }
}
