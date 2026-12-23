using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class ShermanSmoke
{
    internal const string Ammo = "errfo_us75_sherman_smoke";
    internal static readonly GroundWeaponRule[] Rules = { new(Ammo, "76mm_m1_smoke", 224, Caliber: 75) };
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner, bool Jumbo, bool KeepSmoke, string Ap, string He, Dictionary<string, int> Totals);
    private static readonly Dictionary<IntPtr, Entry> copies = new();
    private static readonly HashSet<IntPtr> migrated = new();
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle owner, TurretGun gun)
    {
        if (copies.TryGetValue(weapon.Pointer, out var existing)) { Reapply(weapon); Migrate(owner, existing); return; }
        bool? smokePolicy = GroundVehicleRevisionPolicy.KeepShermanSmoke(vehicle);
        if (!GroundCannonData.Ready || smokePolicy is not { } keepSmoke || weapon.data?.name is not ("TWD_75mm_m2" or "TWD_75mm_m3")) return;
        var source = weapon.ammos ?? weapon.data.ammos;
        if (source == null || !source.Any(a => a.bullet_id.EndsWith("_ap", StringComparison.Ordinal))
            || !source.Any(a => a.bullet_id.EndsWith("_he", StringComparison.Ordinal))) return;
        string? selected = gun.selectedWeapon?.Pointer == weapon.Pointer && gun.selectedAmmo_id >= 0 && gun.selectedAmmo_id < source.Length
            ? source[gun.selectedAmmo_id].bullet_id : null;
        string? loaded = weapon.loadedAmmo_id >= 0 && weapon.loadedAmmo_id < source.Length ? source[weapon.loadedAmmo_id].bullet_id : null;
        var original = weapon.data;
        bool jumbo = vehicle is "M4A3E2SHERMAN" or "M4A3E2SHERMANWINTER";
        // Canonicalize Jumbo first. Its private baseline must also omit HEAT:
        // otherwise ApplyData would interpret smoke slot2 as the old HEAT slot.
        GroundCannonData.Prepare(weapon);
        source = weapon.ammos ?? original.ammos;
        string ap = source.First(a => a.bullet_id.EndsWith("_ap", StringComparison.Ordinal)).bullet_id;
        string he = source.First(a => a.bullet_id.EndsWith("_he", StringComparison.Ordinal)).bullet_id;
        var ammo = new List<TurretWeaponBullet>();
        foreach (var a in source)
        {
            if (a.bullet_id == GroundCannonPolicy.Removed75Heat || Smoke(a.bullet_id)) continue;
            // Read totals from the immutable source definition, not stock already reduced
            // by initial loading. The private definition remains the supply baseline.
            int total;
            if (!GroundCannonSupplyPolicy.TryGet(vehicle, a.bullet_id, out total))
            {
                var baseline = original.ammos.FirstOrDefault(b => b.bullet_id == a.bullet_id);
                total = baseline?.start_ammo_count ?? a.start_ammo_count;
                if (jumbo) total = a.bullet_id == ap ? 35 : a.bullet_id == he ? 44 : total;
                if (!keepSmoke) total += a.bullet_id == he ? 5 : a.bullet_id == ap ? 3 : 0;
            }
            ammo.Add(new TurretWeaponBullet { bullet_id = a.bullet_id,
                start_ammo_count = total,
                totalStoredAmmo = a.totalStoredAmmo, usedBulletData_cache = a.usedBulletData_cache });
        }
        int smokeTotal = GroundCannonSupplyPolicy.TryGet(vehicle, Ammo, out int plannedSmoke) ? plannedSmoke : jumbo ? 10 : 8;
        if (keepSmoke) ammo.Add(new TurretWeaponBullet { bullet_id = Ammo, start_ammo_count = smokeTotal, usedBulletData_cache = MappedResources.bullets[Ammo] });
        var data = UnityEngine.Object.Instantiate(original); data.name = original.name;
        data.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(ammo.ToArray());
        var entry = new Entry(weapon, original, data, owner.Pointer, jumbo, keepSmoke, ap, he,
            ammo.ToDictionary(a => a.bullet_id, a => a.start_ammo_count, StringComparer.Ordinal)); copies.Add(weapon.Pointer, entry);
        weapon.data = data; weapon.ammos = data.ammos;
        string ConvertId(string id) => id == GroundCannonPolicy.Removed75Heat ? ap : Smoke(id) ? keepSmoke ? Ammo : ap : id;
        if (loaded != null)
        {
            int index = ammo.FindIndex(a => a.bullet_id == ConvertId(loaded));
            if (index >= 0) weapon.loadedAmmo_id = checked((short)index);
        }
        if (selected != null)
        {
            int index = ammo.FindIndex(a => a.bullet_id == ConvertId(selected));
            if (index >= 0) gun.selectedAmmo_id = checked((short)index);
        }
        Reapply(weapon); Migrate(owner, entry);
    }
    private static bool Smoke(string id) => id is Ammo or "75mm_m2_smoke" or "75mm_m3_smoke";
    internal static void Reapply(TurretWeapon weapon)
    {
        if (!copies.TryGetValue(weapon.Pointer, out var row)) return;
        weapon.data = row.Copy;
        var current = weapon.ammos ?? row.Copy.ammos;
        TurretWeaponBullet[]? next = null;
        for (int i = 0; i < current.Length; i++)
        {
            var a = current[i];
            if (!row.Totals.TryGetValue(a.bullet_id, out int total)) continue;
            int desired = Math.Max(0, total - (weapon.loadedAmmo_id == i ? weapon.loadedAmmoCount : 0));
            var bullet = a.bullet_id == Ammo ? MappedResources.bullets[Ammo] : a.usedBulletData_cache;
            if (a.start_ammo_count == desired && (a.bullet_id != Ammo || a.usedBulletData_cache?.Pointer == MappedResources.bullets[Ammo].Pointer)) continue;
            next ??= current.ToArray();
            next[i] = new TurretWeaponBullet { bullet_id = a.bullet_id, start_ammo_count = desired,
                totalStoredAmmo = a.totalStoredAmmo, usedBulletData_cache = bullet };
        }
        if (next != null) weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(next);
    }
    private static void Migrate(Vehicle owner, Entry row)
    {
        if (migrated.Contains(owner.Pointer) || owner.GetInventory()?.inventory is not Inventory inventory) return;
        if (row.Jumbo) GroundCannonData.MigrateInventory(inventory);
        int removedSmoke = 0;
        foreach (var item in inventory.items.ToArray())
            if (item.TryCast<VirtualShellAmmo>() is VirtualShellAmmo shell && (!row.KeepSmoke || shell.bullet_data_id != Ammo) && Smoke(shell.bullet_data_id))
            {
                int count = shell.GetAmmoCount();
                if (count > 0)
                {
                    if (row.KeepSmoke) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", Ammo, count));
                    else removedSmoke = checked(removedSmoke + count);
                }
                inventory.RemoveVirtualItem(item);
            }
        if (removedSmoke > 0)
        {
            var split = GroundVehicleRevisionPolicy.ReplaceSmoke(removedSmoke);
            if (split.He > 0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", row.He, split.He));
            if (split.Ap > 0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", row.Ap, split.Ap));
        }
        migrated.Add(owner.Pointer);
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in copies.Where(r => r.Value.Owner == owner).Select(r => r.Key).ToArray()) Remove(key);
        migrated.Remove(owner);
    }
    private static void Remove(IntPtr key)
    {
        if (!copies.Remove(key, out var row)) return;
        if (row.Weapon.loadedAmmo_id < 0 || row.Weapon.loadedAmmo_id >= row.Original.ammos.Length
            || (row.Weapon.ammos is { } ammo && row.Weapon.loadedAmmo_id < ammo.Length && ammo[row.Weapon.loadedAmmo_id].bullet_id == Ammo))
        { row.Weapon.loadedAmmo_id = 0; row.Weapon.loadedAmmoCount = 0; }
        row.Weapon.data = row.Original; row.Weapon.ammos = row.Original.ammos;
        UnityEngine.Object.Destroy(row.Copy);
    }
    internal static void Clear()
    { foreach (var key in copies.Keys.ToArray()) Remove(key); migrated.Clear(); }
}
