using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using HarmonyLib;

namespace ERRFO;

internal static class Mg34Supply
{
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner,string Item,int Capacity);
    private static readonly Dictionary<IntPtr, Entry> copies = new();
    private static readonly HashSet<IntPtr> migrated = new();
    internal static bool GroundVehicle(Vehicle owner) => owner.TryCast<VehiclePlane>() == null
        && (owner.TryCast<VehicleTank>() != null || owner.TryCast<VehicleWithWheels>() != null);
    internal static int CountGuns(IEnumerable<TurretWeapon> weapons)
        => weapons.Where(w => w!=null && !M4RoofGun.NoExtraReserves(w) && w.ammos?.Length == 1 && w.ammos[0].bullet_id == Mg34SupplyPolicy.Item)
            .Sum(w => Math.Max(1, w.firePosMulti?.Length ?? 0));
    internal static void Prepare(TurretWeapon weapon, string vehicle, Vehicle? owner)
    {
        var data = weapon.data;
        if (data == null || !Mg34SupplyPolicy.Weapon(vehicle, data.name) || !ItemsDatabase.Loaded) return;
        bool first = !copies.TryGetValue(weapon.Pointer, out var row);
        string itemId=row?.Item??Mg34SupplyPolicy.SupplyItem(vehicle);
        int capacity=row?.Capacity??Mg34SupplyPolicy.SupplyCapacity(vehicle);
        if (first && (owner == null || !GroundVehicle(owner))) return;
        if (row != null && data.Pointer == row.Copy.Pointer && weapon.ammos?.Length == 1
            && weapon.ammos[0].bullet_id == itemId)
        { weapon.maxAmmoCount = checked((short)capacity); return; }
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = data.ammos;
        if (source?.Length != 1 || source[0].bullet_id is not (Mg34SupplyPolicy.Donor or "mg42_mag" or Mg34SupplyPolicy.Item))
            throw new InvalidOperationException("MG34 supply baseline differs; native weapon retained");
        // Native 50-round drums retain their supply and reserve rules. Only
        // original 250-round belts enter the generic 150-round conversion.
        if (first && source[0].bullet_id == "mg42_mag" && !Mg34SupplyPolicy.UsesDrum50(vehicle)) return;
        // Validate dependencies before changing this instance. Never modify shared TWDs.
        if (weapon.firePosMulti?.Length > 1 && !Compatibility.HasHook(nameof(Mg34SingleBeltReload)))
            throw new InvalidOperationException("MG34 single-belt reload hook unavailable; conversion declined");
        var prefab = itemId==Mg34SupplyPolicy.Item ? RearSupplyItems.Ensure(itemId) : ItemsDatabase.GetPropPrefabCached(itemId);
        if (prefab?.GetComponent<Magazine>()?.capacity != capacity)
            throw new InvalidOperationException("MG34 supply unavailable: "+itemId+"; expected="+capacity);
        if (first)
        {
            var copy = UnityEngine.Object.Instantiate(data); copy.name = data.name;
            row = new(weapon, data, copy, owner!.Pointer,itemId,capacity); copies.Add(weapon.Pointer, row);
            if (source[0].bullet_id != itemId)
                weapon.loadedAmmoCount = checked((short)Mg34SupplyPolicy.ConvertRounds(weapon.loadedAmmoCount, Math.Max(1, (int)weapon.maxAmmoCount),capacity));
        }
        var old = source[0];
        row!.Copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = itemId, start_ammo_count = old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = old.usedBulletData_cache } });
        weapon.data = row.Copy; weapon.ammos = row.Copy.ammos; weapon.maxAmmoCount = checked((short)capacity);
    }
    internal static void PrepareAll(Vehicle owner, string name, List<TurretWeapon> weapons)
    {
        if (!GroundVehicle(owner)) return;
        foreach (var weapon in weapons)
        {
            try { Prepare(weapon, name, owner); }
            catch (Exception error) { Compatibility.Error("MG34Supply", name+"/"+weapon.data?.name, error); }
        }
        string itemId=Mg34SupplyPolicy.SupplyItem(name);int capacity=Mg34SupplyPolicy.SupplyCapacity(name);
        if (!weapons.Any(w=>copies.ContainsKey(w.Pointer)&&w.ammos?.Length==1&&w.ammos[0].bullet_id==itemId)
            || migrated.Contains(owner.Pointer) || owner.GetInventory()?.inventory is not Inventory inventory) return;
        // Do not consume a donor still used by an unrelated or failed weapon.
        foreach (string donor in new[] { Mg34SupplyPolicy.Donor, "mg42_mag", Mg34SupplyPolicy.Item })
        {
            if(donor==itemId)continue;
            if (weapons.Any(w => w.ammos != null && w.ammos.Any(a => a.bullet_id == donor))) continue;
            foreach (var item in inventory.items.ToArray())
                if (item.item_id == donor && item.TryCast<VirtualMagazineItem>() is VirtualMagazineItem old)
                {
                    inventory.AddVirtualItem(new VirtualMagazineItem(itemId,
                        Mg34SupplyPolicy.ConvertRounds(old.GetAmmoCount(), donor == "mg42_mag" ? 50 : donor==Mg34SupplyPolicy.Item?150:250,capacity)));
                    inventory.RemoveVirtualItem(item);
                }
        }
        migrated.Add(owner.Pointer);
        foreach (var weapon in weapons)
            if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == itemId) weapon.RefresStoredAmmoCount(inventory);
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

// Native Reload consumes firePosMulti.Length magazines. The paired MG34 uses
// one shared 150-round loading unit; the firing geometry is restored on exit.
[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.Reload))]
internal static class Mg34SingleBeltReload
{
    private static void Prefix(TurretWeapon __instance, out Il2CppReferenceArray<Transform>? __state)
    {
        __state = null;
        if (__instance.ammos?.Length != 1 || __instance.ammos[0].bullet_id != Mg34SupplyPolicy.Item
            || __instance.firePosMulti == null || __instance.firePosMulti.Length <= 1) return;
        var original = __instance.firePosMulti;
        var single = new Il2CppReferenceArray<Transform>(new[] { original[0] });
        __state = original; __instance.firePosMulti = single;
    }
    private static void Finalizer(TurretWeapon __instance, Il2CppReferenceArray<Transform>? __state)
    {
        if (__state != null) __instance.firePosMulti = __state;
    }
}
