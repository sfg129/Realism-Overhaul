using HarmonyLib;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class MaximQuadSupply
{
    internal const string Weapon = "TWD_maxim_belt_multi";
    internal const int Capacity = 2000,Belts = 8;
    private static readonly Dictionary<IntPtr, (TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner, Il2CppReferenceArray<Transform> ReloadPositions)> copies = new();
    internal static int Reserve(string unit) => GroundWeaponPolicy.Normalize(unit) == "ZISTRUCKAA" ? 6000 : 12000;
    internal static void Prepare(TurretWeapon weapon, string unit, Vehicle? owner)
    {
        if (weapon.data?.name != Weapon || GroundWeaponPolicy.Normalize(unit) is not ("MAXIMMGAA" or "ZISTRUCKAA")) return;
        bool first = !copies.TryGetValue(weapon.Pointer, out var row);
        if (first && owner == null) return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        if (source == null || source.Length != 1 || source[0].bullet_id != "maxim_belt" || (first && weapon.firePosMulti?.Length != 4))
            throw new InvalidOperationException("Quad Maxim supply baseline differs");
        if (first)
        {
            var data = UnityEngine.Object.Instantiate(weapon.data); data.name = weapon.data.name;
            row = (weapon, weapon.data, data, owner!.Pointer,
                new Il2CppReferenceArray<Transform>(Enumerable.Range(0, Belts).Select(i => weapon.firePosMulti![i / 2]).ToArray()));
            copies.Add(weapon.Pointer, row);
        }
        int target = Reserve(unit) + (weapon.loadedAmmoCount <= 0 ? Capacity : 0);
        if (weapon.data.Pointer != row.Copy.Pointer || source[0].start_ammo_count != target)
        {
            var old = source[0];
            row.Copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
                bullet_id = old.bullet_id, start_ammo_count = target,
                totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = old.usedBulletData_cache } });
            row.Copy.roundPerMinute = 600; weapon.data = row.Copy; weapon.ammos = row.Copy.ammos;
        }
        weapon.maxAmmoCount = Capacity; weapon.roundPerMinute = 600;
    }
    internal static Il2CppReferenceArray<Transform>? BeginReload(TurretWeapon weapon)
    {
        if (!copies.TryGetValue(weapon.Pointer, out var row)) return null;
        // Native Reload takes ONE supply unit per firePosMulti entry, rather
        // than dividing maxAmmoCount by magazine capacity. Eight temporary
        // supply slots charge eight real 250-round belts; firing retains four.
        var original = weapon.firePosMulti; weapon.firePosMulti = row.ReloadPositions; return original;
    }
    internal static void EndReload(TurretWeapon weapon, Il2CppReferenceArray<Transform>? original)
    { if (original != null) { weapon.firePosMulti = original; weapon.maxAmmoCount = Capacity; } }
    internal static void Forget(IntPtr owner)
    { foreach (var key in copies.Where(r => r.Value.Owner == owner).Select(r => r.Key).ToArray()) Remove(key); }
    private static void Remove(IntPtr key)
    {
        if (!copies.Remove(key, out var row)) return;
        if (row.Weapon != null) { row.Weapon.data = row.Original; row.Weapon.ammos = row.Original.ammos; }
        if (row.Copy != null) UnityEngine.Object.Destroy(row.Copy);
    }
    internal static void Clear() { foreach (var key in copies.Keys.ToArray()) Remove(key); }
}

[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.Reload))]
internal static class MaximQuadReload
{
    private static void Prefix(TurretWeapon __instance, out Il2CppReferenceArray<Transform>? __state)
        => __state = MaximQuadSupply.BeginReload(__instance);
    private static Exception? Finalizer(TurretWeapon __instance, Il2CppReferenceArray<Transform>? __state, Exception? __exception)
    { MaximQuadSupply.EndReload(__instance, __state); return __exception; }
}
