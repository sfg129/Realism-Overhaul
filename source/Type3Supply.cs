using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ERRFO;

internal static class Type3Supply
{
    internal const int StripRounds = 80 * 30, LooseRounds = 2400;
    internal const string Strip = "errfo_type3_strip30";
    internal const string OldStrip = "type92_belt";
    private const string Loose = JapaneseGroundPolicy.Loose65;
    private const string Type3 = "type3_ground",Type311 = "type311_ground";
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Data,
        IntPtr Owner, bool LooseFeed, int StartCount);
    private static readonly Dictionary<IntPtr, Entry> entries = new();

    internal static bool Matches(string name) => name is "TYPE3STATIONARY" or "TYPE3STATIONARYBUNKER"
        or "TYPE3STATIONARYBUNKER2" or "TYPE3STATIONARYT11" or "TYPE3STATIONARYBUNKERT11" or "TYPE3STATIONARYBUNKER2T11";
    internal static string Family(string name) => name.EndsWith("T11", StringComparison.Ordinal) ? Type311 : Type3;
    internal static bool IsFamily(string id) => id is Type3 or Type311;
    internal static IEnumerable<SupportFamily> Families()
    {
        var type92 = OrdnanceBeltPolicy.Families.Single(f => f.Id == "type92_ground");
        yield return type92 with { Id = Type3, Name = "6.5mm Type 3", Caliber = "6.5mm", Donor = "65x50mm_jap", Speed = 736 };
        yield return type92 with { Id = Type311, Name = "6.5mm Type 3/11", Caliber = "6.5mm", Donor = "65x50mm_jap", Speed = 736 };
    }

    internal static bool IsLoose(TurretWeapon weapon) =>
        entries.TryGetValue(weapon.Pointer, out var entry) && entry.LooseFeed;

    internal static void Prepare(TurretWeapon weapon, string unit, Vehicle owner)
    {
        if (!Matches(unit) || weapon.data?.name != "TWD_type92_belt" || !ItemsDatabase.Loaded) return;
        if (entries.ContainsKey(weapon.Pointer)) { Reapply(weapon); return; }
        string family = Family(unit);
        if (!SupportBelt.HasFamily(family)) return;
        var original = weapon.data;
        var baseline = original.ammos;
        if (baseline == null || baseline.Length != 1 || baseline[0].bullet_id != OldStrip) return;
        var loose = ItemsDatabase.GetPropPrefabCached(Loose)?.GetComponent<AmmoItem>();
        if (loose == null || loose.caliber_type != "65x50mm_jap" || loose.maxStack != 20) return;
        bool looseFeed = family == Type311;
        string id = looseFeed ? Loose : Strip;
        if (!looseFeed && RearSupplyItems.Ensure(Strip).GetComponent<Magazine>()?.item_id != Strip) return;
        int total = looseFeed ? LooseRounds : StripRounds;
        var donor = loose.GetBulletData();
        if (donor == null || donor.Pointer != MappedResources.bullets["65x50mm_jap"].Pointer)
            throw new InvalidDataException("Type 11 projectile donor differs from the 6.5mm ammunition item");
        var copy = UnityEngine.Object.Instantiate(original);
        copy.name = original.name;
        try
        {
            JapaneseMachineGunAudio.Apply(copy);
            copy.ammos = new(new[] { new TurretWeaponBullet {
                bullet_id = id, start_ammo_count = total,
                totalStoredAmmo = 0, usedBulletData_cache = donor } });
            weapon.data = copy;
            JapaneseMachineGunAudio.Apply(weapon);
            weapon.ammos = WeaponTransaction.Copy(copy.ammos);
            if (owner.GetInventory()?.inventory is Inventory inventory)
            {
                foreach (var item in inventory.items.ToArray())
                {
                    if (item.item_id != OldStrip || item.TryCast<VirtualMagazineItem>() is not {} strip) continue;
                    int rounds = strip.GetAmmoCount();
                    if (looseFeed) AddLoose(inventory, rounds);
                    else if (!inventory.AddVirtualItem(new VirtualMagazineItem(Strip, rounds)))
                        throw new InvalidOperationException("Type 3 ammunition strip migration failed");
                    inventory.RemoveVirtualItem(item);
                }
                weapon.RefresStoredAmmoCount(inventory);
            }
            entries.Add(weapon.Pointer, new(weapon, original, copy, owner.Pointer, looseFeed, total));
        }
        catch
        {
            weapon.data = original;
            Object.Destroy(copy);
            throw;
        }
    }

    internal static void Reapply(TurretWeapon weapon)
    {
        if (!entries.TryGetValue(weapon.Pointer, out var entry)) return;
        weapon.data = entry.Data;
        JapaneseMachineGunAudio.Apply(weapon);
        var stock = entry.Data.ammos;
        if (weapon.ammos?.Length != 1 || weapon.ammos[0].bullet_id != stock[0].bullet_id)
            weapon.ammos = WeaponTransaction.Copy(stock);
    }

    internal static bool SupplyLoose(TurretGun gun, bool refill, short selected)
    {
        if (gun.weapons?.Length != 1 || gun.weapons[0] is not {} weapon
            || !entries.TryGetValue(weapon.Pointer, out var entry) || !entry.LooseFeed) return false;
        var vehicle = gun.rootVehicle ?? gun.GetRootVehicle();
        var manager = vehicle?.GetInventory();
        var sync = vehicle?.GetSyncher();
        if (manager?.inventory is not {} inventory || sync == null) return false;
        if (refill && !sync.OwnSyncher) return true;
        if (selected != 0 && selected != -1) return true;
        int stock = inventory.items.ToArray().Where(i => i.item_id == Loose)
            .Sum(i => i.TryCast<VirtualAmmo>()?.GetAmmoCount() ?? 0);
        AddLoose(inventory, entry.StartCount - Math.Max(0, (int)weapon.loadedAmmoCount) - stock);
        weapon.Reload(0, manager, null, true, false);
        weapon.RefresStoredAmmoCount(inventory);
        if (refill) manager.OnNetInventoryEdited();
        return true;
    }

    internal static void AddLoose(Inventory inventory, int rounds)
    {
        while (rounds > 0)
        {
            int stack = Math.Min(20, rounds);
            if (!inventory.AddVirtualItem(new VirtualAmmo(Loose, stack)))
                throw new InvalidOperationException("Type 3/11 loose ammunition could not be stored");
            rounds -= stack;
        }
    }

    internal static void Forget(IntPtr owner)
    {
        foreach (var key in entries.Where(e => e.Value.Owner == owner).Select(e => e.Key).ToArray()) Remove(key);
    }
    private static void Remove(IntPtr key)
    {
        if (!entries.Remove(key, out var entry)) return;
        entry.Weapon.data = entry.Original;
        entry.Weapon.ammos = entry.Original.ammos;
        Object.Destroy(entry.Data);
    }
    internal static void Clear()
    {
        foreach (var key in entries.Keys.ToArray()) Remove(key);
    }
}

