using HarmonyLib;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class OrdnanceSupply
{
    internal const string KwkItem = "errfo_kwk_mag10", BredaItem = "errfo_breda20_mag8", Qf36Item = "errfo_qf36m_mag4";
    internal sealed record Rule(string Original, string Item, int Capacity, int Rpm = 0, float Reload = 0, int Reserve = 0);
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy, IntPtr Owner, Rule Rule);
    private static readonly Dictionary<IntPtr, Entry> copies = new();
    private static readonly Rule Mixed=new(MixedAAPolicy.OriginalItem,MixedAAPolicy.Clip,MixedAAPolicy.Capacity,MixedAAPolicy.Rpm,Reload:2,Reserve:240),        Besa=new("ammo_15mm_besa","besa_15mm_belt",25,450),Flak=new("ammo_20mm_flak",KwkItem,10,Reload:4),        Kwk=new("Flak38AA_mag20",KwkItem,10,Reload:4),Breda=new("ammo_20mm_fc_smod39",BredaItem,8,Reload:4),        Qf36=new("20mm_qf36m_belt",Qf36Item,4);
    internal static Rule? Find(string unit, string weapon)
    {
        if (weapon == MixedAAPolicy.Weapon && MixedAAPolicy.Matches(unit))
            return Mixed;
        if (weapon is not ("TWD_Besa15mm" or "TWD_ammo_20mm_flak" or "TWD_Flak38AA_mag20" or "TWD_ammo_20mm_fc_smod39" or "TWD_20mm_36m_belt")) return null;
        string name = GroundWeaponPolicy.Normalize(unit);
        return weapon == "TWD_Besa15mm" ? Besa
            : weapon == "TWD_ammo_20mm_flak" ? Flak
            : weapon == "TWD_Flak38AA_mag20" && name is "SDKFZ222" or "SDKFZ222CHN" or "SDKFZ250" ? Kwk
            : weapon == "TWD_ammo_20mm_fc_smod39" && name == "AB41" ? Breda
            : weapon == "TWD_20mm_36m_belt" && name is "TOLDII" or "TOLDIII" ? Qf36 : null;
    }
    internal static float ReloadSeconds(Rule rule, int barrels, bool singlePosition)
        => rule.Item == KwkItem && (barrels == 1 || barrels == 0 && singlePosition) ? 3f : rule.Reload;
    internal static string? WeaponName(BulletData data) => Qf(data) ? "20mm QF.36M" : null;
    internal static string? AmmoName(BulletData data) => null; // QF retains its original shell classification.
    private static bool Qf(BulletData data) => GroundCannonData.Ready && data != null && MappedResources.bullets.TryGetValue("errfo_ground_qf36", out var qf) && data.Pointer == qf.Pointer;
    internal static void PrepareGun(TurretGun gun, Vehicle vehicle)
    {
        if (vehicle.TryCast<VehiclePlane>() != null || gun.weapons == null) return;
        // Only the independently traversing DShK mount, never its tank's main turret.
        if (gun.weapons.Any(w => w?.data?.name == "TWD_dshk_mag300")) gun.rotationSpeed = GroundTraversePolicy.RingSpeed;
    }
    internal static void Prepare(TurretWeapon weapon, string unit, Vehicle? vehicle)
    {
        var data=weapon.data;string? dataName=data==null?null:NativeNameReads.Name(data);
        if (dataName == "TWD_20mm_36m_belt") Qf36Audio.Prepare(weapon);
        if (data == null || !ItemsDatabase.Loaded) return;
        if(dataName=="TWD_Besa15mm")Besa15Icon.Prepare();
        bool converted = false;
        if (!copies.TryGetValue(weapon.Pointer, out var entry))
        {
            var rule = Find(unit, dataName!); if (rule == null || vehicle == null) return;
            var source = weapon.ammos;
            if (source == null || source.Length == 0) source = weapon.data.ammos;
            if (source == null || source.Length != 1 || source[0].bullet_id != rule.Original && source[0].bullet_id != rule.Item)
                throw new InvalidOperationException("Ordnance supply baseline differs: " + dataName!);
            if (RearSupplyItems.IsRear(rule.Item)) RearSupplyItems.Ensure(rule.Item);
            var copy = UnityEngine.Object.Instantiate(weapon.data); copy.name = dataName!;
            entry = new(weapon, weapon.data, copy, vehicle.Pointer, rule); copies.Add(weapon.Pointer, entry); converted = true;
            int overflow = Math.Max(0, weapon.loadedAmmoCount - rule.Capacity);
            weapon.loadedAmmoCount = checked((short)Math.Clamp((int)weapon.loadedAmmoCount, 0, rule.Capacity));
            if (rule.Item == MixedAAPolicy.Clip && overflow > 0 && vehicle.GetInventory()?.inventory is Inventory stock)
                while (overflow > 0) { int count = Math.Min(overflow, rule.Capacity); stock.AddVirtualItem(new VirtualMagazineItem(rule.Item, count)); overflow -= count; }
            var old = source[0];
            copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
                bullet_id = rule.Item, start_ammo_count = rule.Reserve > 0 ? rule.Reserve + (weapon.loadedAmmoCount <= 0 ? rule.Capacity : 0) : old.start_ammo_count,
                totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = old.usedBulletData_cache } });
            if (rule.Rpm > 0) copy.roundPerMinute = rule.Rpm;
            float reload = ReloadSeconds(rule, weapon.firePosMulti?.Length ?? 0, weapon.firePos != null);
            if (reload > 0) copy.reloadTime = reload;
            Migrate(vehicle, rule);
        }
        // The supply clone is owned by this weapon. Never edit the shared Flak38 data.
        // Single ground KwK mounts only; multi-barrel AA retains its native spread.
        if (entry.Rule.Item == KwkItem && (weapon.firePosMulti?.Length == 1
            || (weapon.firePosMulti == null || weapon.firePosMulti.Length == 0) && weapon.firePos != null))
        {
            entry.Copy.dispersionAngle = MixedAAPolicy.Dispersion;
            weapon.dispersionAngle = MixedAAPolicy.Dispersion;
        }
        weapon.data = entry.Copy;
        var current = weapon.ammos;
        if (current == null || current.Length != 1 || current[0].bullet_id != entry.Rule.Item) weapon.ammos = entry.Copy.ammos;
        if (entry.Rule.Reserve > 0)
        {
            var old = weapon.ammos![0]; int target = entry.Rule.Reserve + (weapon.loadedAmmoCount <= 0 ? entry.Rule.Capacity : 0);
            if (old.start_ammo_count != target) weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
                bullet_id = old.bullet_id, start_ammo_count = target, totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = old.usedBulletData_cache } });
        }
        weapon.maxAmmoCount = checked((short)entry.Rule.Capacity);
        if (entry.Rule.Rpm > 0) weapon.roundPerMinute = entry.Rule.Rpm;
        float reloadTime = ReloadSeconds(entry.Rule, weapon.firePosMulti?.Length ?? 0, weapon.firePos != null);
        if (reloadTime > 0) { entry.Copy.reloadTime = reloadTime; weapon.reloadTime = reloadTime; }
        if(entry.Rule.Item==KwkItem&&unit=="SDKFZ222CHN")ChineseKwk30.Apply(weapon,entry.Copy);
        if (converted && vehicle?.GetInventory()?.inventory is Inventory inventory) weapon.RefresStoredAmmoCount(inventory);
    }
    private static void Migrate(Vehicle vehicle, Rule rule)
    {
        if (vehicle.GetInventory()?.inventory is not Inventory inventory) return;
        int rounds = 0;
        foreach (var item in inventory.items.ToArray()) if (item.item_id == rule.Original)
        {
            int count = item.TryCast<VirtualMagazineItem>()?.GetAmmoCount() ?? item.TryCast<VirtualAmmo>()?.GetAmmoCount() ?? 0;
            if (count <= 0) continue;
            rounds += count; inventory.RemoveVirtualItem(item);
        }
        while (rounds > 0)
        { int count = Math.Min(rounds, rule.Capacity); inventory.AddVirtualItem(new VirtualMagazineItem(rule.Item, count)); rounds -= count; }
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

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.IsAutomaticFire))]
internal static class Cv35SemiAutomatic
{
    private static bool Prefix(TurretGun __instance, TurretWeapon __0, ref bool __result)
    {
        if (__0?.data?.name != "TWD_ammo_20mm_fc_smod39") return true;
        var owner = __instance.rootVehicle ?? __instance.GetRootVehicle();
        if (owner == null || GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(owner.name_id) ? owner.gameObject.name : owner.name_id) != "CV3520MM") return true;
        __result = false; return false; // Native press/hold handling retains the original RPM ceiling.
    }
}
