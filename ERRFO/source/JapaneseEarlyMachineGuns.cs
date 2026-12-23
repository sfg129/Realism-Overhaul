using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class JapaneseEarlyMachineGuns
{
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData? Copy,
        IntPtr Owner, bool Vickers, Il2CppReferenceArray<TurretWeaponBullet> Ammo, short OldMax);
    private static readonly Dictionary<IntPtr, Entry> weapons = new();
    private static readonly HashSet<IntPtr> migrated = new();
    private static TurretWeaponData? vickers;
    private const string VickersPrefab = "assets/er2 assets/prefabs/vehicles/mgs/vickers_mg_ew.prefab";
    internal static bool IsVickers(string vehicle, string gun) => vehicle == "TYPE93ARMOUREDCAR" && gun == "MainTurretData";
    private static TurretWeaponData VickersData()
    {
        if (vickers != null) return vickers;
        TurretWeaponData? Find() => Resources.FindObjectsOfTypeAll<TurretWeaponData>()
            .FirstOrDefault(d => d != null && d.name == "TWD_cal303_belt" && d.roundPerMinute == 450
                && d.ammos?.Length == 1 && d.ammos[0].bullet_id == "cal303_belt" && d.ammos[0].start_ammo_count == 1000);
        vickers = Find();
        if (vickers == null)
            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles_Native())
            {
                if (!bundle.Contains(VickersPrefab)) continue;
                if (bundle.LoadAsset(VickersPrefab, Il2CppType.Of<GameObject>()) == null)
                    throw new InvalidOperationException("Type93 Vickers donor prefab unavailable");
                vickers = Find(); break;
            }
        return vickers ?? throw new InvalidOperationException("Type93 native Vickers weapon data unavailable");
    }
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle owner, string gun)
    {
        if (weapons.ContainsKey(weapon.Pointer)) { Reapply(weapon); return; }
        if (!JapaneseGroundPolicy.Early65(vehicle) || weapon.data?.name != "TWD_type92_belt" || !ItemsDatabase.Loaded) return;
        bool turret = IsVickers(vehicle, gun);
        var source = weapon.ammos ?? weapon.data.ammos;
        if (source == null || source.Length != 1 || source[0].bullet_id != "type92_belt")
            throw new InvalidOperationException("Early Japanese MG supply baseline differs");
        var loose = ItemsDatabase.GetPropPrefabCached(JapaneseGroundPolicy.Loose65)?.GetComponent<AmmoItem>();
        if (loose == null || loose.maxStack != 20 || loose.caliber_type != "65x50mm_jap")
            throw new InvalidOperationException("Native6.5x50 twenty-round supply unavailable");
        TurretWeaponData? copy = null;
        if (turret)
        {
            copy = UnityEngine.Object.Instantiate(VickersData()); copy.name = "TWD_cal303_belt";
            var belt = ItemsDatabase.GetPropPrefabCached("cal303_belt")?.GetComponent<Magazine>();
            if (belt == null || belt.capacity != 200) { UnityEngine.Object.Destroy(copy); throw new InvalidOperationException("Vickers200 belt unavailable"); }
        }
        string id = turret ? "cal303_belt" : JapaneseGroundPolicy.Loose65;
        var ammo = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = id, start_ammo_count = turret ? 800 : JapaneseGroundPolicy.EarlyReserve,
            totalStoredAmmo = source[0].totalStoredAmmo } });
        var entry = new Entry(weapon, weapon.data, copy, owner.Pointer, turret, ammo, weapon.maxAmmoCount);
        weapons.Add(weapon.Pointer, entry);
        if (turret)
        {
            copy!.ammos = ammo;
            weapon.loadedAmmoCount = checked((short)Math.Clamp(weapon.loadedAmmoCount * 200 / 30, 0, 200));
            weapon.data = copy;
            // Copies all native Vickers sound/FX/cadence/dispersion/reload fields;
            // keeps the vehicle's existing muzzle and aiming transforms.
            weapon.ApplyData();
        }
        Reapply(weapon);
        if (!turret) JapaneseMachineGunAudio.Apply(weapon);
        MigrateInventory(owner);
        if (owner.GetInventory()?.inventory is Inventory inventory) weapon.RefresStoredAmmoCount(inventory);
    }
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle owner, TurretGun gun)
    {
        if (weapons.ContainsKey(weapon.Pointer)) { Reapply(weapon); return; }
        if (JapaneseGroundPolicy.Early65(vehicle)) Prepare(weapon, vehicle, owner, gun.gameObject.name);
    }
    internal static void Reapply(TurretWeapon weapon)
    {
        if (!weapons.TryGetValue(weapon.Pointer, out var row)) return;
        if (row.Copy != null) weapon.data = row.Copy;
        // Preserve an already-bound runtime projectile cache and stock plan.
        if (weapon.ammos == null || weapon.ammos.Length != 1 || weapon.ammos[0].bullet_id != row.Ammo[0].bullet_id)
            weapon.ammos = row.Ammo;
        weapon.maxAmmoCount = checked((short)(row.Vickers ? 200 : JapaneseGroundPolicy.EarlyLoaded));
        weapon.roundPerMinute = row.Vickers ? JapaneseGroundPolicy.VickersRpm : row.Original.roundPerMinute;
    }
    internal static bool IsType91(TurretWeapon weapon) => weapons.TryGetValue(weapon.Pointer, out var row) && !row.Vickers;
    internal sealed record ReloadScope(InventoryManager Manager, Il2CppReferenceArray<TurretWeaponBullet> Original,
        VirtualMagazineItem Bridge, short Loaded, int Draw, int Expected);
    internal static bool BeginReload(TurretWeapon weapon, short ammoId, InventoryManager manager,
        ref bool result, out ReloadScope? scope)
    {
        scope = null;
        if (!IsType91(weapon) && !Type3Supply.IsLoose(weapon)) return true;
        if (weapon.ammos?.Length != 1 || weapon.ammos[0].bullet_id != JapaneseGroundPolicy.Loose65) return true;
        result = false;
        if (ammoId != 0 || manager?.inventory == null || weapon.loadedAmmoCount >= JapaneseGroundPolicy.EarlyLoaded) return false;
        var inventory = manager.inventory;
        int available = inventory.items.ToArray().Where(i => i.item_id == JapaneseGroundPolicy.Loose65)
            .Sum(i => i.TryCast<VirtualAmmo>()?.GetAmmoCount() ?? 0);
        int loaded = Math.Max(0, (int)weapon.loadedAmmoCount);
        int draw = Math.Min(available, JapaneseGroundPolicy.EarlyLoaded - loaded);
        if (draw <= 0) return false;
        var original = weapon.ammos!;
        // Native magazine reload performs the timer/sounds/animations. Present
        // one transient30-round strip to that call only. Real loose rounds are
        // charged after success; no bridge remains in the persistent inventory.
        var bridge = new VirtualMagazineItem("type92_belt", loaded + draw);
        scope = new(manager, original, bridge, weapon.loadedAmmoCount, draw, loaded + draw);
        inventory.items.Insert(0, bridge);
        var old = original[0];
        weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = "type92_belt", start_ammo_count = old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = old.usedBulletData_cache } });
        weapon.loadedAmmoCount = 0;
        return true;
    }
    internal static void EndReload(TurretWeapon weapon, ReloadScope? scope, bool result, Exception? error)
    {
        if (scope == null) return;
        var inventory = scope.Manager.inventory;
        try
        {
            bool consumed = !inventory.items.ToArray().Any(i => i.Pointer == scope.Bridge.Pointer);
            if (error == null && result && consumed && weapon.loadedAmmoCount == scope.Expected)
            {
                int left = scope.Draw;
                foreach (var item in inventory.items.ToArray())
                    if (item.item_id == JapaneseGroundPolicy.Loose65 && item.TryCast<VirtualAmmo>() is VirtualAmmo ammo)
                    {
                        int count = ammo.GetAmmoCount(),take = Math.Min(left, count);
                        if (take == count) inventory.RemoveVirtualItem(item); else ammo.SetAmmoCount(count - take);
                        left -= take; if (left == 0) break;
                    }
                if (left != 0) throw new InvalidOperationException("Loose6.5 supply changed during synchronous reload");
            }
            else weapon.loadedAmmoCount = scope.Loaded;
        }
        finally
        {
            if (inventory.items.ToArray().Any(i => i.Pointer == scope.Bridge.Pointer)) inventory.RemoveVirtualItem(scope.Bridge);
            weapon.ammos = scope.Original;
            weapon.maxAmmoCount = JapaneseGroundPolicy.EarlyLoaded;
            weapon.RefresStoredAmmoCount(inventory);
        }
    }
    private static void MigrateInventory(Vehicle vehicle)
    {
        if (migrated.Contains(vehicle.Pointer) || vehicle.GetInventory()?.inventory is not Inventory inventory) return;
        var strips = inventory.items.ToArray().Where(i => i.item_id == "type92_belt")
            .Select(i => i.TryCast<VirtualMagazineItem>()).Where(i => i != null).ToArray();
        int left = strips.Sum(i => Math.Max(0, i!.GetAmmoCount()));
        while (left > 0)
        {
            int count = Math.Min(20, left);
            inventory.AddVirtualItem(new VirtualAmmo(JapaneseGroundPolicy.Loose65, count)); left -= count;
        }
        foreach (var strip in strips) inventory.RemoveVirtualItem(strip!);
        migrated.Add(vehicle.Pointer);
    }
    internal static int BeforeSupply(TurretGun gun)
    {
        if (!GroundWeaponData.Ready || gun.weapons == null || !gun.weapons.Any(w => w != null && weapons.TryGetValue(w.Pointer, out var row) && !row.Vickers)) return -1;
        var inventory = (gun.rootVehicle ?? gun.GetRootVehicle())?.GetInventory()?.inventory;
        return inventory == null ? -1 : inventory.items.ToArray().Where(i => i.item_id == JapaneseGroundPolicy.Loose65)
            .Sum(i => i.TryCast<VirtualAmmo>()?.GetAmmoCount() ?? 0);
    }
    internal static void AfterSupply(TurretGun gun, int before)
    {
        if (before < 0 || !GroundWeaponData.Ready) return;
        var vehicle = gun.rootVehicle ?? gun.GetRootVehicle();
        if (vehicle?.GetSyncher()?.OwnSyncher != true || vehicle.GetInventory() is not InventoryManager manager) return;
        var inventory = manager.inventory;
        if (inventory == null) return;
        // Native supply counts containers, while loose stacks can be partial.
        // Normalize actual rounds after its initial reload, keeping native timing.
        var stock = inventory.items.ToArray().Where(i => i.item_id == JapaneseGroundPolicy.Loose65)
            .Select(i => i.TryCast<VirtualAmmo>()).Where(a => a != null).ToArray();
        // Do not remove player-added stock that was already above the standard.
        int excess = stock.Sum(a => a!.GetAmmoCount()) - Math.Max(before, JapaneseGroundPolicy.EarlyReserve);
        if (excess == 0) return;
        if (excess < 0)
        {
            int left = -excess;
            while (left > 0)
            {
                int count = Math.Min(20, left);
                inventory.AddVirtualItem(new VirtualAmmo(JapaneseGroundPolicy.Loose65, count)); left -= count;
            }
        }
        else foreach (var item in stock)
        {
            int count = item!.GetAmmoCount(),remove = Math.Min(count, excess);
            if (remove == count) inventory.RemoveVirtualItem(item); else item.SetAmmoCount(count - remove);
            excess -= remove; if (excess == 0) break;
        }
        foreach (var w in AmmoCapacity.CollectWeapons(vehicle))
            if (weapons.TryGetValue(w.Pointer, out var row) && !row.Vickers) w.RefresStoredAmmoCount(inventory);
        manager.OnNetInventoryEdited();
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in weapons.Where(r => r.Value.Owner == owner).Select(r => r.Key).ToArray()) Remove(key);
        migrated.Remove(owner);
    }
    private static void Remove(IntPtr key)
    {
        if (!weapons.Remove(key, out var row)) return;
        row.Weapon.data = row.Original; row.Weapon.ammos = row.Original.ammos; row.Weapon.maxAmmoCount = row.OldMax;
        if (row.Copy != null) UnityEngine.Object.Destroy(row.Copy);
    }
    internal static void Clear()
    { foreach (var key in weapons.Keys.ToArray()) Remove(key); migrated.Clear(); vickers = null; }
}
