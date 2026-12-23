using HarmonyLib;

namespace ERRFO;

[HarmonyPatch(typeof(AIVehicle),nameof(AIVehicle.Update))]
internal static class GroundRepairAiUpdate
{
    private static void Prefix(AIVehicle __instance,out GroundMotion.State? __state)
    {
        __state=GroundRepairAI.AiContext;GroundRepairAI.AiContext=null;
        try{GroundRepairAI.BeginAi(__instance);}
        catch(Exception e){GroundRepairAI.AiContext=null;Compatibility.Error("GroundRepairAI","vehicle decision",e);}
    }
    private static Exception? Finalizer(GroundMotion.State? __state,Exception? __exception)
    {GroundRepairAI.AiContext=__state;return __exception;}
}

[HarmonyPatch(typeof(Squad),nameof(Squad.OrderRepairVehicle))]
internal static class GroundRepairOrderPatch
{
    private static bool Prefix(Vehicle __0)
    {try{return GroundRepairAI.BeforeOrder(__0);}catch(Exception e){Compatibility.Error("GroundRepairAI","order gate",e);return true;}}
}

[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryPenetrateArmor))]
internal static class GroundRepairHit
{
    private static void Prefix(VehicleDamagablePart __instance,BulletData __0)
    {try{GroundRepairAI.ShellHit(__instance,__0);}catch(Exception e){Compatibility.Error("GroundRepairAI","hit clock",e);}}
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.Kill))]
internal static class GroundRepairCrewDeath
{
    private static void Prefix(Soldier __instance)
    {try{GroundRepairAI.CrewDeath(__instance);}catch(Exception e){Compatibility.Error("GroundRepairAI","crew casualty clock",e);}}
}

