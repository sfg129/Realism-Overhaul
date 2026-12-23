using UnityEngine;
using Corvostudio.SuperDayNightCycle;
namespace ERRFO;

internal static class RoofAiVisibility
{
    internal static float Range(Turret gun,Spottable target,bool extendedAir)
    {
        float range=target.CamoDistance();
        if(extendedAir&&target.TryCast<VehiclePlane>()!=null)
        {
            range=RoofAiPolicy.ExtendedAirRange;
        }
        return RoofAiPolicy.VisionRange(range,gun.GetNightVision(),DayNightCycle.FogVisionLimit);
    }
    internal static bool From(Turret gun,Spottable target,Vector3 origin,Vector3 point,bool extendedAir=true)
    {
        float range=Range(gun,target,extendedAir);
        var delta=point-origin;float distance=delta.magnitude;
        if(!float.IsFinite(range)||range<=0||distance<.01f||distance>range)
        {return false;}
        // Preserve the single native ray and its short-circuit owner check.
        bool found=Physics.Raycast(origin,delta/distance,out var hit,range,ResourcesManager.visionMask);
        bool visible=found&&Creature.GetConnectedSpottable(hit.transform)?.Pointer==target.Pointer;
return visible;
    }
}
