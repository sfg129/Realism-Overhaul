using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch]
internal static class ArmorTypePatch
{
    internal static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var type in new[] { typeof(VehicleDamagablePart), typeof(VehicleDamagableDetachablePart),
            typeof(VehicleDamageableTrackPart), typeof(VehicleDamageableWheelPart) })
            yield return AccessTools.DeclaredMethod(type, "TryPenetrateArmor");
    }
    private static readonly Dictionary<(IntPtr,ShellType),BulletData> cachedViews=new();
    private static readonly Dictionary<IntPtr,ShellType> armorSources=new();
    internal static ShellType SourceType(BulletData data)=>FinalAmmoTables.Find(data,out var rule)
        ?(ShellType)rule.Type:armorSources.GetValueOrDefault(data.Pointer,data.shellType);
    private static BulletData Remember(BulletData source,BulletData view)
    {armorSources[view.Pointer]=SourceType(source);return view;}
    internal static void ClearViews(){cachedViews.Clear();armorSources.Clear();MixedBeltMissVoice.Clear();}
    internal static BulletData View(BulletData source,ShellType effective)
    {
        var key=(source.Pointer,effective);
        if(!cachedViews.TryGetValue(key,out var view))cachedViews[key]=view=CopyForArmor(source,effective);
        return Remember(source,view);
    }
    private static void Prefix(VehicleDamagablePart __instance,ref BulletData __0)
    {
        if (__0 == null) return;
        // Profiled aircraft need the original shell identity to separate APHE's
        // direct impact from AP's penetrating damage ray. They resolve the same
        // armor view locally; unprofiled aircraft and ground armor keep this path.
        if (AircraftProtection.Find(__instance,out _)) return;
        if (SupportBelt.TryArmor(__0, out var supportArmor)) { __0 = Remember(__0,supportArmor); return; }
        if (HmgBelt.TryArmor(__0, out var hmgArmor)) { __0 = Remember(__0,hmgArmor); return; }
        if (MixedCannonBelt.TryArmor(__0, out var armor)) { __0 = Remember(__0,armor); return; }
        if (AircraftAmmoBelt.TryArmor(__0, out var aircraftArmor)) { __0 = Remember(__0,aircraftArmor); return; }
        var effective = (ShellType)PenetrationPolicy.ArmorType((int)__0.shellType);
        if(FinalAmmoTables.Find(__0,out var rule)&&rule.ArmorAp)effective=ShellType.AP;
        if (effective == __0.shellType) return;
        // Substitute only this method's argument. Never mutate a shared ammunition definition,
        // the projectile or its explosive behavior outside the armor check.
        __0=View(__0,effective);
    }
    internal static BulletData CopyForArmor(BulletData source, ShellType effective)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(BulletData).TypeHandle);
        var copy = new BulletData(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<BulletData>.NativeClassPtr));
        copy.speed = source.speed;
        copy.shellType = effective;
        copy.caliber = source.caliber;
        copy.mass_grains = source.mass_grains;
        copy.mmPenetration = source.mmPenetration;
        copy.tracer_prefab = source.tracer_prefab;
        copy.always_tracer = source.always_tracer;
        copy.behaviour = source.behaviour;
        copy.explosion_radius = source.explosion_radius;
        copy.explosion_penetration = source.explosion_penetration;
        copy.explosion_particle_prefab = source.explosion_particle_prefab;
        copy.firedShells = source.firedShells;
        copy.penetrationDamage = source.penetrationDamage;
        copy.explosionDamage = source.explosionDamage;
        FinalAmmoTables.Inherit(copy,source,effective);
        if(SoundOverride.Enabled)MixedBeltMissVoice.Inherit(copy,source);
        return copy;
    }
}


