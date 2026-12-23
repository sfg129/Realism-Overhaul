using HarmonyLib;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class NativeAACapacity
{
    private sealed record Supply(IntPtr Owner,int Capacity,Il2CppReferenceArray<Transform> ReloadPositions);
    private static readonly Dictionary<IntPtr, Supply> scopes = new();
    private static readonly Dictionary<IntPtr, IntPtr> rates = new();
    internal static void Prepare(TurretGun gun)
    {
        if (!ItemsDatabase.Loaded) return;
        var vehicle = gun.rootVehicle ?? gun.GetRootVehicle();
        if (vehicle == null) return;
        string name = vehicle.name_id ?? "";
        if (NativeAALoopPolicy.PhysicalBarrels(name)==0) name = vehicle.gameObject.name;
        if (NativeAALoopPolicy.PhysicalBarrels(name)==0) return;
        foreach (var weapon in AmmoCapacity.CollectWeapons(vehicle))
        {
            if (weapon.data == null) continue;
            if (NativeAALoopPolicy.Rate(name, weapon.data.name) != 0)
            {
                if (!rates.ContainsKey(weapon.Pointer)) {}                rates[weapon.Pointer] = vehicle.Pointer;
                Apply(weapon);
            }
            int capacity=NativeAALoopPolicy.Capacity(name,weapon.data.name,weapon.firePosMulti?.Length??0);
            if(capacity==0)continue;
            if (!scopes.ContainsKey(weapon.Pointer))
            {
                var positions=weapon.firePosMulti!;
                var ammo=weapon.ammos??weapon.data.ammos;
                if(ammo==null||ammo.Length!=1||ammo[0].bullet_id!="Browning50Cal_mag100")
                    throw new InvalidDataException("M2 AA native belt identity changed");
                var belt=ItemsDatabase.GetPropPrefabCached("Browning50Cal_mag100")?.GetComponent<Magazine>();
                if(belt==null||belt.capacity!=100)throw new InvalidDataException("M2 AA expected 100-round supply belt");
                if(positions.Any(p=>p==null))throw new InvalidDataException("M2 AA physical muzzle missing");
                int units=NativeAALoopPolicy.SupplyUnits(name,weapon.data.name,positions.Length);
                var reload=new Il2CppReferenceArray<Transform>(Enumerable.Range(0,units).Select(i=>positions[NativeAALoopPolicy.ReloadBarrel(i)]).ToArray());
                scopes.Add(weapon.Pointer,new(vehicle.Pointer,capacity,reload));
            }
            Apply(weapon);
        }
    }
    internal static int InitialUnits(TurretWeapon weapon) => scopes.TryGetValue(weapon.Pointer,out var supply)?supply.ReloadPositions.Length:1;
    internal static void Apply(TurretWeapon weapon)
    {
        RearSupplyItems.ApplyCapacity(weapon);
        if (scopes.TryGetValue(weapon.Pointer,out var supply)) weapon.maxAmmoCount = checked((short)supply.Capacity);
        if (rates.ContainsKey(weapon.Pointer)) weapon.roundPerMinute = MixedAAPolicy.Rpm;
    }
    internal static void Forget(Vehicle vehicle)
    {
        foreach (var key in scopes.Where(x => x.Value.Owner == vehicle.Pointer).Select(x => x.Key).ToArray()) scopes.Remove(key);
        foreach (var key in rates.Where(x => x.Value == vehicle.Pointer).Select(x => x.Key).ToArray()) rates.Remove(key);
    }
    internal static Il2CppReferenceArray<Transform>? BeginReload(TurretWeapon weapon)
    {
        if(!scopes.TryGetValue(weapon.Pointer,out var supply))return null;
        var physical=weapon.firePosMulti;
        weapon.firePosMulti=supply.ReloadPositions;
        weapon.maxAmmoCount=checked((short)supply.Capacity);
        return physical;
    }
    internal static void EndReload(TurretWeapon weapon,Il2CppReferenceArray<Transform>? physical)
    {
        if(physical==null)return;
        weapon.firePosMulti=physical;
        Apply(weapon);
    }
}
[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.AcquireAmmo))]
internal static class NativeAAAcquirePatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(TurretGun __instance)
    {
        try { NativeAACapacity.Prepare(__instance); }
        catch (Exception e) { State.Error(e); }
    }
    private static void Postfix(TurretGun __instance)
    {
        try { NativeAACapacity.Prepare(__instance); }
        catch (Exception e) { State.Error(e); }
    }
}
[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.Reload))]
internal static class NativeAAReloadPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(TurretWeapon __instance,out Il2CppReferenceArray<Transform>? __state)
        =>__state=NativeAACapacity.BeginReload(__instance);
    private static void Postfix(TurretWeapon __instance) => NativeAACapacity.Apply(__instance);
    private static Exception? Finalizer(TurretWeapon __instance,Il2CppReferenceArray<Transform>? __state,Exception? __exception)
    {NativeAACapacity.EndReload(__instance,__state);return __exception;}
}
[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.ApplyData))]
internal static class NativeAADataPatch
{
    private static void Postfix(TurretWeapon __instance) => NativeAACapacity.Apply(__instance);
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class NativeAALifetimePatch
{
    private static void Prefix(Vehicle __instance) => NativeAACapacity.Forget(__instance);
}
