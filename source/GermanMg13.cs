using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class GermanMg13
{
    private static readonly Dictionary<IntPtr, (TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner)> copies = new();
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle? owner)
    {
        if (weapon.data == null || !GermanGroundPolicy.IsMg13(vehicle, weapon.data.name) || !ItemsDatabase.Loaded) return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        if (source == null || source.Length != 1 || (source[0].bullet_id != "mg42_mag" && source[0].bullet_id != GermanGroundPolicy.Mg13Magazine))
            throw new InvalidOperationException("Panzer I MG13 supply baseline differs");
        if (weapon.firePosMulti?.Length != 2) throw new InvalidOperationException("Panzer I MG13 must have two native magazine positions");
        bool conversion = !copies.TryGetValue(weapon.Pointer, out var snapshot);
        if (conversion && owner == null) return; // Spawn/supply/fire retry has the actual owner.
        int reserve = GermanGroundPolicy.Mg13Spares * GermanGroundPolicy.Mg13Capacity;
        int target = reserve + (weapon.loadedAmmoCount <= 0 ? GermanGroundPolicy.Mg13Loaded : 0);
        if (!conversion && weapon.data.Pointer == snapshot.Copy.Pointer
            && source[0].bullet_id == GermanGroundPolicy.Mg13Magazine && source[0].start_ammo_count == target)
        { weapon.maxAmmoCount = GermanGroundPolicy.Mg13Loaded; weapon.roundPerMinute = GermanGroundPolicy.Mg13Rpm; return; }
        // Demand-load only after the native item database is available.
        RearSupplyItems.Ensure(GermanGroundPolicy.Mg13Magazine);
        if (conversion)
        {
            var data = UnityEngine.Object.Instantiate(weapon.data); data.name = weapon.data.name;
            snapshot = (weapon, weapon.data, data, owner?.Pointer ?? IntPtr.Zero);
            copies.Add(weapon.Pointer, snapshot);
            // Preserve the proportion already loaded when converting an old save.
            weapon.loadedAmmoCount = checked((short)Math.Min(GermanGroundPolicy.Mg13Loaded,
                Math.Max(0, (int)weapon.loadedAmmoCount) * GermanGroundPolicy.Mg13Capacity / 50));
            if (owner?.GetInventory()?.inventory is Inventory inventory)
                foreach (var item in inventory.items.ToArray())
                    if (item.item_id == "mg42_mag" && item.TryCast<VirtualMagazineItem>() is VirtualMagazineItem old)
                    {
                        int count = Math.Clamp(old.GetAmmoCount() * GermanGroundPolicy.Mg13Capacity / 50, 0, GermanGroundPolicy.Mg13Capacity);
                        inventory.AddVirtualItem(new VirtualMagazineItem(GermanGroundPolicy.Mg13Magazine, count));
                        inventory.RemoveVirtualItem(item);
                    }
        }
        var oldAmmo = source[0];
        var ammo = new TurretWeaponBullet {
            bullet_id = GermanGroundPolicy.Mg13Magazine,
            start_ammo_count = reserve + (weapon.loadedAmmoCount <= 0 ? GermanGroundPolicy.Mg13Loaded : 0),
            totalStoredAmmo = oldAmmo.totalStoredAmmo, usedBulletData_cache = oldAmmo.usedBulletData_cache
        };
        snapshot.Copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { ammo });
        snapshot.Copy.roundPerMinute = GermanGroundPolicy.Mg13Rpm;
        weapon.data = snapshot.Copy; weapon.ammos = snapshot.Copy.ammos;
        weapon.maxAmmoCount = GermanGroundPolicy.Mg13Loaded; weapon.roundPerMinute = GermanGroundPolicy.Mg13Rpm;
        if (conversion && owner?.GetInventory()?.inventory is Inventory convertedInventory)
            weapon.RefresStoredAmmoCount(convertedInventory);
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in copies.Where(r => r.Value.Owner == owner).Select(r => r.Key).ToArray()) Remove(key);
    }
    private static void Remove(IntPtr key)
    {
        if (!copies.Remove(key, out var row)) return;
        if (row.Weapon != null) { row.Weapon.data = row.Original; row.Weapon.ammos = row.Original.ammos; }
        if (row.Copy != null) UnityEngine.Object.Destroy(row.Copy);
    }
    internal static void Clear() { foreach (var key in copies.Keys.ToArray()) Remove(key); }
}
