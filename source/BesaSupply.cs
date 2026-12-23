using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class BesaSupplyPolicy
{
    internal const string Item = "errfo_besa_belt225",Donor = "mg42_belt";
    internal const int Capacity = 225,DonorCapacity = 250;
    internal static int ConvertRounds(int rounds) => Math.Clamp((int)((long)Math.Max(0, rounds) * Capacity / DonorCapacity), 0, Capacity);
    internal static int ConvertStock(int rounds) => checked((int)(((long)Math.Max(0, rounds) + DonorCapacity - 1) / DonorCapacity) * Capacity);
    internal static AmmoCapacityRule ConvertRule(AmmoCapacityRule rule)
    {
        if (rule.Capacity != DonorCapacity || rule.Total % DonorCapacity != 0)
            throw new InvalidOperationException("BESA original belt-count plan differs");
        return rule with { Ammo = Item, Capacity = Capacity, Total = checked(rule.Total / DonorCapacity * Capacity) };
    }
}

internal static class ZbSupplyPolicy
{
    internal const string Item = "errfo_zb_belt225";
    internal const int Capacity = BesaSupplyPolicy.Capacity;
    internal static AmmoCapacityRule ConvertRule(AmmoCapacityRule rule)
        => BesaSupplyPolicy.ConvertRule(rule) with { Ammo = Item };
}

internal static class BesaSupply
{
    private static readonly Dictionary<IntPtr, (TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner)> copies = new();
    private static readonly HashSet<IntPtr> migrated = new();
    [ThreadStatic] private static bool preparingSiblings;
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle? owner)
    {
        if (weapon.data?.name != BesaTracer.WeaponId || !ItemsDatabase.Loaded) return;
        string supply = GroundWeaponPolicy.IsBesaVehicle(vehicle) ? BesaSupplyPolicy.Item : ZbSupplyPolicy.Item;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        if (source == null || source.Length != 1 || (source[0].bullet_id != BesaSupplyPolicy.Donor && source[0].bullet_id != supply))
            throw new InvalidOperationException("BESA/ZB supply baseline differs");
        bool conversion = !copies.TryGetValue(weapon.Pointer, out var row);
        if (conversion && owner == null) return;
        bool wasDonor = source[0].bullet_id == BesaSupplyPolicy.Donor;
        if (!conversion && weapon.data.Pointer == row.Copy.Pointer && !wasDonor)
        { weapon.maxAmmoCount = BesaSupplyPolicy.Capacity; Migrate(owner, supply); return; }
        RearSupplyItems.Ensure(supply);
        if (conversion)
        {
            var data = UnityEngine.Object.Instantiate(weapon.data); data.name = weapon.data.name;
            row = (weapon, weapon.data, data, owner!.Pointer); copies.Add(weapon.Pointer, row);
            if (wasDonor) weapon.loadedAmmoCount = checked((short)BesaSupplyPolicy.ConvertRounds(weapon.loadedAmmoCount));
        }
        var old = source[0];
        var ammo = new TurretWeaponBullet { bullet_id = supply,
            start_ammo_count = wasDonor ? BesaSupplyPolicy.ConvertStock(old.start_ammo_count) : old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = old.usedBulletData_cache };
        row.Copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { ammo });
        weapon.data = row.Copy; weapon.ammos = row.Copy.ammos; weapon.maxAmmoCount = BesaSupplyPolicy.Capacity;
        Migrate(owner, supply);
        if (conversion && owner?.GetInventory()?.inventory is Inventory inv) weapon.RefresStoredAmmoCount(inv);
        if (conversion && owner != null && !preparingSiblings)
        {
            // Convert all connected BESA mounts before AmmoCapacity counts loaded
            // rounds. A half-converted two-gun save would otherwise gain a spare.
            preparingSiblings = true;
            try
            {
                foreach (var sibling in AmmoCapacity.CollectWeapons(owner))
                    if (sibling.Pointer != weapon.Pointer) Prepare(sibling, vehicle, owner);
            }
            finally { preparingSiblings = false; }
        }
    }
    private static void Migrate(Vehicle? owner, string supply)
    {
        if (owner == null || migrated.Contains(owner.Pointer) || owner.GetInventory()?.inventory is not Inventory inventory) return;
        foreach (var item in inventory.items.ToArray())
            if (item.item_id == BesaSupplyPolicy.Donor && item.TryCast<VirtualMagazineItem>() is VirtualMagazineItem old)
            {
                inventory.AddVirtualItem(new VirtualMagazineItem(supply, BesaSupplyPolicy.ConvertRounds(old.GetAmmoCount())));
                inventory.RemoveVirtualItem(item);
            }
        migrated.Add(owner.Pointer);
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in copies.Where(x => x.Value.Owner == owner).Select(x => x.Key).ToArray()) Remove(key);
        migrated.Remove(owner);
    }
    private static void Remove(IntPtr key)
    {
        if (!copies.Remove(key, out var row)) return;
        if (row.Weapon != null) { row.Weapon.data = row.Original; row.Weapon.ammos = row.Original.ammos; }
        if (row.Copy != null) UnityEngine.Object.Destroy(row.Copy);
    }
    internal static void Clear() { foreach (var key in copies.Keys.ToArray()) Remove(key); migrated.Clear(); }
}
