using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class AircraftMuzzleVelocity
{
    private static readonly List<string> added = new();
    private static readonly Dictionary<IntPtr, IntPtr> sources = new();
    internal static bool Ready { get; private set; }
    internal static IntPtr SourcePointer(IntPtr pointer)
    { pointer = SupportBelt.SourcePointer(AircraftAmmoBelt.SourcePointer(HmgBelt.SourcePointer(pointer))); return sources.TryGetValue(pointer, out var source) ? source : GroundWeaponData.SourcePointer(BesaTracer.SourcePointer(pointer)); }
    internal static void Apply()
    {
        if (Ready) return;
        try
        {
            foreach (var rule in AircraftVelocityPolicy.Rules)
            {
                if(!AmmoCompatibility.Donor("AircraftMuzzleVelocity",rule.Donor,out var donor)||!AmmoCompatibility.Vacant("AircraftMuzzleVelocity",rule.Id))continue;
                if(!Compatibility.Ledger.Attempt("AircraftMuzzleVelocity",rule.Id,()=>{
                AmmoCompatibility.Observe("AircraftMuzzleVelocity",rule.Donor,donor,"speed="+rule.Speed);

                if (MappedResources.bullets.ContainsKey(rule.Id)) throw new InvalidOperationException("Aircraft velocity ID collision: " + rule.Id);
                var copy = ArmorTypePatch.CopyForArmor(donor, donor.shellType);
                copy.speed = rule.Speed;
                MappedResources.bullets.Add(rule.Id, copy); added.Add(rule.Id);
                sources.Add(copy.Pointer, donor.Pointer);
                VerifyOne(rule);
                },()=>{if(added.Remove(rule.Id)&&MappedResources.bullets.TryGetValue(rule.Id,out var own)){sources.Remove(own.Pointer);MappedResources.bullets.Remove(rule.Id);}},true))continue;
            }
            // Existing dedicated Breda/MAC projectiles must retain the same
            // small-arms/HMG mobility, artillery and sandbag classification.
            foreach (var row in new[] { (AircraftCannonData.BredaBullet,"127x81_SR"),(AircraftCannonData.MacBullet,"750x54_mas") })
                if (MappedResources.bullets.TryGetValue(row.Item1,out var copy) && copy != null && MappedResources.bullets.ContainsKey(row.Item2))
                    sources[copy.Pointer] = MappedResources.bullets[row.Item2].Pointer;
            Ready = true;
            Verify();
        }
        catch { Restore(); throw; }
    }
    internal static void Verify()
    {
        foreach(var rule in AircraftVelocityPolicy.Rules)if(added.Contains(rule.Id))VerifyOne(rule);
    }
    private static void VerifyOne(AircraftVelocityRule rule)
    {

            if(!added.Contains(rule.Id))return;
            var copy = MappedResources.bullets[rule.Id]; var source = MappedResources.bullets[rule.Donor];
            if (copy.Pointer == source.Pointer || copy.speed != rule.Speed || copy.mass_grains != source.mass_grains
                || copy.caliber != source.caliber || copy.shellType != source.shellType || copy.mmPenetration != source.mmPenetration
                || copy.penetrationDamage != source.penetrationDamage || SourcePointer(copy.Pointer) != source.Pointer)
                throw new InvalidOperationException("Aircraft velocity clone failed: " + rule.Family);
        
    }

    internal static void Bind(P51VolleyState state)
    {
        if (state.Vehicle == null) return;
        Bind(state.Weapon,CampaignAircraft.ProfileName(state.Vehicle),state.Spec,state.Vehicle.gameObject.name);
    }
    internal static void Bind(TurretWeapon weapon,string vehicle,AircraftVolleySpec spec,string fallback = "")
    {
        if (!Ready || SupportBelt.Owns(weapon.ammos is { Length: 1 } ? weapon.ammos[0].usedBulletData_cache : null)) return;
        var rule = AircraftVelocityPolicy.Find(vehicle,spec) ?? AircraftVelocityPolicy.Find(fallback,spec);
        if (rule is null) return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data?.ammos;
        if (source == null || source.Length != 1) throw new InvalidOperationException("Aircraft velocity ammo layout changed: " + rule.Value.Family);
        if(!added.Contains(rule.Value.Id)||!MappedResources.bullets.TryGetValue(rule.Value.Id,out var expected))return; var old = source[0];
        if (rule.Value.Donor == "cal50_us" && HmgBelt.AircraftData(old.usedBulletData_cache)) return;
        if (SupportBelt.Owns(old.usedBulletData_cache) || AircraftAmmoBelt.Owns(old.usedBulletData_cache)) return;
        if (old.usedBulletData_cache?.Pointer == expected.Pointer) return;
        weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = old.bullet_id, start_ammo_count = old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = expected
        }});
    }
    internal static void Restore()
    {
        foreach (var id in added) MappedResources.bullets.Remove(id);
        added.Clear(); sources.Clear(); Ready = false;
    }
}
