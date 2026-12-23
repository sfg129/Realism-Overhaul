using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Corvostudio.Weapons;

namespace ERRFO;

internal static class AircraftAmmoBelt
{
    private sealed record Definition(AircraftAmmoFamilySpec Family, AircraftAmmoRoundSpec Round, BulletData Data, IntPtr Source, bool ArmorView = false);
    private static readonly Dictionary<IntPtr, Definition> definitions = new();
    private static readonly Dictionary<(AircraftAmmoFamily, AircraftAmmoRound), BulletData> rounds = new();
    private static readonly List<string> added = new();
    private static readonly Dictionary<IntPtr, BulletData> armorViews = new();
    private static Harmony? harmony;
    internal static bool Ready { get; private set; }
    internal static bool Owns(BulletData? data) => Ready && data != null && definitions.ContainsKey(data.Pointer);
    internal static IntPtr SourcePointer(IntPtr pointer) => definitions.TryGetValue(pointer, out var d) ? d.Source : pointer;
    internal static void Apply()
    {
        if (Ready) return;
        try
        {
            harmony = new Harmony(Plugin.Id + ".aircraftammobelts");
            harmony.Patch(AccessTools.Method(typeof(BulletData), nameof(BulletData.CalculateMmPenetrationWithFallof)),
                prefix: new HarmonyMethod(typeof(AircraftAmmoHooks), "Curve"));
            harmony.Patch(AccessTools.Method(typeof(BulletData), nameof(BulletData.ToString)),
                postfix: new HarmonyMethod(typeof(AircraftAmmoHooks), "Name"));
            foreach (var target in MixedCannonLaunchPatch.TargetMethods())
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(AircraftAmmoHooks), "BeforeShot"),
                    postfix: new HarmonyMethod(typeof(AircraftAmmoHooks), "AfterShot"));
            Ready=true;
            foreach (var family in AircraftAmmoPolicy.Families)
            {
                if(!AmmoCompatibility.Donor("AircraftAmmoBelt",family.Donor,out var donor)||!AmmoCompatibility.Vacant("AircraftAmmoBelt",family.Rounds.Select(r=>"errfo_airbelt_"+family.Family+"_"+r.Kind).ToArray()))continue;
                var beforeIds=added.ToHashSet();var beforeDefs=definitions.Keys.ToHashSet();var beforeRounds=rounds.Keys.ToHashSet();var beforeArmor=armorViews.Keys.ToHashSet();
                Compatibility.Ledger.Attempt("AircraftAmmoBelt",family.Family.ToString(),()=>{

                // A stable build may omit a donor: skip only that family.

                foreach (var spec in family.Rounds)
                {
                    string id = "errfo_airbelt_" + family.Family + "_" + spec.Kind;
                    if (MappedResources.bullets.ContainsKey(id)) throw new InvalidOperationException("Aircraft belt ID collision: " + id);
                    var copy = ArmorTypePatch.CopyForArmor(donor, spec.Type);
                    copy.speed = family.Speed; copy.mmPenetration = (int)spec.Penetration(0);
                    copy.penetrationDamage = spec.Damage; copy.explosionDamage = spec.BlastDamage;
                    copy.always_tracer = spec.Tracer;
                    copy.behaviour = IncendiaryImpactFx.Behaviour(spec.Effect, spec.EffectName, spec.Radius, spec.BlastDamage);
                    copy.explosion_radius = spec.Radius; copy.explosion_penetration = spec.BlastPen;
                    copy.explosion_particle_prefab = spec.Effect ? IncendiaryImpactFx.Resolve(spec.EffectName, copy.caliber) : "";
                    // Original caliber, mass, casing and tracer appearance are retained.
                    MappedResources.bullets.Add(id, copy); FinalAmmoTables.Register(id,copy); added.Add(id);
                    rounds.Add((family.Family, spec.Kind), copy);
                    definitions.Add(copy.Pointer, new(family, spec, copy, donor.Pointer));
                    if (spec.Aphe || (spec.He && spec.Effect && donor.caliber < 20 && spec.Radius == 0 && spec.BlastDamage == 0))
                    {
                        // Preserve the custom curve during AP armor checks, while
                        // the projectile retains its HE/APHE impact identity.
                        var view = ArmorTypePatch.CopyForArmor(copy, ShellType.AP);
                        armorViews.Add(copy.Pointer, view);
                        definitions.Add(view.Pointer, new(family, spec, view, donor.Pointer, true));
                    }
                }
            
                Verify(beforeDefs);
                },()=>{
                    foreach(var id in added.Where(id=>!beforeIds.Contains(id)).ToArray()){MappedResources.bullets.Remove(id);added.Remove(id);}
                    foreach(var key in definitions.Keys.Where(k=>!beforeDefs.Contains(k)).ToArray()){definitions.Remove(key);FinalAmmoTables.Forget(key);}
                    foreach(var key in rounds.Keys.Where(k=>!beforeRounds.Contains(k)).ToArray())rounds.Remove(key);
                    foreach(var key in armorViews.Keys.Where(k=>!beforeArmor.Contains(k)).ToArray())armorViews.Remove(key);
                },true);
            }
            Ready = definitions.Count != 0;
            Verify();
        }
        catch { Restore(); throw; }
    }
    internal static void Prepare(P51VolleyState state)
    {
        if (!Ready || state.Vehicle == null || !NativeVehicleViews.Is<VehiclePlane>(state.Vehicle)) return;
        var family = state.AmmoFeed?.Family ?? AircraftAmmoPolicy.Find(CampaignAircraft.ProfileName(state.Vehicle), state.Spec)
            ?? AircraftAmmoPolicy.Find(state.Vehicle.gameObject.name, state.Spec);
        if (family == null || !rounds.TryGetValue((family.Family, family.Pattern[0]), out var expected)) return;
        if (state.AmmoFeed == null)
        {
            state.AmmoFeed = new(family, state.Spec.Barrels);
        }
        var source = state.Weapon.ammos;
        if (source == null || source.Length != 1) throw new InvalidOperationException("Aircraft mixed belt ammo layout changed");
        var old = source[0];
        if (old.usedBulletData_cache?.Pointer == expected.Pointer) return;
        state.Weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = old.bullet_id, start_ammo_count = old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = expected
        }});
    }
    internal static bool TryPenetration(BulletData data, float distance, out float result)
    {
        result = 0;
        if (!Ready || data == null || !definitions.TryGetValue(data.Pointer, out var d)) return false;
        result = d.Round.Penetration(distance); return true;
    }
    internal static bool TryArmor(BulletData data, out BulletData replacement)
    {
        replacement = null!;
        return Ready && data != null && armorViews.TryGetValue(data.Pointer, out replacement!);
    }
    internal static string? Name(BulletData data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d) ? d.Family.Name : null;
    internal static string? AmmoName(BulletData data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d)
        ? d.Family.Caliber + " " + AircraftAmmoPolicy.RoundName(d.Round.Kind) : null;
    internal readonly record struct Shot(AircraftAmmoFeed? Feed, int Barrel, bool Fake, int Index);
    internal static Shot Select(P51VolleyState? state, bool fake, ref BulletData data, ref float speed, ref bool tracer)
    {

        if (!Ready || state?.AmmoFeed == null || state.CurrentBarrel < 0) return default;
        var feed = state.AmmoFeed; int barrel = state.CurrentBarrel;
        int index = feed.Index(barrel, fake);
        data = rounds[(feed.Family.Family, feed.Peek(barrel, fake))];
        speed = data.speed; tracer = data.always_tracer;
        return new(feed, barrel, fake, index);
    }
    internal static void Verify(HashSet<IntPtr>? alreadyVerified = null)
    {
        foreach (var d in definitions.Values)
        {
            if(alreadyVerified?.Contains(d.Data.Pointer)==true)continue;
            var b = d.Data; var s = d.Round;
            if (b.speed != d.Family.Speed || b.firedShells != 1 || b.shellType != (d.ArmorView ? ShellType.AP : s.Type)
                || b.penetrationDamage != s.Damage || b.explosionDamage != s.BlastDamage || b.always_tracer != s.Tracer
                || b.explosion_radius != s.Radius || b.explosion_penetration != s.BlastPen
                || b.behaviour != IncendiaryImpactFx.Behaviour(s.Effect, s.EffectName, s.Radius, s.BlastDamage)
                || b.explosion_particle_prefab != (s.Effect ? IncendiaryImpactFx.Resolve(s.EffectName, b.caliber) : "")
                || SourcePointer(b.Pointer) != d.Source || b.ToString() != d.Family.Name)
                throw new InvalidOperationException("Aircraft mixed belt definition failed: " + d.Family.Name + "/" + s.Kind);
            foreach (float distance in new[] { 0f, 250f, 500f, 750f, 1000f, 1500f, 2000f, 3000f })
                if (MathF.Abs(b.CalculateMmPenetrationWithFallof(distance) - s.Penetration(distance)) > .0001f)
                    throw new InvalidOperationException("Native aircraft mixed belt curve hook failed");
        }
    }
    internal static void Restore()
    {
        Ready = false;
        foreach (string id in added) MappedResources.bullets.Remove(id);
        added.Clear(); rounds.Clear(); definitions.Clear(); armorViews.Clear();
        harmony?.UnpatchSelf(); harmony = null;
    }
}
internal static class AircraftAmmoHooks
{
    private static bool Curve(BulletData __instance, float __0, ref float __result)
    {
        if (!AircraftAmmoBelt.TryPenetration(__instance, __0, out var value)) return true;
        __result = value; return false;
    }
    private static void Name(BulletData __instance, ref string __result)
    { var name = AircraftAmmoBelt.Name(__instance); if (name != null) __result = name; }
    private static void BeforeShot(ref float __2, ref BulletData __4, ref bool __5,
        System.Reflection.MethodBase __originalMethod, out AircraftAmmoBelt.Shot __state)
        => __state = AircraftAmmoBelt.Select(P51Volley.CurrentDispatch,
            __originalMethod.Name == nameof(Projectile.FakeShoot), ref __4, ref __2, ref __5);
    private static void AfterShot(bool __runOriginal, AircraftAmmoBelt.Shot __state)
    { if (__runOriginal) __state.Feed?.Commit(__state.Barrel, __state.Fake, __state.Index); }
}
