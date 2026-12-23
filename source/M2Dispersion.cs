using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class M2Dispersion
{
    internal static readonly Dictionary<IntPtr,IntPtr> Owners=new();
    internal static void Prepare(TurretGun gun)
    {
        if(gun.GetComponentInParent<VehiclePlane>()!=null)return;
        var vehicle=gun.GetComponentInParent<Vehicle>();
        if(vehicle==null || vehicle.TryCast<VehiclePlane>()!=null || gun.weapons==null)return;
        foreach(var weapon in gun.weapons)
        {
            if(weapon?.data==null || !M2DispersionPolicy.ShouldReplace(weapon.data.name,weapon.dispersionAngle))continue;
            Owners[weapon.Pointer]=vehicle.Pointer;Apply(weapon);
        }
    }
    internal static void Forget(IntPtr vehicle)
    {foreach(var key in Owners.Where(x=>x.Value==vehicle).Select(x=>x.Key).ToArray())Owners.Remove(key);}
    internal static void Apply(TurretWeapon? weapon)
    {
        if (weapon == null || weapon.data == null || !Owners.ContainsKey(weapon.Pointer)) return;
        if (M2DispersionPolicy.ShouldReplace(weapon.data.name, weapon.dispersionAngle))
            weapon.dispersionAngle = M2DispersionPolicy.Target;
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Awake))]
internal static class GroundHmgSpreadAwake
{
    [HarmonyPriority(Priority.Last)] private static void Postfix(TurretGun __instance)
    {try{M2Dispersion.Prepare(__instance);}catch(Exception e){State.Error(e);}}
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class GroundHmgSpreadStart
{
    [HarmonyPriority(Priority.Last)] private static void Postfix(TurretGun __instance)
    {try{M2Dispersion.Prepare(__instance);}catch(Exception e){State.Error(e);}}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundHmgSpreadForget
{private static void Prefix(Vehicle __instance)=>M2Dispersion.Forget(__instance.Pointer);}

[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.ApplyData))]
internal static class M2DataPatch
{
    private static void Postfix(TurretWeapon __instance)
    {
        try { M2Dispersion.Apply(__instance); }
        catch (Exception e) { State.Error(e); }
    }
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Shoot))]
internal static class M2ShotPatch
{
    private static void Prefix(TurretGun __instance, TurretWeapon __3)
    {
        try { M2Dispersion.Apply(__3 ?? __instance.selectedWeapon); }
        catch (Exception e) { State.Error(e); }
    }
}


