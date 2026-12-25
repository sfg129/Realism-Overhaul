using UnityEngine;
using V=System.Numerics.Vector3;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private static bool AvoidCollision(AIPlane ai,VehiclePlane plane,VehiclePlane target,
        Pursuit p,Vector3 origin,Vector3 forward,Vector3 centre,ref Quaternion rotation)
    {
        static V N(Vector3 v)=>new(v.x,v.y,v.z);
        if((centre-origin).sqrMagnitude>850f*850f){p.Avoid=default;return false;}
        var own=plane.GetRigidbody();
        var other=target.GetRigidbody();
        if(own==null || other==null){p.Avoid=default;return false;}
        var a=own.worldCenterOfMass;
        var b=other.worldCenterOfMass;
        var ownVelocity=own.GetPointVelocity(a);
        var velocity=other.GetPointVelocity(b)-ownVelocity;
        if(!p.Avoid.Guide(target.Pointer,Time.time,N(forward),N(b-a),N(velocity),out var course,ownVelocity.magnitude))return false;

        var direction=new Vector3(course.X,course.Y,course.Z);
        // Keep the escape above the ground even on a low crossing pass.
        if(Time.time>=p.AvoidCheck)
        {
            p.AvoidCheck=Time.time+.2f;
            p.AvoidFloor=Mathf.Max(ResourcesManager.GetTerrainHeght(origin),
                ResourcesManager.GetTerrainHeght(origin+direction*200));
        }
        direction.y=Mathf.Max(direction.y,Mathf.Clamp((p.AvoidFloor+80-origin.y)/180,0,1));
        rotation=ai.RotationTo(origin+direction*500);
        plane.SetMoveDir(new Vector2(0,1));
        return true;
    }
}