[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.Unload))]
internal static class Type311Unload
{
    private static bool Prefix(TurretWeapon __instance, Inventory __0, ref bool __result)
    {
        if (!Type3Supply.IsLoose(__instance)) return true;
        __result = false;
        int loaded = __instance.loadedAmmoCount;
        // Native Reload first calls Unload and stops if it returns false.
        // Empty is a successful no-op, including inside the loose-ammo bridge.
        if (loaded <= 0) { __result = true; return false; }
        if (__0 == null) return false;
        Type3Supply.AddLoose(__0, loaded);
        __instance.loadedAmmoCount = 0;
        __instance.RefresStoredAmmoCount(__0);
        __result = true;
        return false;
    }
}

[HarmonyPatch]
internal static class Type3StripName
{
    private static System.Reflection.MethodBase TargetMethod()=>AircraftVariantPropName.ResolveName();
    private static void Postfix(PropData __instance,ref string __result)
    {
        if (Language.currentlanguage is not (Languages.ChineseSimplified or Languages.ChineseTraditional) ||
            MappedResources.prefs?.TryGetValue(Type3Supply.Strip, out var strip) != true ||
            strip.Pointer != __instance.Pointer) return;
        __result = Language.currentlanguage == Languages.ChineseSimplified ? "Type 3 弹板" : "Type 3 彈板";
    }
}
