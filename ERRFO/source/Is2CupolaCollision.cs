using HarmonyLib;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class Is2CupolaCollision
{
    private const string Prefix="ERRFO IS-2 cupola sector ";
    private static Mesh[]? meshes;

    internal static void Warm(){foreach(var mesh in Load())RoofMeshCache.Bake(mesh);}
    private static Mesh[] Load()
    {
        if(meshes!=null && meshes.All(m=>m!=null))return meshes;
        using var stream=typeof(Is2CupolaCollision).Assembly.GetManifestResourceStream("ERRFO.Is2CupolaCollision")
            ?? throw new InvalidDataException("Missing IS-2 cupola geometry");
        using var reader=new BinaryReader(stream);
        int sectors=reader.ReadInt32();
        if(sectors!=12)throw new InvalidDataException("Unexpected cupola sector count");
        var result=new Mesh[sectors];
        for(int i=0;i<sectors;i++)
        {
            int count=reader.ReadInt32(),indices=reader.ReadInt32();
            var vertices=new Vector3[count];var triangles=new int[indices];
            for(int j=0;j<count;j++)vertices[j]=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            for(int j=0;j<indices;j++)triangles[j]=reader.ReadInt32();
            result[i]=new Mesh{name=Prefix+i,vertices=vertices,triangles=triangles};
            result[i].RecalculateBounds();RoofMeshCache.Keep(result[i]);
        }
        return meshes=result;
    }

    private static void Postfix(Vehicle __instance)
    {
        var id=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(__instance.name_id)?__instance.gameObject.name:__instance.name_id);
        if(id is not ("IS2" or "IS21944" or "IS21944DSHK"))return;
        if(GroundArmorGeometry.HasApplied(__instance))return;
        var added=new List<MeshCollider>();
        try
        {
            var turret=__instance.transform.Find("MainTurret/AxisY/ER2_IS2_Turret");
            var part=turret?.GetComponent<VehicleDamagablePart>();
            var stock=turret?.GetComponent<MeshCollider>();
            if(part==null || stock==null || stock.sharedMesh==null || stock.sharedMesh.name!="ER2_IS2_Late_Turr_COLL")
                throw new InvalidDataException("Unexpected native IS-2 turret collision");
            if(turret!.GetComponents<MeshCollider>().Any(c=>c.sharedMesh!=null && c.sharedMesh.name.StartsWith(Prefix,StringComparison.Ordinal)))return;
            // The raycast resolves the original turret damage component on this exact object.
            foreach(var mesh in Load())
            {
                added.Add(RoofMeshCache.AddCollision(turret.gameObject,mesh,stock.sharedMaterial));
            }
            Compatibility.Report("IS2Cupola",id,"APPLIED","12 wall sectors; native turret armor="+part.armorThickness+"mm");
        }
        catch(Exception e)
        {
            foreach(var c in added){c.enabled=false;UnityEngine.Object.Destroy(c);}
            Compatibility.Error("IS2Cupola",id,e);
        }
    }
}
