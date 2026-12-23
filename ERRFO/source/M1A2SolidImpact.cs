using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
namespace ERRFO;

// The AP round never requests an explosion. Keep this guard scoped to its
// synchronous impact so other bullets, HEFI-T and unrelated explosions retain FX.
internal static class M1A2SolidImpact
{
    internal readonly record struct Hit(bool Active,Vector3 Point,bool InImpact=false);
    [ThreadStatic] internal static Hit Current;
    private static bool reported;
    internal static void Filter(Vector3 point,ref string effect,string bundle)
    {
        if(bundle!="er2fxs"||effect is not ("explosion_ap" or "explosion_small" or "impactFX_autocannon"))return;
        if(Current.Active){if((point-Current.Point).sqrMagnitude>.01f)return;}
        else
        {
            if(Current.InImpact)return;
            // Native explosions can request visuals after OnHit has returned.
            // Reuse the existing frame scope; no additional per-frame hook.
            var projectile=AircraftSelfDamage.Projectile;
            if(projectile is null||!SupportBelt.IsM1A2Apc(projectile.bulletData))return;
        }
        if(!reported){reported=true;Compatibility.Report("M1A2SolidImpact",effect,"REPLACED","APC solid hit; ordinary metal impact; HEFI-T and ricochet retained");}
        effect="ImpactFX_metal";
    }
}
[HarmonyPatch(typeof(BulletInstance),nameof(BulletInstance.OnHit))]
internal static class M1A2SolidHitPatch
{
    private static void Prefix(BulletData __2,RaycastHit __3,out M1A2SolidImpact.Hit __state)
    {__state=M1A2SolidImpact.Current;bool active=SupportBelt.IsM1A2Apc(__2);M1A2SolidImpact.Current=new(active,active?__3.point:default,true);}
    private static Exception? Finalizer(Exception? __exception,M1A2SolidImpact.Hit __state)
    {M1A2SolidImpact.Current=__state;return __exception;}
}
[HarmonyPatch(typeof(ResourcesManager),nameof(ResourcesManager.PlayImpactEffect))]
internal static class M1A2SolidFxPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(Vector3 __0,ref string __2,bool __3,bool __4,string __5,
        ref Il2CppSystem.Action<GameObject> __8)
    {
        M1A2SolidImpact.Filter(__0,ref __2,__5);
        bool replay=AircraftMgGroundImpact.Replay;
        if(!AircraftMgGroundImpact.ShouldPlay(__0,ref __2,__3,__4,__5))return false;
        // Capture before IncendiaryImpactFx can queue this request. A replay
        // already owns its callback and may run under another shot.
        if(!replay && __8 is not null && State.Impact is { ExplosiveAircraftHit:true } hit
            && AircraftProtection.Blast==null && AircraftSelfDamage.Projectile is {} projectile
            && ProjectileFrameRead.Same(projectile,hit.Bullet))
        {
            try { __8=Bind(projectile,hit.Air,__8); }
            catch(Exception error){AircraftProtection.Warn(error);}
        }
        return true;
    }
    private static Il2CppSystem.Action<GameObject> Bind(BulletInstance projectile,AirImpactSource source,
        Il2CppSystem.Action<GameObject> original)
        => DelegateSupport.ConvertDelegate<Il2CppSystem.Action<GameObject>>((System.Action<GameObject>)
            (go=>AircraftSelfDamage.InvokeImpact(projectile,source,go,original))) ?? original;
}

