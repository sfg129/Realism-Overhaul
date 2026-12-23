using HarmonyLib;
using System.Reflection;
using AiAccuracyMode = SoldierAI.AiAccuracyMode;

namespace ERRFO;

[HarmonyPatch(typeof(TurretAI),nameof(TurretAI.FindBestTarget))]
internal static class GroundCombatTargetRefresh
{
    private static void Postfix(TurretAI __instance)=>GroundCombatAI.TargetRefreshed(__instance);
    private static Exception? Finalizer(TurretAI __instance,Exception? __exception)
    {if(__exception!=null)GroundCombatAI.TargetRefreshed(__instance,true);return __exception;}
}

[HarmonyPatch(typeof(AIVehicle),nameof(AIVehicle.MovableVehicleRoutine))]
internal static class GroundCombatDrivePatch
{
    private static bool Prefix(AIVehicle __instance)
    {
        try
        {
            var vehicle=__instance.veh;
            var state=GroundMotion.FindVehicle(vehicle);
            if(state!=null)
            {
                // Share only this managed decision. Native driving/seat changes below
                // start a fresh scope, even when they happen in the same frame.
                using var queries=GroundDriver.Query(state);
                if(!GroundDamagedAim.BeforeDrive(__instance,state))return false;
                return GroundCombatAI.Run(__instance,vehicle,state);
            }
            return GroundCombatAI.Run(__instance,vehicle,state);
        }
        catch(Exception e){Compatibility.Error("GroundCombatAI","drive state query;native AI retained",e);return true;}
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundCombatVehicleDestroyPatch
{
    private static void Prefix(Vehicle __instance)
    {GroundCombatAI.ForgetVehicle(__instance.Pointer);GroundCombatAccuracy.Forget(__instance.Pointer);}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.FixedUpdate))]
internal static class GroundCombatMotionPatch
{private static void Postfix(Vehicle __instance)=>GroundCombatAccuracy.Observe(__instance);}

[HarmonyPatch]
internal static class GroundCombatUnstuckPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach(var name in new[]{nameof(AIVehicle.TryUnstuck),nameof(AIVehicle.VehicleStuckCheck),nameof(AIVehicle.TankStuckCheck),nameof(AIVehicle.ExecuteUnstuckTeleport)})
            yield return AccessTools.DeclaredMethod(typeof(AIVehicle),name);
    }
    private static bool Prefix(AIVehicle __instance)
    {
        if(!GroundCombatAI.Holding(__instance))return true;
        __instance.placingInUnstuck=false;
        return false;
    }
}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Shoot))]
internal static class GroundCombatShotPatch
{
    // Clear an outer scope even for an unrelated/nested shot. Restore on exceptions too.
    [HarmonyPriority(Priority.First), HarmonyBefore(P51Volley.Owner)]
    private static void Prefix(TurretGun __instance,bool __2,TurretWeapon __3,out GroundCombatAccuracy.ShotScope __state)
    {
        __state = GroundCombatAccuracy.Current;
        GroundCombatAccuracy.Current = __2 ? default : new() { Gun = __instance, Weapon = __3 };
    }
    private static void Postfix(bool __runOriginal)
    { if (__runOriginal) GroundCombatAccuracy.EndShot(); }

    private static Exception? Finalizer(GroundCombatAccuracy.ShotScope __state, Exception? __exception)
    {
        GroundCombatAccuracy.Current = __state;
        return __exception;
    }
}

[HarmonyPatch(typeof(SoldierAI),nameof(SoldierAI.ProcessAiAccuracy))]
internal static class GroundCombatAccuracyPatch
{
    private static void Postfix(Soldier __0,AiAccuracyMode __1,ref float __result)
    {GroundCombatAccuracy.Apply(__0,__1,ref __result);RoofFireControl.Accuracy(__0,__1,ref __result);MachineGunAirAccuracy.Accuracy(__0,__1,ref __result);}
}
