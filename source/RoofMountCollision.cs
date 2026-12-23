using System.IO.Compression;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal static class RoofMountCollision
{
    private static readonly Dictionary<string,Mesh[]> groups=new();
    private static Mesh[] Shapes(string key)
    {
        if(groups.TryGetValue(key,out var shapes) && shapes.All(m=>m!=null))return shapes;
        using var reader=RoofMeshCache.Open("ERRFO.RoofMountCollision");
        int groupsInFile=reader.ReadInt32();
        for(int g=0;g<groupsInFile;g++)
        {
            string name=reader.ReadString();
            int count=reader.ReadInt32();
            var result=name==key?new Mesh[count]:null;
            for(int i=0;i<count;i++)
            {
                int nv=reader.ReadInt32(),ni=reader.ReadInt32();
                if(nv is <4 or >255 || ni is <12 or >765)throw new InvalidDataException("Invalid mount geometry: "+name);
                if(result==null){reader.ReadBytes(12*nv+4*ni);continue;}
                var vertices=new Vector3[nv];var faces=new int[ni];
                for(int j=0;j<nv;j++)vertices[j]=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                for(int j=0;j<ni;j++)faces[j]=reader.ReadInt32();
                result[i]=new Mesh{name="ERRFO "+name+" "+i,vertices=vertices,triangles=faces};
                result[i].RecalculateBounds();RoofMeshCache.Keep(result[i]);
            }
            if(result!=null)return groups[key]=result;
        }
        throw new InvalidDataException("Unknown roof mount: "+key);
    }
    internal static void Warm(string key)
    {foreach(var mesh in Shapes(key))RoofMeshCache.Bake(mesh);}
    private static void Attach(GameObject target,string key)
    {
        var shapes=Shapes(key);
        if(target.GetComponents<MeshCollider>().Any(c=>c.sharedMesh==shapes[0]))return;
        var added=new List<MeshCollider>(shapes.Length);
        try
        {
            var stock=target.GetComponent<Collider>();
            // The observation cupola now has its own bounded, thickness-aware
            // parts. T23Loader retains only the twelve loader-hatch rim pieces.
            foreach(var shape in key=="T23Loader"?shapes.Take(12):shapes)
            {
                added.Add(RoofMeshCache.AddCollision(target,shape,stock?.sharedMaterial));
            }
        }
        catch{foreach(var c in added){c.enabled=false;Object.Destroy(c);}throw;}
    }
    private static void Bracket(Vehicle v,Transform? frame,string key,int thickness)
    {
        if(frame==null)return;
        if(RoofGunSurfaces.Mount(v,frame)||frame.Find("ERRFO "+key)!=null)return;
        var support=M4SplitHatch.Child("ERRFO "+key,frame);support.SetActive(false);
        try
        {
            GroundGearProxies.IsolateNewQuery(support,v);
            Attach(support,key);RoofGunArmor.Armor(v,support,thickness,true);
            support.SetActive(true);
        }
        catch{Object.Destroy(support);throw;}
    }
    internal static void Sherman(Vehicle v,Transform turret,M4HatchLayout layout,Transform bearing,Transform pitch)
    {
        bool rebuilt=GroundArmorGeometry.SurfaceApplied(v);
        try
        {
            if(turret.GetComponent<VehicleDamagablePart>()==null || turret.GetComponent<MeshCollider>()==null)
                throw new InvalidDataException("Missing native turret armor");
            // Never re-add the old convex cupola after its exact surface
            // queries have already retired the original turret collision.
            if(!rebuilt)Attach(turret.gameObject,layout.Resource);
        }
        catch(Exception e){Compatibility.Error("Sherman cupola",v.name_id,e);}
        try
        {
            // The reconstructed hatch installs the actual Scott ring and
            // separates its armored rim from the exterior gun support.
            if(!rebuilt)Bracket(v,bearing.Find("mg_seat"),"M2Bearing",25);
            Bracket(v,pitch.Find("mg_pivot"),"M2Fork",25);
        }
        catch(Exception e){Compatibility.Error("M2 roof mount",v.name_id,e);}
    }
    internal static void Soviet(Vehicle v,Transform bearing)
    {
        try{Bracket(v,bearing.Find("DSHK_Mounted_PivotY"),"DShkBracket",12);}
        catch(Exception e){Compatibility.Error("DShK roof mount",v.name_id,e);}
    }
    internal static void LateSherman(Vehicle vehicle) => VehicleRoofDetails.InstallCupola(vehicle);

}
