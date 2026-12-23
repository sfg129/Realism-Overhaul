using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class Type92PeriodPolicy
{
    internal const string Weapon = "TWD_70mm_type92bg";
    internal const string He = "70mm_type92bg_he",Heat = "70mm_type92bg_heat";
    internal static bool Early(string unit, string weapon, int year) =>
        unit == "TYPE92BG" && weapon == Weapon && year is > 0 and < 1943;
    internal const int EarlyHe = 60;
    internal static int Reserve(int total, int loaded) => Math.Max(0, total - Math.Max(0, loaded));
}

// Clone each spawned gun's definition, never the shared asset. AI, reload and
// resupply must all see the same single HE slot, including after ApplyData.
internal static class Type92PeriodAmmo
{
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original,
        TurretWeaponData Copy, IntPtr Owner, int Total);
    private static readonly Dictionary<IntPtr, Entry> entries = new();
    internal static void Prepare(TurretWeapon weapon, string unit, Vehicle owner, TurretGun gun)
    {
        if (weapon.data?.name != Type92PeriodPolicy.Weapon || unit != "TYPE92BG") return;
        if (entries.TryGetValue(weapon.Pointer, out var existing))
        { Reapply(weapon); Migrate(owner); FixSelection(gun, weapon); return; }
        int year = MatchData.data?.loadedBattle?.GetBattleData()?.year ?? 0;
        if (!Type92PeriodPolicy.Early(unit, weapon.data.name, year)) return;
        var original = weapon.data;
        var baseline = original.ammos;
        if (baseline == null || baseline.Length != 2
            || baseline.Count(a => a.bullet_id == Type92PeriodPolicy.He) != 1
            || baseline.Count(a => a.bullet_id == Type92PeriodPolicy.Heat) != 1)
        {
            Compatibility.Report("Type92PeriodAmmo", unit + ":" + year, "SKIPPED",
                "Unexpected ammunition layout; original configuration retained.");
            return;
        }
        var he = baseline.First(a => a.bullet_id == Type92PeriodPolicy.He);
        const int total = Type92PeriodPolicy.EarlyHe;
        var runtime = weapon.ammos;
        int stored = runtime == null ? 0 : checked(runtime.Sum(a => a.totalStoredAmmo));
        var copy = UnityEngine.Object.Instantiate(original);
        copy.name = original.name;
        try
        {
            copy.ammos = One(total, 0, he.usedBulletData_cache);
            var next = One(Type92PeriodPolicy.Reserve(total, weapon.loadedAmmoCount), stored, he.usedBulletData_cache);
            entries.Add(weapon.Pointer, new(weapon, original, copy, owner.Pointer, total));
            weapon.data = copy;
            weapon.ammos = next;
            weapon.loadedAmmo_id = 0;
            Migrate(owner);
            FixSelection(gun, weapon);
            Compatibility.Report("Type92PeriodAmmo", unit + ":" + year, "APPLIED",
                $"HE-only; HE={total}; HEAT slot removed from private definition/runtime/supply; loaded ammunition retained as HE.");
        }
        catch
        {
            entries.Remove(weapon.Pointer);
            weapon.data = original;
            UnityEngine.Object.Destroy(copy);
            throw; // Outer weapon transaction restores inventory and runtime fields.
        }
    }
    private static Il2CppReferenceArray<TurretWeaponBullet> One(int count, int stored, BulletData? data) =>
        new(new[] { new TurretWeaponBullet { bullet_id = Type92PeriodPolicy.He,
            start_ammo_count = count, totalStoredAmmo = stored, usedBulletData_cache = data } });
    internal static void Reapply(TurretWeapon weapon)
    {
        if (!entries.TryGetValue(weapon.Pointer, out var e)) return;
        weapon.data = e.Copy;
        var current = weapon.ammos;
        int desired = Type92PeriodPolicy.Reserve(e.Total, weapon.loadedAmmoCount);
        if (current == null || current.Length != 1 || current[0].bullet_id != Type92PeriodPolicy.He
            || current[0].start_ammo_count != desired)
            weapon.ammos = One(desired, current == null ? 0 : checked(current.Sum(a => a.totalStoredAmmo)),
                e.Copy.ammos[0].usedBulletData_cache);
        weapon.loadedAmmo_id = 0;
    }
    private static void FixSelection(TurretGun gun, TurretWeapon weapon)
    {
        if (gun.selectedWeapon?.Pointer == weapon.Pointer) gun.selectedAmmo_id = 0;
        GroundWeaponData.RefreshAmmoSlots(gun);
    }
    private static void Migrate(Vehicle owner)
    {
        if (owner.GetInventory()?.inventory is not Inventory inventory) return;
        foreach (var item in inventory.items.ToArray())
        {
            var shell = item.TryCast<VirtualShellAmmo>();
            if (shell == null || shell.bullet_data_id != Type92PeriodPolicy.Heat) continue;
            int count = shell.GetAmmoCount();
            if (count > 0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", Type92PeriodPolicy.He, count));
            inventory.RemoveVirtualItem(item);
        }
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in entries.Where(p => p.Value.Owner == owner).Select(p => p.Key).ToArray()) Remove(key);
    }
    private static void Remove(IntPtr key)
    {
        if (!entries.Remove(key, out var e)) return;
        e.Weapon.data = e.Original;
        // Preserve loaded HE identity even if an updated asset changes slot order.
        int he = Array.FindIndex(e.Original.ammos.ToArray(), a => a.bullet_id == Type92PeriodPolicy.He);
        e.Weapon.loadedAmmo_id = checked((short)Math.Max(0, he));
        UnityEngine.Object.Destroy(e.Copy);
    }
    internal static void Clear() { foreach (var key in entries.Keys.ToArray()) Remove(key); }
}
