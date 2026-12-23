using UnityEngine;

namespace ERRFO;

// Gate automatic orders only. Once issued, the native repair task owns the soldier.
internal static class GroundRepairAI
{
    internal sealed class SafetyState
    {
        internal float Shell=float.NegativeInfinity,Death=float.NegativeInfinity;
    }
    [ThreadStatic] internal static GroundMotion.State? AiContext;
    internal static bool Ready { get; private set; }
    internal static void Initialize()
    {
        foreach(var name in new[]{nameof(GroundRepairOrderPatch),nameof(GroundRepairAiUpdate),
            nameof(GroundRepairHit),nameof(GroundRepairCrewDeath)})
            if(!Compatibility.HasHook(name))throw new MissingMethodException(name);
        Ready=true;
        Compatibility.Report("GroundRepairAI","startup","APPLIED",
            "automatic order gate only: suppression<30, >=20mm hit cooldown12s, crew-death cooldown24s; player orders and native repair execution unchanged");
    }
    internal static void Shutdown(){Ready=false;AiContext=null;}
    internal static bool Safe(GroundMotion.State motion)
    {
        float suppression=0;
        if(motion.Vehicle.seats!=null)foreach(var seat in motion.Vehicle.seats)
        {
            var unit=seat?.unitSet;
            if(unit!=null&&unit.IsAlive)suppression=Math.Max(suppression,unit.GetSuppressionValue());
        }
        var state=motion.RepairSafety;float now=Time.time;
        return GroundRepairPolicy.Safe(suppression,now-state.Shell,now-state.Death);
    }
    internal static bool BeforeOrder(Vehicle vehicle)
    {
        var motion=AiContext;
        return !Ready||motion==null||vehicle==null||motion.Vehicle.Pointer!=vehicle.Pointer||Safe(motion);
    }
    internal static void BeginAi(AIVehicle ai)
    { if(Ready)AiContext=GroundMotion.FindVehicle(ai.veh); }
    internal static void ShellHit(VehicleDamagablePart part,BulletData bullet)
    {
        if(!Ready||bullet==null||!GroundRepairPolicy.LargeShell(bullet.caliber))return;
        var motion=GroundMotion.FindVehicle(part.rootVeh);
        if(motion!=null)motion.RepairSafety.Shell=Time.time;
    }
    internal static void CrewDeath(Soldier unit)
    {
        if(!Ready||unit==null||!unit.IsAlive)return;
        var vehicle=unit.GetCurrentVehicle();var squad=unit.joinedSquad;
        if(vehicle==null&&squad?.IsVehicleCrew!=true)return;
        // Rare death event also accounts for the same crew outside the vehicle.
        foreach(var motion in GroundMotion.Registered)
        {
            bool belongs=vehicle?.Pointer==motion.Vehicle.Pointer;
            if(!belongs&&squad?.IsVehicleCrew==true&&motion.Vehicle.seats!=null)
                foreach(var seat in motion.Vehicle.seats)
                    if(seat?.unitSet?.joinedSquad?.Pointer==squad.Pointer){belongs=true;break;}
            if(belongs)motion.RepairSafety.Death=Time.time;
        }
    }
}
