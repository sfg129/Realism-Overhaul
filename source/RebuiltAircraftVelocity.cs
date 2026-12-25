using UnityEngine;
using V=System.Numerics.Vector3;

namespace ERRFO;

internal static partial class RebuiltBallistics
{
    private static bool airWarned;
    private static void WarnAir(Exception error)
    {
        if(airWarned)return;
        airWarned=true;
        Compatibility.Error("RebuiltBallistics","aircraft motion fallback",error);
    }
    private static V Numeric(Vector3 value)=>new(value.x,value.y,value.z);
    private static bool PointVelocity(Vehicle vehicle,Vector3 point,out V velocity)
    {
        velocity=default;
        var body=vehicle.GetRigidbody();
        if(body==null)return false;
        velocity=Numeric(body.GetPointVelocity(point));
        return float.IsFinite(velocity.LengthSquared());
    }

    private static bool TargetVelocity(RaycastHit hit,out V velocity)
    {
        velocity=default;
        var collider=hit.collider;
        // TerrainPhysicsModule can expose a wrapper without a native class
        // pointer. A typed cast here used to abort even hits on moving planes.
        if(collider==null || collider is TerrainCollider)return false;
        // Some armor queries have their own kinematic body. The hit belongs
        // to the moving parent, including a seated crew member's hit box.
        var vehicle=collider.GetComponentInParent<VehicleDamagablePart>()?.rootVeh;
        if(vehicle==null)
        {
            var unit=collider.GetComponentInParent<BodyPart>()?.unit?.TryCast<Soldier>();
            vehicle=unit!=null?AircraftSelfDamage.Occupied(unit):collider.GetComponentInParent<Vehicle>();
        }
        if(vehicle!=null && PointVelocity(vehicle,hit.point,out velocity))return velocity!=V.Zero;
        var body=collider.attachedRigidbody;
        if(body==null)return false;
        velocity=Numeric(body.GetPointVelocity(hit.point));
        return velocity!=V.Zero && float.IsFinite(velocity.LengthSquared());
    }

    private static bool AirLead(VehiclePlane plane,TurretGun gun,TurretWeapon weapon,BulletData round,
        float speed,float distance,Vector3 center,Vector3 prediction,bool pilot,out Vector3 point)
    {
        point=prediction;
        if(!(distance>=1 && speed>0) || round.shellType==ShellType.Rocket || round.IsFire())return false;
        var pivot=pilot?plane.transform.position:gun.LookPos();
        var barrels=P51Volley.ForWeapon(weapon)?.Barrels??weapon.firePosMulti;
        var muzzle=barrels is {Length:>0} && barrels[0] is {} first && first!=null
            ?first.position:weapon.firePos?.position??gun.LookPos();
        // A wing group aims with its mean muzzle, not a permanently selected
        // outboard barrel. Real shots still sample each individual point.
        if(barrels is {Length:>1})
        {
            var total=Vector3.zero;
            int n=0;
            for(int i=0;i<barrels.Length;i++)
            {
                var barrel=barrels[i];
                if(barrel!=null){total+=barrel.position;n++;}
            }
            if(n!=0)muzzle=total/n;
        }
        if(!PointVelocity(plane,muzzle,out var carrier))return false;
        // Keep the native predictor's individual tracking error. Its velocity
        // term is proportional to the supplied time (distance / muzzle speed).
        var tracking=Numeric(prediction-center)*(speed/distance);
        double drag=FindProfile(round)?.Drag??0;
        if(!AirGunMotion.Intercept(Numeric(center-muzzle),tracking,carrier,speed,drag,Gravity(),
                out var direction,out _))return false;
        point=pivot+new Vector3(direction.X,direction.Y,direction.Z)*distance;
        return true;
    }

    internal static bool StrafeLead(AIPlane ai,VehiclePlane plane,Spottable target,Vector3 center,out Vector3 point)
    {
        point=center;
        if(!Enabled)return false;
        try
        {
            var gun=ai.GetPilotGun();
            var weapon=gun?.selectedWeapon;
            var round=weapon?.BulletData;
            if(gun==null || weapon==null || round==null || weapon.loadedAmmoCount<=0)return false;
            float speed=round.ActualSpeed,distance=(center-plane.transform.position).magnitude;
            if(!(speed>0 && distance>=1))return false;
            var predicted=center;
            if(target.TryCast<MovableVehicle>() is {} vehicle && vehicle!=null &&
                PointVelocity(vehicle,center,out var v))
                predicted+=new Vector3(v.X,v.Y,v.Z)*(distance/speed);
            return AirLead(plane,gun,weapon,round,speed,distance,center,predicted,true,out point);
        }
        catch(Exception e){WarnAir(e);return false;}
    }

    // TurretAI subtracts LookPos and sends the result to RotateToward together
    // with a cached elevation correction. The intercept already includes drop.
    internal static void AirElevation(Turret turret,ref float correction)
    {
        if(aim is not {Solved:true} host || host.Gun.Pointer!=turret.Pointer)return;
        host.Solved=false;
        correction=0;
    }
}
