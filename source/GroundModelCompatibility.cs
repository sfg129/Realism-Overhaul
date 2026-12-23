using UnityEngine;

namespace ERRFO;

// The public game's Priest is a different vehicle model, not a seam-vertex
// import of the rebuilt model. Keep its original armor and .30 station.
// Called only at vehicle setup; never scan models or read meshes per frame.
internal static class GroundModelCompatibility
{
    internal static bool LegacyPriestCounts(string root,bool modern,int hull,int mount,int yaw,int barrel,int gun)
        =>root=="M7PRIEST"&&!modern&&hull==22066&&mount==6877&&yaw==4767&&barrel==2770&&gun==5951;

    internal static bool LegacyPriest(Vehicle vehicle)
    {
        if(vehicle==null||GroundWeaponPolicy.Normalize(vehicle.gameObject.name)!="M7PRIEST")return false;
        var root=vehicle.transform;
        if(root.Find("M7_Base")!=null||root.Find("TopMG")!=null)return false;
        int Count(string path,string name)
        {
            var mesh=root.Find(path)?.GetComponent<MeshFilter>()?.sharedMesh;
            return mesh!=null&&mesh.name==name?mesh.vertexCount:-1;
        }
        return LegacyPriestCounts("M7PRIEST",false,Count("MG/body","body"),
            Count("M101A1 105mm/base","base"),Count("M101A1 105mm/AxisY/axisY","axisY_priest"),
            Count("M101A1 105mm/AxisY/pivotX/cannone1","cannone1"),
            Count("MG/30Cal Yaxis/Xaxis/browning_m1919/Browning_m1919/body","body"));
    }
}
