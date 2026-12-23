using HarmonyLib;

namespace ERRFO;

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class DebrisPreparationSpawn
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    {try{MountedMachineGunCases.QueuePreparation(__instance);}catch(Exception e){Compatibility.Error("DebrisPreparation","vehicle spawn",e);}}
}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class DebrisPreparationGun
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretGun __instance)
    {try{MountedMachineGunCases.QueuePreparation(__instance.rootVehicle??__instance.GetRootVehicle());}catch(Exception e){Compatibility.Error("DebrisPreparation","gun spawn",e);}}
}
