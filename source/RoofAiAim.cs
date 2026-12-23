using UnityEngine;
namespace ERRFO;

// Preview native yaw/pitch without moving the weapon or its operator. The
// current muzzle is deliberately not the aiming origin: it may face the hull.
internal static class RoofAiAim
{
    internal static void Angles(Turret gun,Vector3 point,out float yaw,out float pitch)
    {
        var bearing=gun.yAxis.transform;
        var d=bearing.parent.InverseTransformPoint(point)-bearing.localPosition;
        yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
        var relative=Quaternion.Inverse(Quaternion.Euler(0,yaw,0))*d
            -bearing.InverseTransformPoint(gun.xAxis.transform.position);
        pitch=-Mathf.Atan2(relative.y,Mathf.Sqrt(relative.x*relative.x+relative.z*relative.z))*Mathf.Rad2Deg;
    }
    internal static Vector3 Origin(Turret gun,Vector3 point)
    {
        Angles(gun,point,out float yaw,out float pitch);
        var bearing=gun.yAxis.transform;var barrel=gun.xAxis.transform;
        var offset=bearing.InverseTransformPoint(barrel.position);
        var muzzle=barrel.InverseTransformPoint(gun.GetFirePos());
        return bearing.parent.TransformPoint(bearing.localPosition+
            Quaternion.Euler(0,yaw,0)*(offset+Quaternion.Euler(pitch,0,0)*muzzle));
    }
}
