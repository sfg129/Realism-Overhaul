using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Corvostudio.Weapons;

namespace ERRFO;

internal static class MixedCannonBelt
{
    internal static bool Owns(BulletData? data) => Ready && data != null && definitions.ContainsKey(data.Pointer);
    private sealed record Definition(MixedCannonFamily Family, MixedCannonRound Round, BulletData Data);
    private static readonly Dictionary<IntPtr, Definition> definitions = new();
    private static readonly Dictionary<(MixedCannonFamily, MixedCannonRound), BulletData> rounds = new();
    private static readonly List<string> added = new();
    private static BulletData? sapArmor;
    private static Harmony? harmony;
    internal static bool Ready { get; private set; }
    internal static void Apply()
    {
        if (Ready) return;
        if (!OptionalAmmoDefinitions.TryGet("Hispano20mm", "mixed Hispano/AN-M2 feed", out var donor)) return;
        try
        {
            // A new feature's native detour failure must not disable the older mod.
            harmony = new Harmony(Plugin.Id + ".mixedcannon");
            harmony.Patch(AccessTools.Method(typeof(BulletData), nameof(BulletData.CalculateMmPenetrationWithFallof)),
                prefix: new HarmonyMethod(typeof(MixedCannonCurvePatch), "Prefix"));
            harmony.Patch(AccessTools.Method(typeof(BulletData), nameof(BulletData.ToString)),
                postfix: new HarmonyMethod(typeof(MixedCannonNamePatch), "Postfix"));
            foreach (var target in MixedCannonLaunchPatch.TargetMethods())
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(MixedCannonLaunchPatch), "Prefix"),
                    postfix: new HarmonyMethod(typeof(MixedCannonLaunchPatch), "Postfix"));
            Ready=true;
            foreach (var family in new[] { MixedCannonFamily.Hispano, MixedCannonFamily.AnM2 })
            {
                var kinds=(family==MixedCannonFamily.Hispano?new[]{MixedCannonRound.ApT,MixedCannonRound.Hei,MixedCannonRound.SapI}:new[]{MixedCannonRound.ApT,MixedCannonRound.Hei});
                if(!AmmoCompatibility.Vacant("MixedCannonBelt",kinds.Select(k=>"errfo_belt20_"+family+"_"+k).ToArray()))continue;
                var beforeIds=added.ToHashSet();var beforeDefs=definitions.Keys.ToHashSet();var beforeRounds=rounds.Keys.ToHashSet();
                Compatibility.Ledger.Attempt("MixedCannonBelt",family.ToString(),()=>{
                foreach(var kind in kinds){
                if (family == MixedCannonFamily.AnM2 && kind == MixedCannonRound.SapI) continue;
                string id = "errfo_belt20_" + family + "_" + kind;
                if (MappedResources.bullets.ContainsKey(id)) throw new InvalidOperationException("Mixed cannon ID collision: " + id);
                var copy = ArmorTypePatch.CopyForArmor(donor, kind == MixedCannonRound.ApT ? ShellType.AP : ShellType.HE);
                copy.speed = MixedCannonPolicy.Speed;
                copy.mmPenetration = (int)MixedCannonPolicy.Penetration(kind, 0);
                copy.penetrationDamage = kind == MixedCannonRound.ApT ? 100 : 110;
                copy.explosionDamage = kind == MixedCannonRound.ApT ? 60 : kind == MixedCannonRound.Hei ? 70 : 66;
                copy.always_tracer = kind == MixedCannonRound.ApT;
                copy.behaviour = kind == MixedCannonRound.ApT ? (BulletBehaviour)0 : BulletBehaviour.ExplodeOnImpact;
                copy.explosion_radius = kind == MixedCannonRound.ApT ? 0 : kind == MixedCannonRound.Hei ? .8f : .3f;
                copy.explosion_penetration = kind == MixedCannonRound.ApT ? 0 : kind == MixedCannonRound.Hei ? (family == MixedCannonFamily.AnM2 ? 6 : 5) : 4;
                copy.explosion_particle_prefab = kind == MixedCannonRound.ApT ? "" : MixedCannonPolicy.Effect;
                // Keep caliber, mass, casing and tracer prefab from the original.
                MappedResources.bullets.Add(id, copy); FinalAmmoTables.Register(id,copy); added.Add(id);
                rounds.Add((family, kind), copy);
                definitions.Add(copy.Pointer, new(family, kind, copy));
            
                }
                if(family==MixedCannonFamily.Hispano){var sap=rounds[(family,MixedCannonRound.SapI)];sapArmor=ArmorTypePatch.CopyForArmor(sap,ShellType.AP);definitions.Add(sapArmor.Pointer,new(family,MixedCannonRound.SapI,sapArmor));}
                Verify(beforeDefs);
                },()=>{
                    foreach(var id in added.Where(id=>!beforeIds.Contains(id)).ToArray()){MappedResources.bullets.Remove(id);added.Remove(id);}
                    foreach(var key in definitions.Keys.Where(k=>!beforeDefs.Contains(k)).ToArray()){definitions.Remove(key);FinalAmmoTables.Forget(key);}
                    foreach(var key in rounds.Keys.Where(k=>!beforeRounds.Contains(k)).ToArray())rounds.Remove(key);
                },true);
            }
            Ready = true;
            Verify();
        }
        catch { Restore(); throw; }
    }
    internal static void Prepare(P51VolleyState state)
    {
        if (!Ready || state.Vehicle?.TryCast<VehiclePlane>() == null) return;
        var family = MixedCannonPolicy.Family(state.Vehicle.name_id ?? "", state.Spec.Weapon);
        if (family == MixedCannonFamily.None) family = MixedCannonPolicy.Family(state.Vehicle.gameObject.name, state.Spec.Weapon);
        if (family == MixedCannonFamily.None || !rounds.ContainsKey((family,MixedCannonRound.ApT))) return;
        if (state.CannonFeed == null)
        {
            state.CannonFeed = new MixedCannonFeed(family, state.Spec.Barrels);
        }
        var weapon = state.Weapon;
        var source = weapon.ammos;
        if (source == null || source.Length != 1) throw new InvalidOperationException("Mixed cannon integral ammo slot changed");
        var expected = rounds[(family, MixedCannonRound.ApT)]; var old = source[0];
        if (old.usedBulletData_cache?.Pointer == expected.Pointer) return;
        weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            bullet_id = old.bullet_id, start_ammo_count = old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = expected
        }});
    }
    internal static bool TryArmor(BulletData data, out BulletData replacement)
    {
        replacement = null!;
        if (!Ready || data == null || sapArmor == null || data.Pointer == sapArmor.Pointer
            || !definitions.TryGetValue(data.Pointer, out var d) || d.Round != MixedCannonRound.SapI) return false;
        replacement = sapArmor; return true;
    }
    internal static bool TryPenetration(BulletData data, float distance, out float result)
    {
        result = 0;
        if (!Ready || data == null || !definitions.TryGetValue(data.Pointer, out var d)) return false;
        result = MixedCannonPolicy.Penetration(d.Round, distance); return true;
    }
    internal static string? Name(BulletData data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d)
        ? MixedCannonPolicy.Name(d.Family) : null;
    internal static string? AmmoName(BulletData data) => Ready && data != null && definitions.TryGetValue(data.Pointer, out var d)
        ? MixedCannonPolicy.AmmoName(d.Round) : null;
    internal readonly record struct Shot(MixedCannonFeed? Feed, int Barrel, bool Fake, int Index);
    internal static Shot Select(P51VolleyState? state, bool fake, ref BulletData data, ref float speed, ref bool tracer)
    {

        if (!Ready || state?.CannonFeed == null || state.CurrentBarrel < 0) return default;
        var feed = state.CannonFeed; int barrel = state.CurrentBarrel;
        int index = feed.Index(barrel, fake); var kind = feed.Peek(barrel, fake);
        data = rounds[(feed.Family, kind)]; speed = data.speed; tracer = data.always_tracer;
        return new(feed, barrel, fake, index);
    }
    internal static void Verify(HashSet<IntPtr>? alreadyVerified = null)
    {
        foreach (var d in definitions.Values)
        {
            if(alreadyVerified?.Contains(d.Data.Pointer)==true)continue;
            var b = d.Data; bool ap = d.Round == MixedCannonRound.ApT,he = d.Round == MixedCannonRound.Hei;
            if (b.speed != 840 || b.caliber != 20 || b.firedShells != 1
                || b.penetrationDamage != (ap ? 100 : 110) || b.explosionDamage != (ap ? 60 : he ? 70 : 66)
                || b.always_tracer != ap || b.explosion_radius != (ap ? 0 : he ? .8f : .3f)
                || b.explosion_penetration != (ap ? 0 : he ? (d.Family == MixedCannonFamily.AnM2 ? 6 : 5) : 4)
                || b.behaviour != (ap ? (BulletBehaviour)0 : BulletBehaviour.ExplodeOnImpact)
                || b.explosion_particle_prefab != (ap ? "" : MixedCannonPolicy.Effect))
                throw new InvalidOperationException("Mixed cannon definition validation failed");
            foreach (float distance in new[] { 0f, 250f, 500f, 750f, 1000f, 1500f, 2000f, 3000f })
                if (MathF.Abs(b.CalculateMmPenetrationWithFallof(distance) - MixedCannonPolicy.Penetration(d.Round, distance)) > .0001f)
                    throw new InvalidOperationException("Native mixed cannon curve hook failed");
            if (b.ToString() != MixedCannonPolicy.Name(d.Family)) throw new InvalidOperationException("Mixed cannon display name failed");
        }
        if (rounds.ContainsKey((MixedCannonFamily.Hispano,MixedCannonRound.SapI)) && (sapArmor?.shellType != ShellType.AP || rounds[(MixedCannonFamily.Hispano, MixedCannonRound.SapI)].shellType != ShellType.HE))
            throw new InvalidOperationException("SAP-I explosive/armor identity separation failed");
    }
    internal static void Restore()
    {
        Ready = false;
        foreach (string id in added) MappedResources.bullets.Remove(id);
        added.Clear(); rounds.Clear(); definitions.Clear(); sapArmor = null;
        harmony?.UnpatchSelf(); harmony = null;
    }
}

internal static class MixedCannonCurvePatch
{
    private static bool Prefix(BulletData __instance, float __0, ref float __result)
    {
        if (!MixedCannonBelt.TryPenetration(__instance, __0, out var penetration)) return true;
        __result = penetration; return false;
    }
}
internal static class MixedCannonNamePatch
{
    private static void Postfix(BulletData __instance, ref string __result)
    { var name = MixedCannonBelt.Name(__instance); if (name != null) __result = name; }
}
internal static class MixedCannonLaunchPatch
{
    internal static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Projectile), nameof(Projectile.Shoot));
        yield return AccessTools.Method(typeof(Projectile), nameof(Projectile.FakeShoot));
    }
    private static void Prefix(ref float __2, ref BulletData __4, ref bool __5,
        System.Reflection.MethodBase __originalMethod, out MixedCannonBelt.Shot __state)
        => __state = MixedCannonBelt.Select(P51Volley.CurrentDispatch,
            __originalMethod.Name == nameof(Projectile.FakeShoot), ref __4, ref __2, ref __5);
    private static void Postfix(bool __runOriginal, MixedCannonBelt.Shot __state)
    {
        if (__runOriginal) __state.Feed?.Commit(__state.Barrel, __state.Fake, __state.Index);
    }
}
