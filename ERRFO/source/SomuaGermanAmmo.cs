using AmmoRows = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<TurretWeaponBullet>;
using Object = UnityEngine.Object;

namespace ERRFO;

internal static class SomuaGermanAmmo
{
    internal const string Weapon = "TWD_47mm_sa35_german";
    private const string Ap = FrenchGroundPolicy.Native47Ap;
    private const string Duplicate = FrenchGroundPolicy.Converted47;

    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy,
        IntPtr Owner);
    private static readonly Dictionary<IntPtr, Entry> copies = new();

    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle owner, TurretGun gun)
    {
        if (vehicle != "SOMUAS739F" || weapon.data?.name != Weapon) return;
        var inventory = owner.GetInventory()?.inventory;
        if (copies.TryGetValue(weapon.Pointer, out var existing))
        {
            ApplyRuntime(existing, gun);
            MigrateInventory(weapon, inventory);
            return;
        }

        var original = weapon.data;
        var baseline = original.ammos;
        if (baseline == null || !MappedResources.bullets.TryGetValue(Ap, out var projectile)
            || !MappedResources.bullets.TryGetValue(Duplicate, out var duplicate)
            || projectile.shellType != ShellType.AP || duplicate.shellType != ShellType.AP) return;
        var merged = Merge(baseline, projectile);
        if (merged == null) return;

        var copy = Object.Instantiate(original);
        try
        {
            copy.name = original.name;
            copy.ammos = merged;
            var entry = new Entry(weapon, original, copy, owner.Pointer);
            ApplyRuntime(entry, gun);
            MigrateInventory(weapon, inventory);
            copies.Add(weapon.Pointer, entry);
        }
        catch
        {
            Object.Destroy(copy);
            throw;
        }
    }

    private static AmmoRows? Merge(AmmoRows source, BulletData projectile)
    {
        var rows = source.ToArray();
        if (rows.Count(a => a.bullet_id == Ap) != 1 || rows.Count(a => a.bullet_id == Duplicate) != 1) return null;
        var duplicate = rows.Single(a => a.bullet_id == Duplicate);
        return new AmmoRows(rows.Where(a => a.bullet_id != Duplicate).Select(a => a.bullet_id == Ap
            ? new TurretWeaponBullet {
                bullet_id = Ap,
                start_ammo_count = checked(a.start_ammo_count + duplicate.start_ammo_count),
                totalStoredAmmo = checked((short)(a.totalStoredAmmo + duplicate.totalStoredAmmo)),
                usedBulletData_cache = projectile
            }
            : a).ToArray());
    }

    private static string CanonicalId(string id) => id == Duplicate ? Ap : id;

    private static void ApplyRuntime(Entry entry, TurretGun? gun)
    {
        var weapon = entry.Weapon;
        weapon.data = entry.Copy;
        var source = weapon.ammos;
        if (source == null || source.Length == 0)
        {
            weapon.ammos = WeaponTransaction.Copy(entry.Copy.ammos);
            return;
        }
        if (source.Length == entry.Copy.ammos.Length || !MappedResources.bullets.TryGetValue(Ap, out var projectile)) return;
        var merged = Merge(source, projectile);
        if (merged == null) return;

        short Map(short index)
        {
            if (index < 0 || index >= source.Length) return index;
            string id = CanonicalId(source[index].bullet_id);
            for (short i = 0; i < merged.Length; i++)
                if (merged[i].bullet_id == id) return i;
            return index;
        }

        weapon.loadedAmmo_id = Map(weapon.loadedAmmo_id);
        if (gun?.selectedWeapon?.Pointer == weapon.Pointer) gun.selectedAmmo_id = Map(gun.selectedAmmo_id);
        weapon.ammos = merged;
    }

    private static void MigrateInventory(TurretWeapon weapon, Inventory? inventory)
    {
        if (inventory?.items == null) return;
        bool changed = false;
        for (int i = inventory.items.Count - 1; i >= 0; i--)
        {
            var item = inventory.items[i];
            var shell = item.TryCast<VirtualShellAmmo>();
            if (shell == null || shell.bullet_data_id != Duplicate) continue;
            int count = shell.GetAmmoCount();
            if (count > 0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", Ap, count));
            inventory.RemoveVirtualItem(item);
            changed = true;
        }
        if (changed) weapon.RefresStoredAmmoCount(inventory);
    }

    internal static void Reapply(TurretWeapon weapon)
    {
        if (copies.TryGetValue(weapon.Pointer, out var entry)) ApplyRuntime(entry, null);
    }

    internal static void Forget(IntPtr owner)
    {
        foreach (var pair in copies.Where(p => p.Value.Owner == owner).ToArray()) Remove(pair.Key);
    }

    internal static void Clear()
    {
        foreach (var key in copies.Keys.ToArray()) Remove(key);
    }

    private static void Remove(IntPtr key)
    {
        if (!copies.Remove(key, out var entry)) return;
        entry.Weapon.data = entry.Original;
        entry.Weapon.ammos = entry.Original.ammos;
        Object.Destroy(entry.Copy);
    }
}
