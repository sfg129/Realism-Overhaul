using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal readonly record struct AircraftRocketRule(string Id, string Donor, int Speed, int? Pen, float Caliber, ShellType Type,
    float? Radius = null, string? Effect = null, float? Damage = null, float? BlastPen = null,float? BlastDamage=null);

internal static class AircraftRocketData
{
    internal static readonly AircraftRocketRule[] Rules = {
        new("er2_air_rs82_he", "RBS-82Rocket",350,14,82,ShellType.HE,Radius:7f,Damage:462,BlastPen:12),
        new("er2_air_rbs82_ap", "RBS-82Rocket",360,62,82,ShellType.AP,Radius:7,Damage:462,BlastPen:12),
        new("er2_air_hvar127_ap", "114mm_rocket",400,28,127,ShellType.HE,10.1f,"explosion_big",726,30,492.4f),
        // APHE uses AP angles for armor and the standard APHE ricochet fuse.
        new("er2_air_rp3_sap83", "RP-3Rocket",260,41,83,ShellType.APHE,8.5f,"explosion_big",508,27,350.8f),
        new("er2_air_m8_he", "114mm_rocket",260,12,114,ShellType.HE,Radius:8.5f,BlastPen:24)
    };
    private static readonly List<string> added = new();
    private static readonly Dictionary<string,BulletData> baselines = new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,(float Caliber, string Model)> names = new();
    private static readonly HashSet<IntPtr> ownedAphe = new();
    private static IntPtr rbs82;
    private static BulletData? wfr21;
    // The original RP-3Rocket entry supplies the German table. Only name the
    // private FW copy, never the shared entry used to create the British RP-3.
    private static BulletData GermanRocket(BulletData source)
    {
        if(wfr21!=null)return wfr21;
        if(FinalAmmoTables.BoundAmmoId(source)!="RP-3Rocket" || MathF.Abs(source.caliber-210f)>.01f)
            return source;
        var copy=ArmorTypePatch.CopyForArmor(source,source.shellType);
        names.Add(copy.Pointer,(copy.caliber,"Wfr.Gr.21"));
        return wfr21=copy;
    }
    internal static bool Ready { get; private set; }
    internal static bool OwnedAphe(BulletData data) => Ready && ownedAphe.Contains(data.Pointer);
    internal static bool DelayedRicochet(BulletData data) => Ready && rbs82 != IntPtr.Zero && data.Pointer == rbs82;
    internal static string? For(string plane,string weapon)
    {
        if(plane==AircraftVariantNames.MustangM8 && weapon=="TWD_127_hvar_rocket")return Rules[4].Id;
        plane=AircraftVolleyPolicy.CanonicalPlane(plane);
        if (plane is "I16" or "I16 1939" or "I16 1942" or "I15 RBS-82" or "I153 RBS-82" && weapon=="TWD_RBS-82Rocket") return Rules[0].Id;
        if (plane is "IL-2 1942" or "IL-2 1942 Converted" or "IL-2 1943"
            && weapon=="TWD_RBS-82Rocket") return Rules[1].Id;
        if (plane is "F6F-5 Hellcat" or "P51D20" && weapon=="TWD_127_hvar_rocket") return Rules[2].Id;
        if (plane=="F4U-1D Corsair" && weapon=="TWD_127_hvar_rocket_x8") return Rules[2].Id;
        if (plane=="Bristol Beufighter" && weapon=="TWD_RP-3Rocket") return Rules[3].Id;
        if (plane=="FW190A8-R6" && weapon=="TWD_WGr21Rocket") return "RP-3Rocket";
        return null;
    }
    internal static void Apply()
    {
        if (Ready) return;
        try
        {
            foreach (var rule in Rules)
            {
                if (!AmmoCompatibility.Donor("AircraftRocketData",rule.Donor,out var donor) || !AmmoCompatibility.Vacant("AircraftRocketData",rule.Id)) continue;
                AmmoCompatibility.Observe("AircraftRocketData",rule.Donor,donor,"speed="+rule.Speed+";type="+rule.Type);
                if (MappedResources.bullets.ContainsKey(rule.Id))
                    throw new InvalidOperationException("Aircraft rocket ID collision: "+rule.Id);
                if (!baselines.ContainsKey(rule.Donor)) baselines.Add(rule.Donor,ArmorTypePatch.CopyForArmor(donor,donor.shellType));
                var copy=ArmorTypePatch.CopyForArmor(donor,rule.Type);
                copy.speed=rule.Speed; copy.caliber=rule.Caliber;
                if (rule.Pen is int pen) copy.mmPenetration=pen;
                if (rule.Radius is float radius) copy.explosion_radius=radius;
                if (rule.Effect is string effect) copy.explosion_particle_prefab=effect;
                if (rule.Damage is float damage) copy.penetrationDamage=damage;
                if (rule.BlastPen is float blastPen) copy.explosion_penetration=blastPen;
                if (rule.BlastDamage is float blastDamage) copy.explosionDamage=blastDamage;
                MappedResources.bullets.Add(rule.Id,copy); added.Add(rule.Id);
                string model = rule.Id switch {
                    "er2_air_rs82_he" => "RS-82", "er2_air_rbs82_ap" => "RBS-82",
                    "er2_air_hvar127_ap" => "HVAR", "er2_air_rp3_sap83" => "RP-3",
                    "er2_air_m8_he" => "M8",
                    _ => throw new InvalidOperationException("Unspecified aircraft rocket model: " + rule.Id)
                };
                names.Add(copy.Pointer,(rule.Caliber,model));
                if (rule.Id == "er2_air_rbs82_ap") rbs82 = copy.Pointer;
                if (rule.Type == ShellType.APHE) ownedAphe.Add(copy.Pointer);
            }
            Ready=true; Verify();
        }
        catch { Restore(); throw; }
    }
    private static bool Retained(BulletData a,BulletData b,float? radius=null,string? effect=null,float? damage=null,float? blastPen=null,float? blastDamage=null) => a.mass_grains==b.mass_grains
        && a.penetrationDamage==(damage ?? b.penetrationDamage) && a.explosionDamage==(blastDamage ?? b.explosionDamage)
        && a.explosion_radius==(radius ?? b.explosion_radius) && a.explosion_penetration==(blastPen ?? b.explosion_penetration)
        && a.explosion_particle_prefab==(effect ?? b.explosion_particle_prefab) && a.behaviour==b.behaviour
        && a.tracer_prefab==b.tracer_prefab && a.always_tracer==b.always_tracer && a.firedShells==b.firedShells;
    internal static void Verify()
    {
        foreach (var id in added)
        {
            var rule=Rules.Single(r=>r.Id==id); var copy=MappedResources.bullets[id];
            var donor=MappedResources.bullets[rule.Donor]; var before=baselines[rule.Donor];
            if (copy.Pointer==donor.Pointer || copy.speed!=rule.Speed || copy.caliber!=rule.Caliber
                || copy.shellType!=rule.Type || copy.mmPenetration!=(rule.Pen ?? before.mmPenetration)
                || OwnedAphe(copy)!=(rule.Type==ShellType.APHE) || OwnedAphe(donor)
                || DelayedRicochet(copy)!=(rule.Id=="er2_air_rbs82_ap") || DelayedRicochet(donor)
                || !Retained(copy,before,rule.Radius,rule.Effect,rule.Damage,rule.BlastPen,rule.BlastDamage) || !Retained(donor,before) || donor.speed!=before.speed
                || donor.caliber!=before.caliber || donor.shellType!=before.shellType || donor.mmPenetration!=before.mmPenetration)
                throw new InvalidOperationException("Aircraft rocket definition or donor isolation failed: "+id);
            var ammo=new TurretWeaponBullet {bullet_id=rule.Donor,usedBulletData_cache=copy};
            var gun=new TurretWeapon {ammos=new Il2CppReferenceArray<TurretWeaponBullet>(new[]{ammo}),loadedAmmo_id=0};
            if (ammo.GetBulletData()?.Pointer!=copy.Pointer || gun.BulletData?.Pointer!=copy.Pointer
                || gun.GetBulletDataFor(0)?.Pointer!=copy.Pointer)
                throw new InvalidOperationException("Aircraft rocket native cache failed: "+id);
        }
        foreach(var rule in Rules.Where(r=>r.Id!="er2_air_rbs82_ap"))
            if(MappedResources.bullets.TryGetValue(rule.Id,out var data))foreach(float distance in new[]{0f,500f,750f,1000f,2000f})
                if(!Penetration(data,distance,out var expected)||Math.Abs(data.CalculateMmPenetrationWithFallof(distance)-expected)>.0001f)
                    throw new InvalidOperationException("Rocket penetration curve hook failed: "+rule.Id);
    }
    internal static void Bind(P51VolleyState state)
    {
        if (state.Vehicle==null) return;
        // Reapplied by volley registration and ApplyData. Keep the override on
        // the live aircraft weapon, including HVAR profiles without a projectile
        // replacement; ground 114mm launchers keep their own spread.
        if (state.Vehicle.TryCast<VehiclePlane>() != null
            && AircraftRocketPolicy.Dispersion(state.Spec.Weapon) is float spread)
            state.Weapon.dispersionAngle = spread;
        if (!Ready) return;
        var profile=CampaignAircraft.ProfileName(state.Vehicle);
        if(state.Spec.Weapon=="TWD_127_hvar_rocket")
        {
            string plane=AircraftVolleyPolicy.CanonicalPlane(profile);
            if(plane=="")plane=AircraftVolleyPolicy.CanonicalPlane(state.Vehicle.gameObject.name);
            if(plane==AircraftVariantNames.MustangHvar)profile=CampaignAircraft.MustangLoadout(state.Vehicle);
        }
        var id=For(profile,state.Spec.Weapon) ?? For(state.Vehicle.gameObject.name,state.Spec.Weapon);
        if (id==null || !MappedResources.bullets.TryGetValue(id,out var expected)) return;
        var weapon=state.Weapon; var source=weapon.ammos;
        if (source==null || source.Length==0) source=weapon.data?.ammos;
        if (source==null || source.Length!=1 || source[0].bullet_id!=state.Spec.Ammo)
            throw new InvalidOperationException("Aircraft rocket ammo layout changed: "+id);
        if(id=="RP-3Rocket")expected=GermanRocket(expected);
        var old=source[0]; if (old.usedBulletData_cache?.Pointer==expected.Pointer) return;
        weapon.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(new[]{new TurretWeaponBullet {
            // Keep the original supply key so native refill and existing empty
            // generic-shell inventory cleanup continue to work without new boxes.
            bullet_id=old.bullet_id,start_ammo_count=old.start_ammo_count,
            totalStoredAmmo=old.totalStoredAmmo,usedBulletData_cache=expected
        }});
    }
    internal static string? DisplayName(BulletData data) => names.TryGetValue(data.Pointer,out var info)
        ? $"{info.Caliber:0}mm {info.Model}" : null;
    internal static string? AmmoName(BulletData data) => Ready && data != null && names.TryGetValue(data.Pointer,out var info)
        ? info.Model : null;
    internal static bool Penetration(BulletData data,float distance,out float value)
    {
        value=0;if(!Ready||!names.TryGetValue(data.Pointer,out var info))return false;
        if(info.Model=="RS-82"){value=14;return true;}
        if(info.Model=="HVAR"){value=AircraftRocketCurve.Hvar(distance);return true;}
        if(info.Model=="M8"){value=FinalAmmoTables.Definition("er2_air_m8_he").Pen[0];return true;}
        if(info.Model!="RP-3")return false;
        value=AircraftRocketCurve.Rp3(distance);return true;
    }
    internal static void Restore()
    {
        if(wfr21!=null){FinalAmmoTables.Forget(wfr21.Pointer);wfr21=null;}
        Ready=false; names.Clear(); ownedAphe.Clear(); rbs82 = IntPtr.Zero;
        foreach (var id in added) MappedResources.bullets.Remove(id);
        added.Clear(); baselines.Clear();
    }
}

// Shell type controls armor, while the physical projectile remains a rocket.
// Use the caliber and model rather than the generic translated 'Rocket' label;
// keep shared localization and the original projectile mechanisms untouched.
[HarmonyPatch(typeof(BulletData),nameof(BulletData.ToString))]
internal static class AircraftRocketName
{
    private static void Postfix(BulletData __instance,ref string __result)
    {
        var name=AircraftRocketData.DisplayName(__instance);
        if (name!=null) __result=name;
    }
}

[HarmonyPatch(typeof(BulletData),nameof(BulletData.CalculateMmPenetrationWithFallof))]
internal static class AircraftRocketPenetration
{
    private static bool Prefix(BulletData __instance,float __0,ref float __result)
    {
        if(AmmoTableEdits.HasFixedPen(__instance)){__result=__instance.mmPenetration;return false;}
        if(!AircraftRocketData.Penetration(__instance,__0,out var value))return true;
        __result=value;return false;
    }
}
