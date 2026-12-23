using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class JapaneseTankMagazine
{
    private static readonly Dictionary<IntPtr, (TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner)> copies = new();
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle? owner)
    {
        if (weapon.data == null || !JapaneseGroundPolicy.IsType97(vehicle, weapon.data.name) || !ItemsDatabase.Loaded) return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        string id = JapaneseGroundPolicy.Type97Magazine;
        if (source == null || source.Length != 1 || (source[0].bullet_id != "type92_belt" && source[0].bullet_id != id))
            throw new InvalidOperationException("Type97 tank MG supply baseline differs");
        bool conversion = !copies.TryGetValue(weapon.Pointer, out var snapshot);
        if (conversion && owner == null) return;
        int reserve = JapaneseGroundPolicy.Capacity * JapaneseGroundPolicy.Spares;
        int target = reserve + (weapon.loadedAmmoCount <= 0 ? JapaneseGroundPolicy.Capacity : 0);
        if (!conversion && weapon.data.Pointer == snapshot.Copy.Pointer && source[0].bullet_id == id && source[0].start_ammo_count == target)
        { RearSupplyItems.ApplyCapacity(weapon); return; }
        RearSupplyItems.Ensure(id);
        if (conversion)
        {
            var data = UnityEngine.Object.Instantiate(weapon.data); data.name = weapon.data.name;
            snapshot = (weapon, weapon.data, data, owner!.Pointer); copies.Add(weapon.Pointer, snapshot);
            // Old game supply is30 rounds per strip; preserve loaded proportion.
            weapon.loadedAmmoCount = checked((short)Math.Clamp(weapon.loadedAmmoCount * 20 / 30, 0, 20));
            if (owner.GetInventory()?.inventory is Inventory inventory)
                foreach (var item in inventory.items.ToArray())
                    if (item.item_id == "type92_belt" && item.TryCast<VirtualMagazineItem>() is VirtualMagazineItem old)
                    {
                        inventory.AddVirtualItem(new VirtualMagazineItem(id, Math.Clamp(old.GetAmmoCount() * 20 / 30, 0, 20)));
                        inventory.RemoveVirtualItem(item);
                    }
        }
        var oldAmmo = source[0];
        var ammo = new TurretWeaponBullet { bullet_id = id,
            start_ammo_count = reserve + (weapon.loadedAmmoCount <= 0 ? 20 : 0),
            totalStoredAmmo = oldAmmo.totalStoredAmmo, usedBulletData_cache = oldAmmo.usedBulletData_cache };
        snapshot.Copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { ammo });
        snapshot.Copy.roundPerMinute = snapshot.Original.roundPerMinute;
        weapon.data = snapshot.Copy; weapon.ammos = snapshot.Copy.ammos;
        RearSupplyItems.ApplyCapacity(weapon);
        if (conversion && owner?.GetInventory()?.inventory is Inventory inv) weapon.RefresStoredAmmoCount(inv);
    }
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
