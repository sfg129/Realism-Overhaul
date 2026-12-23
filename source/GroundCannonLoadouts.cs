using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class GroundCannonLoadouts
{
    internal const string Type38Weapon = "TWD_ERRFO_75mm_type38";
    internal const string Type38He = "errfo_jp38_75_he",Type38Ap = "errfo_jp38_75_ap";
    private sealed record Entry(TurretWeapon Weapon, TurretWeaponData Original,
        TurretWeaponData Copy, IntPtr Owner, bool Type38);
    private static readonly Dictionary<IntPtr, Entry> entries = new();
    private static readonly Dictionary<string, BulletData> rounds = new();
    private static readonly HashSet<IntPtr> type38Owners = new();

    internal static bool Soviet45(string unit, string weapon) => unit != "RENAULTR35VDC"
        && weapon is "TWD_45mm_19k" or "TWD_45mm_20k";

    // The original *_heat IDs are mapped to APHE by FinalAmmoTables.
    internal static (string He, string Ap)? Japanese57(string unit, string weapon) => (unit, weapon) switch
    {
        ("TYPE89YIGO", "TWD_57mm_type90") => ("57mm_type90_he", "57mm_type90_heat"),
        ("TYPE4KENU" or "TYPE97TANK47MM", "TWD_57mm_type97") => ("57mm_type97_he", "57mm_type97_heat"),
        _ => null
    };

    // Run after the final ammunition table, so damage and all unedited HE
    // properties match the currently effective American donor ammunition.
    internal static void Initialize()
    {
        if (rounds.Count != 0) return;
        if (!AmmoCompatibility.Donor("Type38", "75mm_m1_he", out var he)
            || !AmmoCompatibility.Donor("Type38", "75mm_m1_heat", out var heat)
            || !AmmoCompatibility.Vacant("Type38", Type38He)
            || !AmmoCompatibility.Vacant("Type38", Type38Ap)) return;
        var newHe = ArmorTypePatch.CopyForArmor(he, ShellType.HE);
        newHe.speed = 420; newHe.explosion_radius = 4.5f;
        var newAp = ArmorTypePatch.CopyForArmor(heat, ShellType.AP);
        JapaneseGroundPolicy.ApplyKamiSolidAp(newAp);
        newAp.speed = 510; newAp.mmPenetration = 64;
        foreach (var pair in new[] { (Type38He, newHe), (Type38Ap, newAp) })
        {
            MappedResources.bullets.Add(pair.Item1, pair.Item2);
            rounds.Add(pair.Item1, pair.Item2);
            var shell = new VirtualShellAmmo("generic_shell", pair.Item1, 1);
            if (shell.GetBulletData()?.Pointer != pair.Item2.Pointer)
                throw new InvalidOperationException("Type38 shell inventory mapping failed: " + pair.Item1);
        }
        Compatibility.Report("Type38", "ammunition", "APPLIED",
            $"HE 420m/s radius4.5m damage={newHe.penetrationDamage}/{newHe.explosionDamage}; AP 510m/s 64mm native falloff damage={newAp.penetrationDamage}; independent donors retained.");
    }

    private static int Capacity(IEnumerable<int> counts)
    {
        int total = 0;
        foreach (int count in counts)
        {
            if (count < 0) throw new InvalidDataException("Negative shell capacity");
            total = checked(total + count);
        }
        return total;
    }
    internal static void Prepare(TurretWeapon weapon, string unit, Vehicle owner)
    {
        if (entries.ContainsKey(weapon.Pointer)) { Reapply(weapon); return; }
        var original = weapon.data;
        if (original == null) return;
        bool type38 = unit == "TYPE3875MM" && original.name == "TWD_75mm_m1";
        var japanese = Japanese57(unit, original.name);
        bool japanese37 = original.name == "TWD_37mm_type1" &&
            (JapaneseGroundPolicy.Kami(unit) || JapaneseGroundPolicy.Type94Cannon(unit));
        bool sa38 = original.name == "TWD_37mm_sa38";
        if (japanese37) japanese = ("37mm_type1_he", "37mm_type1_aphe");
        if (japanese == null && !sa38 && !type38 && !Soviet45(unit, original.name)) return;
        if (type38 && rounds.Count != 2) return;
        string he = japanese?.He ?? (type38 ? "75mm_m1_he" : original.name == "TWD_45mm_19k" ? "45mm_19k_he" : "45mm_20k_he");
        string ap = japanese?.Ap ?? (type38 ? "75mm_m1_heat" : original.name == "TWD_45mm_19k" ? "45mm_19k_aphe" : "45mm_20k_ap");
        if (sa38) (he, ap) = (FrenchGroundPolicy.Sa38He, FrenchGroundPolicy.Sa38Ap);
        string Resolve(string id) => japanese37 ? JapaneseGroundPolicy.Target(unit, original.name, id) ?? id : id;
        var baseline = original.ammos;
        var current = weapon.ammos ?? baseline;
        // Stock SA38 has only AP. Append HE without changing the loaded slot.
        bool append = sa38 && baseline?.Length == 1;
        if (baseline == null || baseline.Length != (append ? 1 : 2) || current == null || current.Length != baseline.Length
            || baseline.Count(a => a.bullet_id == he) != (append ? 0 : 1) || baseline.Count(a => a.bullet_id == ap) != 1
            || !current.Select(a => Resolve(a.bullet_id)).SequenceEqual(baseline.Select(a => Resolve(a.bullet_id))))
        {
            Compatibility.Report("GroundCannonLoadouts", unit + "/" + original.name, "SKIPPED",
                "Unexpected ammunition layout; native loadout retained.");
            return;
        }
        int heCount = 50, apCount = 40;
        if (japanese != null || sa38)
        {
            // Split the full definition only. Reapply subtracts a loaded round
            // from its own slot and never refills the live inventory.
            int total = Capacity(baseline.Select(a => a.start_ammo_count));
            heCount = total / 2;
            apCount = total - heCount;
        }
        var next = new TurretWeaponBullet[2];
        for (int i = 0; i < 2; i++)
        {
            string source = i < baseline.Length ? baseline[i].bullet_id : he;
            string id = type38 ? source == he ? Type38He : Type38Ap : Resolve(source);
            if (!MappedResources.bullets.TryGetValue(id, out var bullet))
            {
                Compatibility.Report("GroundCannonLoadouts", unit + "/" + id, "SKIPPED", "Projectile missing; native loadout retained.");
                return;
            }
            int count = type38 ? baseline[i].start_ammo_count
                : GroundCannonSupplyPolicy.TryGet(unit, id, out int planned) ? planned
                : source == he ? heCount : apCount;
            next[i] = Slot(id, count, 0, bullet);
        }
        var copy = UnityEngine.Object.Instantiate(original);
        copy.name = type38 ? Type38Weapon : original.name;
        try
        {
            copy.ammos = new(next);
            if (type38) copy.reloadTime = 5.5f;
            entries.Add(weapon.Pointer, new(weapon, original, copy, owner.Pointer, type38));
            weapon.data = copy;
            Reapply(weapon);
            if (type38) type38Owners.Add(owner.Pointer);
            Compatibility.Report("GroundCannonLoadouts", unit + "/" + original.name, "APPLIED",
                string.Join(", ", next.Select(a => a.bullet_id + "=" + a.start_ammo_count)) + (type38 ? "; reload5.5s" : ""));
        }
        catch
        {
            entries.Remove(weapon.Pointer); weapon.data = original;
            UnityEngine.Object.Destroy(copy);
            throw; // The outer weapon transaction restores the runtime fields.
        }
    }

    private static TurretWeaponBullet Slot(string id, int count, int stored, BulletData? data) =>
        new() { bullet_id = id, start_ammo_count = count, totalStoredAmmo = stored, usedBulletData_cache = data };

    internal static void Reapply(TurretWeapon weapon)
    {
        if (!entries.TryGetValue(weapon.Pointer, out var e)) return;
        weapon.data = e.Copy;
        if (e.Type38) weapon.reloadTime = 5.5f;
        var baseline = e.Copy.ammos;
        var current = weapon.ammos;
        if (current?.Length == 1 && e.Original.name == "TWD_37mm_sa38" &&
            current[0].bullet_id == FrenchGroundPolicy.Sa38Ap && baseline.Length == 2 &&
            baseline[1].bullet_id == FrenchGroundPolicy.Sa38He)
        {
            current = new(new[] { current[0], baseline[1] });
            weapon.ammos = current;
        }
        if (current == null || current.Length != baseline.Length)
            throw new InvalidOperationException("Ground cannon runtime ammunition layout changed");
        TurretWeaponBullet[]? next = null;
        for (int i = 0; i < baseline.Length; i++)
        {
            var target = baseline[i]; var old = current[i];
            int reserve = Math.Max(0, target.start_ammo_count - (weapon.loadedAmmo_id == i ? Math.Max(0, (int)weapon.loadedAmmoCount) : 0));
            if (old.bullet_id == target.bullet_id && old.start_ammo_count == reserve
                && old.usedBulletData_cache?.Pointer == target.usedBulletData_cache?.Pointer) continue;
            next ??= current.ToArray();
            next[i] = Slot(target.bullet_id, reserve, old.totalStoredAmmo, target.usedBulletData_cache);
        }
        if (next != null) weapon.ammos = new(next);
    }

    // Inventory migration is limited to spawn/resupply, never a per-shot scan.
    internal static void MigrateInventory(Vehicle vehicle)
    {
        if (!type38Owners.Contains(vehicle.Pointer) || vehicle.GetInventory()?.inventory is not Inventory inventory) return;
        foreach (var item in inventory.items.ToArray())
        {
            var shell = item.TryCast<VirtualShellAmmo>();
            if (shell == null) continue;
            string? id = shell.bullet_data_id switch
            {
                "75mm_m1_he" => Type38He,
                "75mm_m1_heat" or "errfo_jp38_75_heat" => Type38Ap,
                _ => null
            };
            if (id == null) continue;
            int count = shell.GetAmmoCount();
            if (count > 0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", id, count));
            inventory.RemoveVirtualItem(item);
        }
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in entries.Where(p => p.Value.Owner == owner).Select(p => p.Key).ToArray()) Remove(key);
        type38Owners.Remove(owner);
    }
    private static void Remove(IntPtr key)
    {
        if (!entries.Remove(key, out var e)) return;
        e.Weapon.data = e.Original;
        UnityEngine.Object.Destroy(e.Copy);
    }
    internal static void Clear()
    {
        foreach (var key in entries.Keys.ToArray()) Remove(key);
        type38Owners.Clear();
        foreach (var pair in rounds)
            if (MappedResources.bullets.TryGetValue(pair.Key, out var current) && current.Pointer == pair.Value.Pointer)
                MappedResources.bullets.Remove(pair.Key);
        rounds.Clear();
    }
}
