using UnityEngine;

namespace ERRFO;

internal sealed class AircraftHitFeedback
{
    private readonly VehiclePlane plane;
    private readonly Soldier? shooter;
    private readonly Vector3 point;
    private readonly bool wasActive;
    private readonly HashSet<VehicleInternalPart> parts=new();
    private int crewKilled;
    private readonly short engineBefore,fuelBefore;
    internal AircraftHitFeedback(VehiclePlane plane,Soldier? shooter,Vector3 point)
    {this.plane=plane;this.shooter=shooter;this.point=point;wasActive=plane.IsActive();engineBefore=plane.engineLife;fuelBefore=plane.fueltankLife;}
    internal void Part(VehicleInternalPart part)=>parts.Add(part);
    internal void Crew(Soldier target,int before)
    {
        if((int)target.life_total>=before)return;
        if(!target.IsAlive)crewKilled++;
        if(shooter!=null)
            // Il2Cpp Nullable<T> is a managed wrapper: default is a null object,
            // not the native empty nullable value. Supply the known hit point.
            try{DamageFeedback.OnSoldierHit(shooter,target,new Il2CppSystem.Nullable<Vector3>(point));}
            catch(Exception e){AircraftProtection.Warn(e);}
    }
    internal static VehicleInternalPart[] DisplayParts(IEnumerable<VehicleInternalPart> parts)
    {
        var unique=parts.Distinct().ToArray();bool detailed=unique.Any(p=>p!=VehicleInternalPart.hull);
        return unique.Where(p=>!detailed||p!=VehicleInternalPart.hull).OrderBy(p=>(int)p).ToArray();
    }
    internal void Emit()
    {
        // Snapshot the real health pools as well as explicitly reported hits:
        // native DamageHull/detachment can also damage internals indirectly.
        if((short)plane.engineLife<engineBefore)parts.Add(VehicleInternalPart.engine);
        if((short)plane.fueltankLife<fuelBefore)parts.Add(VehicleInternalPart.fuelTank);
        if(shooter==null || (parts.Count==0 && crewKilled==0))return;
        try
        {
            var native=new Il2CppSystem.Collections.Generic.List<VehicleInternalPart>();
            // The HUD throttles/replaces lines for a single target. Do not submit
            // generic hull text alongside actual engine/fuel damage.
            foreach(var part in DisplayParts(parts))native.Add(part);
            // Restore the original HUD/credit/destruction feedback path once per
            // aircraft damage event, without invoking vanilla damage a second time.
            DamageFeedback.OnVehicleHit(shooter,plane,native,crewKilled,point,wasActive);
        }
        catch(Exception e){AircraftProtection.Warn(e);}
    }
}
