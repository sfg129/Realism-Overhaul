using HarmonyLib;
using System.Reflection;
namespace ERRFO;

// Health snapshots never cross a native damage/repair operation, including
// partial repair and nested callbacks within the same physics/AI calculation.
[HarmonyPatch]
internal static class GroundVitalMutation
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach(var pair in new[]{
            (typeof(MovableVehicle),nameof(MovableVehicle.DamageEngine)),
            (typeof(MovableVehicle),nameof(MovableVehicle.DamageFuelTank)),
            (typeof(MovableVehicle),nameof(MovableVehicle.DamageHull)),
            (typeof(MovableVehicle),nameof(MovableVehicle.SetDamageFor)),
            (typeof(MovableVehicle),nameof(MovableVehicle.RepairPart)),
            (typeof(MovableVehicle),nameof(MovableVehicle.OnDisableVehicle)),
            (typeof(MovableVehicle),nameof(MovableVehicle.OnRepaired)),
            (typeof(Vehicle),nameof(Vehicle.DamageHull)),
            (typeof(Vehicle),nameof(Vehicle.SetDamage)),
            (typeof(Vehicle),nameof(Vehicle.Repair)),
            (typeof(Vehicle),nameof(Vehicle.OnDisableVehicle)),
            (typeof(Vehicle),nameof(Vehicle.OnRepaired))})
            yield return AccessTools.DeclaredMethod(pair.Item1,pair.Item2)??throw new MissingMethodException(pair.Item1.Name,pair.Item2);
    }
    private static void Prefix(Vehicle __instance,out GroundMotion.State? __state)
    {__state=GroundMotion.FindVehicle(__instance);if(__state!=null)GroundDriver.Invalidate(__state);}
    private static Exception? Finalizer(GroundMotion.State? __state,Exception? __exception)
    {if(__state!=null)GroundDriver.Invalidate(__state);return __exception;}
}
