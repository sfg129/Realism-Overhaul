using HarmonyLib;
using UnityEngine;
using Corvostudio.Weapons;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class HmgBelt
{
    internal static bool Owns(BulletData? data) => Ready && data != null && definitions.ContainsKey(data.Pointer);
    private sealed record Definition(HmgFamily Family, HmgRound Kind, BulletData Data, bool ArmorView = false);
    private sealed record GroundOwner(Vehicle Vehicle, TurretWeapon Weapon, BulletData Original, BulletData Anchor, HmgFeed Feed);
    private static readonly Dictionary<IntPtr, Definition> definitions = new();
    private static readonly Dictionary<(HmgFamily, HmgRound), BulletData> rounds = new();
    private static readonly Dictionary<IntPtr, GroundOwner> owners = new(),anchors = new();
    private static readonly Dictionary<IntPtr, BulletData> armorViews = new();
    internal static bool TryArmor(BulletData data, out BulletData copy) => armorViews.TryGetValue(data.Pointer, out copy!);
    private static readonly List<string> added = new();
    private static Harmony? harmony;
    private static IntPtr original;
    internal static bool Ready { get; private set; }
    internal static bool AircraftData(BulletData? data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d) && d.Family == HmgFamily.AnM2;
    internal static bool GroundData(BulletData? data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d) && d.Family == HmgFamily.M2HB;
    internal static IntPtr SourcePointer(IntPtr pointer) => Ready && definitions.ContainsKey(pointer) ? original : pointer;
    internal static void Apply()
    {
        if (Ready || !OptionalAmmoDefinitions.TryGet("cal50_us", "AN-M2/M2HB mixed belts", out var donor)) return;
        try
        {
            original = donor.Pointer;
            harmony = new Harmony(Plugin.Id + ".hmgbelts");
            harmony.Patch(AccessTools.Method(typeof(BulletData), nameof(BulletData.CalculateMmPenetrationWithFallof)), prefix: new HarmonyMethod(typeof(HmgBeltHooks), nameof(HmgBeltHooks.Curve)));
            harmony.Patch(AccessTools.Method(typeof(BulletData), nameof(BulletData.ToString)), postfix: new HarmonyMethod(typeof(HmgBeltHooks), nameof(HmgBeltHooks.Name)));
            foreach (var name in new[] { nameof(Projectile.Shoot), nameof(Projectile.FakeShoot) })
                harmony.Patch(AccessTools.Method(typeof(Projectile), name), prefix: new HarmonyMethod(typeof(HmgBeltHooks), nameof(HmgBeltHooks.BeforeShot)), postfix: new HarmonyMethod(typeof(HmgBeltHooks), nameof(HmgBeltHooks.AfterShot)));
            Ready=true;
            foreach (var family in new[] { HmgFamily.AnM2, HmgFamily.M2HB })
            {
                var kinds=(family == HmgFamily.AnM2 ? new[] { HmgRound.Api, HmgRound.Tracer, HmgRound.Incendiary } : new[] { HmgRound.ApiT, HmgRound.Incendiary, HmgRound.Ap });
                if(!AmmoCompatibility.Vacant("HmgBelt",kinds.Select(k=>"errfo_belt50_"+family+"_"+k).ToArray()))continue;
                var beforeIds=added.ToHashSet();var beforeDefs=definitions.Keys.ToHashSet();var beforeRounds=rounds.Keys.ToHashSet();
                Compatibility.Ledger.Attempt("HmgBelt",family.ToString(),()=>{
                foreach(var kind in kinds){
                string id = "errfo_belt50_" + family + "_" + kind;
                if (MappedResources.bullets.ContainsKey(id)) throw new InvalidOperationException("HMG belt ID collision: " + id);
                bool incendiary = kind == HmgRound.Incendiary;
                var copy = ArmorTypePatch.CopyForArmor(donor, ShellType.AP);
                copy.speed = HmgBeltPolicy.Speed(family); copy.mmPenetration = (int)HmgBeltPolicy.Penetration(family, kind, 0);
                copy.penetrationDamage = HmgBeltPolicy.Damage(kind); copy.always_tracer = HmgBeltPolicy.Tracer(kind);
                copy.behaviour = (BulletBehaviour)0;
                copy.explosion_radius = 0; copy.explosion_penetration = 0;
                if (incendiary) copy.explosionDamage = 0;
                copy.explosion_particle_prefab = "";
                // I keeps its belt designation, damage and penetration, but no
                // longer has an incendiary effect or HE projectile identity.
                MappedResources.bullets.Add(id, copy); FinalAmmoTables.Register(id,copy); added.Add(id); rounds.Add((family, kind), copy);
                definitions.Add(copy.Pointer, new(family, kind, copy));
            
                }
                Verify(beforeDefs);
                },()=>{
                    foreach(var id in added.Where(id=>!beforeIds.Contains(id)).ToArray()){MappedResources.bullets.Remove(id);added.Remove(id);}
                    foreach(var key in definitions.Keys.Where(k=>!beforeDefs.Contains(k)).ToArray()){definitions.Remove(key);FinalAmmoTables.Forget(key);}
                    foreach(var key in rounds.Keys.Where(k=>!beforeRounds.Contains(k)).ToArray())rounds.Remove(key);
                },true);
            }

            Ready = true; Verify();
        }
        catch { Restore(); throw; }
    }
    private static readonly Dictionary<IntPtr, (IntPtr Ammos, IntPtr Bullet)> boundHmg = new();
    private static void Bind(TurretWeapon weapon, BulletData expected)
    {
        var source = weapon.ammos;
        if (source == null || source.Length != 1) return;
        IntPtr wid = weapon.Pointer;
        IntPtr srcPtr = source.Pointer;
        IntPtr expPtr = expected.Pointer;
        if (boundHmg.TryGetValue(wid, out var prev) && prev.Ammos == srcPtr && prev.Bullet == expPtr) return;
        var old = source[0];
        if (old.usedBulletData_cache?.Pointer == expPtr)
        {
            if (boundHmg.Count >= 4096) boundHmg.Clear();
            boundHmg[wid] = (srcPtr, expPtr);
            return;
        }
        var next = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = old.bullet_id, start_ammo_count = old.start_ammo_count, totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = expected
        }});
        weapon.ammos = next;
        if (boundHmg.Count >= 4096) boundHmg.Clear();
        boundHmg[wid] = (next.Pointer, expPtr);
    }
    internal static void Prepare(P51VolleyState state)
    {
        if (!Ready || state.Vehicle?.TryCast<VehiclePlane>() == null || !HmgBeltPolicy.Weapon(state.Spec.Weapon)) return;
        if(!rounds.ContainsKey((HmgFamily.AnM2,HmgRound.Api)))return;
        state.HmgFeed ??= new HmgFeed(HmgFamily.AnM2, state.Spec.Barrels);
        Bind(state.Weapon, rounds[(HmgFamily.AnM2, HmgRound.Api)]);
    }
    internal static void PrepareGround(TurretWeapon weapon, Vehicle vehicle)
    {
        if (!Ready || NativeVehicleViews.Is<VehiclePlane>(vehicle) || weapon.data == null || !HmgBeltPolicy.Weapon(NativeNameReads.Name(weapon.data))) return;
        if(!rounds.ContainsKey((HmgFamily.M2HB,HmgBeltPolicy.Round(HmgFamily.M2HB,0))))return;
        var slots = weapon.ammos; var positions = weapon.firePosMulti;
        if (slots == null || slots.Length != 1 || positions == null || positions.Length is < 1 or > 16) return;
        var bullet = slots[0].GetBulletData();
        if (bullet == null || AircraftMuzzleVelocity.SourcePointer(bullet.Pointer) != original) return;
        if (!owners.TryGetValue(weapon.Pointer, out var owner))
        {
            // A unique instance-only anchor carries ownership through the native
            // delayed ShootCycled coroutine without global 'last gun' context.
            var first = HmgBeltPolicy.Round(HmgFamily.M2HB, 0);
            var anchor = ArmorTypePatch.CopyForArmor(rounds[(HmgFamily.M2HB, first)], ShellType.AP);
            owner = new(vehicle, weapon, bullet, anchor, new(HmgFamily.M2HB, positions.Length, MixedAAPolicy.Matches(NativeNameReads.VehicleId(vehicle) ?? "") || MixedAAPolicy.Matches(NativeNameReads.Name(vehicle.gameObject))));
            owners.Add(weapon.Pointer, owner); anchors.Add(anchor.Pointer, owner);
            definitions.Add(anchor.Pointer, new(HmgFamily.M2HB, first, anchor));
        }
        Bind(weapon, owner.Anchor);
    }
    internal static void RebindGround(TurretWeapon weapon)
    { if (Ready && owners.TryGetValue(weapon.Pointer, out var owner)) PrepareGround(weapon, owner.Vehicle); }
    internal readonly record struct Shot(HmgFeed? Feed, int Barrel, bool Fake, int Index);
    internal static Shot Select(P51VolleyState? state, Vector3 origin, bool fake, ref BulletData data, ref float speed, ref bool tracer)
    {

        if (!Ready) return default;
        HmgFeed? feed = state?.HmgFeed; int barrel = state?.CurrentBarrel ?? -1;
        if (feed == null && data != null && anchors.TryGetValue(data.Pointer, out var owner))
        {
            feed = owner.Feed; barrel = 0; float nearest = float.PositiveInfinity;
            var points = owner.Weapon.firePosMulti;
            if (points == null || points.Length != feed.Barrels) return default;
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i] == null) continue;
                float distance = (points[i].position - origin).sqrMagnitude;
                if (distance < nearest) { nearest = distance; barrel = i; }
            }
        }
        if (feed == null || barrel < 0 || barrel >= feed.Barrels) return default;
        int index = feed.Index(barrel, fake); var kind = HmgBeltPolicy.Round(feed.Family, index, feed.MixedAA);
        data = rounds[(feed.Family, kind)]; speed = data.speed; tracer = data.always_tracer;
        return new(feed, barrel, fake, index);
    }
    internal static bool TryPenetration(BulletData data, float distance, out float value)
    {
        value = 0;
        if (!Ready || data == null || !definitions.TryGetValue(data.Pointer, out var d)) return false;
        value = HmgBeltPolicy.Penetration(d.Family, d.Kind, distance); return true;
    }
    internal static string? Name(BulletData data)
    {
        if (!Ready || data == null || !definitions.TryGetValue(data.Pointer, out var d)) return null;
        if (anchors.TryGetValue(data.Pointer, out var owner) &&
            (AircraftVolleyPolicy.CanonicalPlane(owner.Vehicle.name_id ?? "") == "Mk28E1 CGMC"
             || AircraftVolleyPolicy.CanonicalPlane(owner.Vehicle.gameObject.name) == "Mk28E1 CGMC"))
            return "12.7mm M2 Browning";
        return HmgBeltPolicy.Name(d.Family);
    }
    internal static string? AmmoName(BulletData data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d) ? HmgBeltPolicy.AmmoName(d.Kind) : null;
    internal static void Verify(HashSet<IntPtr>? alreadyVerified = null)
    {
        foreach (var d in definitions.Values)
        {
            if(alreadyVerified?.Contains(d.Data.Pointer)==true)continue;
            var b = d.Data; bool incendiary = d.Kind == HmgRound.Incendiary;
            if (b.shellType != ShellType.AP || MathF.Abs(b.caliber - 12.7f) > .001f || b.speed != HmgBeltPolicy.Speed(d.Family)
                || b.penetrationDamage != HmgBeltPolicy.Damage(d.Kind) || b.always_tracer != HmgBeltPolicy.Tracer(d.Kind)
                || b.behaviour != (BulletBehaviour)0
                || b.explosion_radius != 0 || b.explosion_penetration != 0 || (incendiary && b.explosionDamage != 0)
                || b.explosion_particle_prefab != "" || b.firedShells != 1)
                throw new InvalidOperationException("HMG mixed definition validation failed");
            foreach (float distance in new[] { 0f, 250f, 500f, 750f, 1000f, 1500f, 2000f, 3000f })
                if (MathF.Abs(b.CalculateMmPenetrationWithFallof(distance) - HmgBeltPolicy.Penetration(d.Family, d.Kind, distance)) > .0001f)
                    throw new InvalidOperationException("Native HMG curve hook failed");
            if (b.ToString() != Name(b) || SourcePointer(b.Pointer) != original)
                throw new InvalidOperationException("HMG name or damage category alias failed");
        }
    }
    internal static void Forget(IntPtr vehicle)
    {
        foreach (var owner in owners.Values.Where(o => o.Vehicle.Pointer == vehicle).ToArray())
        { owners.Remove(owner.Weapon.Pointer); anchors.Remove(owner.Anchor.Pointer); definitions.Remove(owner.Anchor.Pointer);FinalAmmoTables.Forget(owner.Anchor.Pointer); }
    }
    internal static void Restore()
    {
        Ready = false;
        foreach (var owner in owners.Values) Bind(owner.Weapon, owner.Original);
        owners.Clear(); anchors.Clear(); definitions.Clear(); rounds.Clear(); armorViews.Clear();
        foreach (string id in added) MappedResources.bullets.Remove(id);
        added.Clear(); original = IntPtr.Zero; harmony?.UnpatchSelf(); harmony = null;
    }
}
internal static class HmgBeltHooks
{
    internal static bool Curve(BulletData __instance, float __0, ref float __result)
    { if (!HmgBelt.TryPenetration(__instance, __0, out var p)) return true; __result = p; return false; }
    internal static void Name(BulletData __instance, ref string __result)
    { var name = HmgBelt.Name(__instance); if (name != null) __result = name; }
    internal static void BeforeShot(Vector3 __0, ref float __2, ref BulletData __4, ref bool __5, System.Reflection.MethodBase __originalMethod, out HmgBelt.Shot __state)
        => __state = HmgBelt.Select(P51Volley.CurrentDispatch, __0, __originalMethod.Name == nameof(Projectile.FakeShoot), ref __4, ref __2, ref __5);
    internal static void AfterShot(bool __runOriginal, HmgBelt.Shot __state)
    { if (__runOriginal) __state.Feed?.Commit(__state.Barrel, __state.Fake, __state.Index); }
}
