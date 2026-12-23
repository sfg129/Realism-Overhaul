using UnityEngine;

namespace ERRFO;

internal static class RoofGunnerGaze
{
    internal static void Apply(Animator avatar, Transform? direction, float weight=1, float maximum=35)
    {
        if(direction==null)return;
        ApplyTarget(avatar,direction.forward,false,weight,maximum);
    }
    internal static void ApplyDirection(Animator avatar,Vector3 direction)
        =>ApplyTarget(avatar,direction,false,1,RoofGunnerGazeMath.UpLimit);
    internal static void ApplyPoint(Animator avatar,Vector3 point,float weight,float maximum=35)
        =>ApplyTarget(avatar,point,true,weight,maximum);
    private static void ApplyTarget(Animator avatar,Vector3 target,bool point,float weight,float maximum)
    {
        weight=float.IsFinite(weight)?Mathf.Clamp01(weight):0;
        if(weight<=0){avatar.SetLookAtWeight(0);return;}
        var body=avatar.bodyRotation;
        var origin=avatar.bodyPosition+body*Vector3.up*.65f;
        var direction=point?target-origin:target;
        var local=Quaternion.Inverse(body)*direction;
        var safe=RoofGunnerGazeMath.Constrain(new(local.x,local.y,local.z),maximum);
        var aim=body*new Vector3(safe.X,safe.Y,safe.Z);
        avatar.SetLookAtWeight(.94f*weight,0,1,.2f,.65f);
        avatar.SetLookAtPosition(origin+aim*10);
    }
}
