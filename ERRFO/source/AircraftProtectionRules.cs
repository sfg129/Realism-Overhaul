using System.Numerics;

namespace ERRFO;

// Aircraft-local volumes are cached when the unit spawns. Cabin classification
// deliberately does not reference a Soldier, its body collider or life state.
internal readonly record struct AircraftCriticalVolume(Vector3 Center,Vector3 Half)
{
    internal bool Contains(Vector3 point)
    {
        var d=Vector3.Abs(point-Center);
        return d.X<=Half.X && d.Y<=Half.Y && d.Z<=Half.Z;
    }
    internal bool Intersect(Vector3 origin,Vector3 direction)
        => AircraftProtectionMath.Box(origin,direction,Center,Half,out _,out float exit) && exit>=.005f;
}
internal static class AircraftProtectionRules
{
    // A generic pilot compartment, wider/longer than the crew damage hitbox.
    // This is a gameplay volume fitted to the native driver seat, not armor.
    internal static AircraftCriticalVolume PilotCompartment(Vector3 seat)
        => new(seat+new Vector3(0,.35f,0),new(.50f,.70f,.70f));
    internal static bool Important(int part) => part==0 || part==2; // native engine/fuel enums
    internal static bool WingCenter(Vector3 size) => size.X>3f && size.Y<.8f;
    internal static float ProjectileScale(float caliber,bool antiTank)
        => antiTank ? .5f : caliber>30 ? 1f : caliber>=20 ? .75f : caliber>=10 ? .5f : .25f;
    internal static float NonCriticalScale(float caliber,bool antiTank)
        => caliber>30 ? .75f : antiTank || caliber>=20 ? .5f : caliber>=10 ? .4f : .15f;
    internal static float HullScale(Vector3 origin,Vector3 direction,IEnumerable<AircraftCriticalVolume> critical,float nonCritical=.2f)
        => critical.Any(v=>v.Intersect(origin,direction))?1f:nonCritical;
    internal static float DirectHullScale(Vector3 point,IEnumerable<AircraftCriticalVolume> critical,float nonCritical)
        => critical.Any(v=>v.Contains(point))?1f:nonCritical;
    internal static bool NativeCanopy(string name,Vector3 rootCenter,Vector3 localSize,IEnumerable<AircraftCriticalVolume> cockpits)
    {
        // Several families put the same upper-cockpit primitive directly on
        // the plane root instead of an "aroundArmor" child. The structural
        // owner was already checked by the caller; use its seat-relative
        // geometry rather than a family-specific GameObject name.
        if(localSize.X>1f || localSize.Y>1.25f || localSize.Z>8f)return false;
        foreach(var cockpit in cockpits)
        {
            var delta=rootCenter-cockpit.Center;
            // Long bomber/twin-engine glazing envelopes can contain both
            // the pilot and rear stations; containment is more useful than
            // distance to that envelope's centre. Rear stations still never
            // become critical volumes in their own right.
            if(MathF.Abs(delta.X)<.65f && delta.Y>-.1f && delta.Y<1f
                && MathF.Abs(delta.Z)<localSize.Z*.5f+.2f)return true;
        }
        return false;
    }
}
