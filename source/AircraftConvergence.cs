using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// Native Start applies vertical harmonization as well as yaw, sometimes to a
// stale subset of the actual firing points. Finish on the live pilot slots.
[HarmonyPatch(typeof(MGConvergence), nameof(MGConvergence.Start))]
internal static class AircraftConvergence
{
    private static void Prefix(MGConvergence __instance)
    {
        try
        {
            // Ki-30's second entry is null. Start calls LookAt on every entry.
            var points=__instance.MGs;
            if(points==null || points.Length!=2 || points[0]==null || points[1]!=null)return;
            var plane=__instance.GetComponentInParent<VehiclePlane>();
            if(plane!=null && (AircraftVolleyPolicy.CanonicalPlane(plane.gameObject.name)=="Ki30"
                || AircraftVolleyPolicy.CanonicalPlane(plane.name_id)=="Ki30"))
                __instance.MGs=new Il2CppReferenceArray<Transform>(new[]{points[0]});
        }
        catch(Exception e){Compatibility.Error(nameof(AircraftConvergence),"Ki30",e);}
    }

    private static void Postfix(MGConvergence __instance)
    {
        try
        {
            // Beaufighter has separate components on children of the same gun.
            var gun=__instance.GetComponentInParent<TurretGun>();
            if(gun!=null)Align(gun);
        }
        catch(Exception e){Compatibility.Error(nameof(AircraftConvergence),"Start",e);}
    }

    internal static float Heading(float x,float z,float meanZ,bool rocket)
        => MathF.Atan2(-x,(rocket?800f:400f)+meanZ-z)*(180f/MathF.PI);

    internal static void Align(TurretGun gun)
    {
        try
        {
            var plane=gun.GetComponentInParent<VehiclePlane>();
            if(plane==null || plane.GetPilotTurret()?.Pointer!=gun.Pointer || gun.weapons==null)return;
            if(!AircraftSpawnHeight.CombatAircraft(plane.gameObject.name)
                && !AircraftSpawnHeight.CombatAircraft(plane.name_id))return;

            var body=plane.transform;
            var origin=body.position;
            var inverse=Quaternion.Inverse(body.rotation);
            var up=body.up;
            var points=new List<(Transform Muzzle,Vector3 Local,bool Rocket)>();
            var used=new HashSet<IntPtr>();
            float gunZ=0,rocketZ=0;
            int guns=0,rockets=0;
            void Add(Transform muzzle,bool rocket)
            {
                if(muzzle==null || !used.Add(muzzle.Pointer))return;
                var local=inverse*(muzzle.position-origin);
                points.Add((muzzle,local,rocket));
                if(rocket){rocketZ+=local.z;rockets++;}
                else{gunZ+=local.z;guns++;}
            }
            foreach(var weapon in gun.weapons)
            {
                if(weapon?.data==null)continue;
                bool rocket=AircraftRocketPolicy.Launcher(weapon.data.name);
                if(weapon.firePosMulti is {Length:>0} multi)
                {
                    foreach(var muzzle in multi)Add(muzzle,rocket);
                }
                else Add(weapon.firePos,rocket);
            }
            // One centreline intersection per family, even for staggered barrels.
            // Rotate about aircraft up only. Preserve pitch, roll and muzzle position.
            foreach(var (muzzle,local,rocket) in points)
            {
                float yaw=Heading(local.x,local.z,rocket?rocketZ/rockets:gunZ/guns,rocket);
                var dir=inverse*muzzle.forward;
                float delta=yaw-Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg;
                muzzle.rotation=Quaternion.AngleAxis(delta,up)*muzzle.rotation;
            }
        }
        catch(Exception e){Compatibility.Error(nameof(AircraftConvergence),"pilot mounts",e);}
    }
}
