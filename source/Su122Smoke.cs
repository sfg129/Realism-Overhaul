using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class Su122Smoke
{
    internal const string Ammo = "errfo_su122_smoke";
    internal static readonly GroundWeaponRule[] Rules = { new(Ammo, "105mm_m3_smoke", 515, Caliber: 122) };
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner);
    private static readonly Dictionary<IntPtr, Entry> copies = new();
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle owner, TurretGun gun)
    {
        if (copies.ContainsKey(weapon.Pointer)) { Reapply(weapon); return; }
        if (!GroundCannonData.Ready || vehicle != "SU122" || weapon.data?.name != "TWD_122mm_m30") return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        if (source == null || !source.Any(a => a.bullet_id == "122mm_m30_he")
            || !source.Any(a => a.bullet_id == "122mm_m30_heat"))
            throw new InvalidOperationException("SU-122 shell baseline differs");
        var ammo = source.Select(a => new TurretWeaponBullet { bullet_id = a.bullet_id,
            start_ammo_count = a.start_ammo_count, totalStoredAmmo = a.totalStoredAmmo,
            usedBulletData_cache = a.usedBulletData_cache }).ToList();
        int smokeTotal = GroundCannonSupplyPolicy.TryGet("SU122", Ammo, out int plannedSmoke) ? plannedSmoke : 20;
        ammo.Add(new TurretWeaponBullet { bullet_id = Ammo, start_ammo_count = smokeTotal,
            usedBulletData_cache = MappedResources.bullets[Ammo] });
        var original = weapon.data; var copy = UnityEngine.Object.Instantiate(original); copy.name = original.name;
        copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(ammo.ToArray());
        copies.Add(weapon.Pointer, new(weapon, original, copy, owner.Pointer));
        weapon.data = copy; weapon.ammos = copy.ammos; Reapply(weapon);
    }
    internal static void Reapply(TurretWeapon weapon)
    {
        if (!copies.TryGetValue(weapon.Pointer, out var row)) return;
        weapon.data = row.Copy;
        var source = weapon.ammos ?? row.Copy.ammos;
        for (int i = 0; i < source.Length; i++)
        {
            var old = source[i]; if (old.bullet_id != Ammo) continue;
            int smokeTotal = GroundCannonSupplyPolicy.TryGet("SU122", Ammo, out int plannedSmoke) ? plannedSmoke : 20;
            int desired = Math.Max(0, smokeTotal - (weapon.loadedAmmo_id == i ? weapon.loadedAmmoCount : 0));
            var bullet = MappedResources.bullets[Ammo];
            if (old.start_ammo_count == desired && old.usedBulletData_cache?.Pointer == bullet.Pointer) return;
            var next = source.ToArray(); next[i] = new TurretWeaponBullet { bullet_id = Ammo,
                start_ammo_count = desired, totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = bullet };
            weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(next); return;
        }
    }
    internal static void Forget(IntPtr owner)
    { foreach (var key in copies.Where(r => r.Value.Owner == owner).Select(r => r.Key).ToArray()) Remove(key); }
    private static void Remove(IntPtr key)
    {
        if (!copies.Remove(key, out var row)) return;
        if (row.Weapon != null)
        {
            if (row.Weapon.loadedAmmo_id >= row.Original.ammos.Length)
            { row.Weapon.loadedAmmo_id = 0; row.Weapon.loadedAmmoCount = 0; }
            row.Weapon.data = row.Original; row.Weapon.ammos = row.Original.ammos;
        }
        UnityEngine.Object.Destroy(row.Copy);
    }
    internal static void Clear() { foreach (var key in copies.Keys.ToArray()) Remove(key); }
}
