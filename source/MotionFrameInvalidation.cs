using HarmonyLib;
using UnityEngine;
namespace ERRFO;

[HarmonyPatch(typeof(CamouflageManager),nameof(CamouflageManager.ApplyCamoTextureToRenderers))]
internal static class MotionFrameCamoInvalidation
{
    private static void Postfix(CamouflageManager __instance)
    {if(__instance.GetComponentInParent<Vehicle>() is {} v)VehicleMotionFrames.Invalidate(v);}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.LoosePartsFXImmediate))]
internal static class MotionFrameDetachInvalidation
{
    private static void Postfix(Vehicle __instance)=>VehicleMotionFrames.Invalidate(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class MotionFrameStartupInvalidation
{
    [HarmonyPriority(Priority.Last-1000)]
    private static void Postfix(Vehicle __instance)=>VehicleMotionFrames.Invalidate(__instance);
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class MotionFrameWeaponInvalidation
{
    [HarmonyPriority(Priority.Last-1000)]
    private static void Postfix(TurretGun __instance)
    {if(__instance.GetComponentInParent<Vehicle>() is {} v)VehicleMotionFrames.Invalidate(v);}
}
