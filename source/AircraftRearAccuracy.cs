using Mode = SoldierAI.AiAccuracyMode;

namespace ERRFO;

internal static class AircraftRearAccuracy
{
    private const float ReductionMultiplier = 1.5f;
    // TurretGun.Shoot selects a mode for the actual shot even on mixed mounts.
    // Defensive machine guns retain their existing per-aircraft tuning.
    internal static float Scale(float original,Mode mode,float setting,bool g3m)
        => RoofFirePolicy.ScaleBasis(original,GroundCombatAccuracy.MountedBase(mode,setting),
            g3m?.85f:.3f,ReductionMultiplier);

    internal static bool Apply(TurretGun gun,Mode mode,float difficulty,ref float result)
    {
        if(mode is not (Mode.mg or Mode.cannon or Mode.spa) || !float.IsFinite(difficulty))return false;
        var plane=gun.GetRootVehicle() is {} rv ? NativeVehicleViews.As<VehiclePlane>(rv) : null;
        if(plane==null)return false;
        if(plane.GetPilotTurret()?.Pointer==gun.Pointer)
            result=AircraftPursuitPolicy.PilotError(result,GroundCombatAccuracy.MountedBase(mode,difficulty),
                AircraftGroundAttack.AirEngaged(plane.Pointer,gun.Pointer));
        else if(mode==Mode.mg)
            result=Scale(result,mode,difficulty,AircraftVolleyPolicy.CanonicalPlane(plane.name_id)=="G3M");
        else return false;
        // Handled: do not also apply the general MG-vs-air 50% reduction.
        return true;
    }
}
