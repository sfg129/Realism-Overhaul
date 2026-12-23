namespace ERRFO;

internal sealed class AppliedAmmoChange
{
    internal readonly string Id;
    internal readonly BulletData Data;
    internal readonly int OriginalPenetration;
    internal readonly float OriginalDamage;
    internal AppliedAmmoChange(string id, BulletData data)
    {
        Id = id; Data = data; OriginalPenetration = data.mmPenetration; OriginalDamage = data.penetrationDamage;
    }
    
}

internal static class SmallArmsPenetration
{
    private static readonly HashSet<IntPtr> fullPower = new();
    private static readonly FinalAmmoTables.Rule rifleCurve = new() { Pen = new float[] { 7, 4, 2, 0 } };
    internal static bool TryCurve(IntPtr pointer, float distance, out float value)
    {
        value = 0;
        if (!fullPower.Contains(pointer)) return false;
        value = rifleCurve.Curve(distance);
        return true;
    }
    private static readonly List<AppliedAmmoChange> applied = new();
    private static readonly List<(string Id, BulletData Data, int Penetration)> preserved = new();
    private static BulletData? japanese65;
    private static int originalJapaneseMass;
    private static bool initialized;
    internal static IReadOnlyList<AppliedAmmoChange> Applied => applied;
    internal static IReadOnlyList<(string Id, BulletData Data, int Penetration)> Preserved => preserved;
    internal static void Apply()
    {
        if (initialized) return;
        if (OptionalAmmoDefinitions.TryGet("65x50mm_jap", "6.5mm projectile mass", out var cartridge))
        {
            originalJapaneseMass = cartridge.mass_grains;
            japanese65 = cartridge;
            cartridge.mass_grains = 140;
        }
        foreach (string id in new[] { "smkh792mm", "12mm", "145x114mm_rus", "cal55_boys", "gauge12" })
            if (OptionalAmmoDefinitions.TryGet(id, "penetration exclusions", out var data))
                preserved.Add((id, data, data.mmPenetration));
        foreach (var row in PenetrationPolicy.SmallArms)
        {
            if (!OptionalAmmoDefinitions.TryAp(row.Key, "small-arms penetration", out var data)) continue;
            applied.Add(new AppliedAmmoChange(row.Key, data));
            data.mmPenetration = row.Value;
            if (row.Value == 7) fullPower.Add(data.Pointer);
        }
        initialized = true;
        Plugin.Logger.LogInfo($"SMALL-ARMS DATA: applied {applied.Count}/{PenetrationPolicy.SmallArms.Count}; unavailable or incompatible entries skipped.");
    }
    
    internal static void Restore()
    {
        for (int i = applied.Count - 1; i >= 0; i--) applied[i].Data.mmPenetration = applied[i].OriginalPenetration;
        if (japanese65 != null) japanese65.mass_grains = originalJapaneseMass;
        japanese65 = null;
        fullPower.Clear();
        applied.Clear(); preserved.Clear(); initialized = false;
    }
}

internal static class HeavyMachineGunBalance
{
    private static readonly List<AppliedAmmoChange> applied = new();
    private static bool initialized;
    internal static IReadOnlyList<AppliedAmmoChange> Applied => applied;
    internal static void Apply()
    {
        if (initialized) return;
        foreach (var row in PenetrationPolicy.HeavyMachineGuns)
        {
            if (!OptionalAmmoDefinitions.TryAp(row.Key, "HMG penetration/damage", out var data)) continue;
            applied.Add(new AppliedAmmoChange(row.Key, data));
            data.mmPenetration = row.Value.Penetration; data.penetrationDamage = row.Value.Damage;
        }
        if (OptionalAmmoDefinitions.TryAp("15mm_besa", "HMG component damage", out var besa))
        {
            float damage = 42; // Current BESA 15mm belt rounds are 21 before this rework.
            applied.Add(new AppliedAmmoChange("15mm_besa", besa));
            besa.penetrationDamage = damage;
        }
        initialized = true;
        Plugin.Logger.LogInfo($"HMG DATA: applied {applied.Count}/{PenetrationPolicy.HeavyMachineGuns.Count+1}; component damage x2; unavailable or incompatible entries skipped.");
    }
    internal static void Restore()
    {
        for (int i = applied.Count - 1; i >= 0; i--)
        { applied[i].Data.mmPenetration = applied[i].OriginalPenetration; applied[i].Data.penetrationDamage = applied[i].OriginalDamage; }
        applied.Clear(); initialized = false;
    }
    
}
