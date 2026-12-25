using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Corvostudio.Weapons;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Native ricochets process the successor's first frame inside TryRichochet.
// Track the replacement projectile without mutating shared ammunition data.
internal static class ProjectileRicochetFuse
{
    internal const float ApheDelay = .04f,Rbs82Delay = .04f;
    private const float NativeSpeedRetention = .5f;
    private readonly record struct Fuse(float Deadline, BulletData OriginalData, bool DelayedOnStop, Vector3? Contact = null, float Remaining = -1, AirImpactSource Air = default);
    private readonly record struct Flight(float ShotTime, float PenetrationScale, float PreviousDistance, Fuse? Fuse, float InitialSpeed, bool M1 = false);
    private readonly record struct Bounce(BulletInstance Parent, BulletData Data, RaycastHit Hit,float InitialSpeed);
    private static readonly Dictionary<IntPtr,(BulletData Data,float Thickness)> overmatch=new();
    private readonly record struct BounceEffect(Vector3 Point, string Id);
    private readonly record struct Impact(IntPtr Projectile, float PenetrationScale, float PreviousDistance,
        BounceEffect? Effect = null, bool ExplosiveTested=false);
    private readonly record struct ImpactScope(Impact Previous, BulletData? RestoreData = null);

    private readonly record struct Launch(IntPtr Ammo, Vector3 Position);
    [ThreadStatic] private static bool m1Gun;
    [ThreadStatic] private static Launch launch;
    [ThreadStatic] private static Bounce current;
    [ThreadStatic] private static Impact impact;
    [ThreadStatic] private static int penetrationDepth;
    private static readonly Dictionary<IntPtr, Flight> flights = new();
    private static readonly Dictionary<IntPtr, BulletData> quietImpacts = new();
    private static Harmony? harmony;
    private static int generation;
    private static bool enabled,reported;

    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Plugin.Id + ".projectilericochetfuse");
        try
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(GenericGun), nameof(GenericGun.Shoot)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeGun)),
                finalizer: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(EndGun)));
            foreach(var name in new[]{nameof(Projectile.Shoot),nameof(Projectile.FakeShoot)})
                h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), name),
                    prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeShot)),
                    finalizer: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(EndShot)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletData), nameof(BulletData.BulletCanRicochet)),
                postfix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(RicochetEligibility)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.TryRichochet)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeBounce)),
                postfix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(AfterBounce)),
                finalizer: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(EndBounce)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.ProcessFrame)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeFrame)),
                postfix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(AfterFrame)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.OnHit)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeImpact)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(EndImpact)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ResourcesManager), nameof(ResourcesManager.PlayImpactEffect)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeImpactFx)) { priority = Priority.First });
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletData), nameof(BulletData.CalculateMmPenetrationWithFallof)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforePenetration)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(AfterPenetration)) { priority = Priority.High },
                finalizer: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(EndPenetration)));
            var softImpact = new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(BeforeSoftImpact));
            h.Patch(AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.HitPart)), prefix: softImpact);
            h.Patch(AccessTools.DeclaredMethod(typeof(BuildingImpact), nameof(BuildingImpact.HitPart)), prefix: softImpact);
            h.Patch(AccessTools.DeclaredMethod(typeof(ProjectilesManager), nameof(ProjectilesManager.Awake)),
                prefix: new HarmonyMethod(typeof(ProjectileRicochetFuse), nameof(Clear)));
            harmony = h; enabled = true; reported = false;
        }
        catch { h.UnpatchSelf(); Clear(); throw; }
    }

    private static void BeforeGun(GenericGun __instance, out bool __state)
    { __state=m1Gun; m1Gun=enabled&&RicochetRules.M1Weapon(__instance.item_id); }
    private static Exception? EndGun(Exception? __exception,bool __state)
    { m1Gun=__state; return __exception; }
    private static void BeforeShot(Vector3 __0,BulletData __4,out Launch __state)
    {
        __state=launch;launch=default;
        if(enabled&&m1Gun&&__4!=null&&__4.shellType==ShellType.HEAT)launch=new(__4.Pointer,__0);
    }
    private static Exception? EndShot(Exception? __exception,Launch __state)
    { launch=__state; return __exception; }

    private static void RicochetEligibility(BulletData __instance, ref bool __result)
    {
        if (!enabled) return;
        __result = __instance.shellType switch
        {
            ShellType.HE => false,
            ShellType.APHE or ShellType.HEAT => true,
            _ => __result
        };
    }

    private static bool Find(BulletInstance bullet, out Flight flight)
    {
        var pointer=ProjectileFrameRead.Id(bullet);
        if (!flights.TryGetValue(pointer, out flight)) return false;
        if (flight.ShotTime == ProjectileFrameRead.TimeOf(bullet)) return true;
        flights.Remove(pointer);
        flight = default;
        return false;
    }

    private static bool BeforeBounce(BulletInstance __instance, ref float __0, ref float __2, BulletData __3, RaycastHit __4, out Bounce __state)
    {
        __state = current; current = default;
        if (!enabled || __3 == null) return true;
        if(!__instance.canRicochet || __3.shellType==ShellType.HE)return false;
        if(impact.Projectile==ProjectileFrameRead.Id(__instance)&&impact.ExplosiveTested)return false;
        bool continued=Find(__instance,out var prior);
        float initial=continued?prior.InitialSpeed:__instance.startVelocity.magnitude;
        if(initial>0&&__2<initial*.6f)return false;
        var collider=__4.collider;
        var part=collider?.GetComponentInParent<VehicleDamagablePart>();
        // Unarmored vehicle colliders can belong to the vehicle root directly.
        if((__3.shellType is ShellType.AP or ShellType.APHE) && part==null &&
           (collider==null || collider.GetComponentInParent<Vehicle>()==null || collider.GetComponentInParent<Soldier>()!=null))
        {
            float chance=RicochetRules.WorldApChance(__0);
            if(chance<=0f || UnityEngine.Random.value>=chance)return false;
            __0=90f; // The common curve already rolled. Keep native reflection.
        }
        else if(part!=null&&part.armorThickness>0)
        {
            if(!overmatch.TryGetValue(__3.Pointer,out var preset))
                overmatch[__3.Pointer]=preset=(__3,__3.caliber/6f);
            float thickness=part.armorThickness;
            if(T34VolumeArmor.TryNormal(part,__4.point,__4.normal,out float localSteel))thickness=localSteel;
            if(thickness<=preset.Thickness)return false;
            if ((__3.shellType is ShellType.AP or ShellType.APHE) && __3.caliber >= 20f &&
                FinalAmmoTables.Find(__3, out var rule) && rule.LowAngle is { } profile &&
                FinalAmmoTables.BoundAmmoIdByPointer(__3.Pointer) is not ("er2_air_rbs82_ap" or "er2_air_rp3_sap83"))
            {
                float chance = profile.Ricochet.Chance(__0, __3.caliber / thickness);
                if (chance <= 0f || (chance < 1f && UnityEngine.Random.value >= chance)) return false;
                // Avoid a second roll against the native angle gate. Reflection uses the original hit normal.
                __0 = 90f;
            }
        }
        float angle=__0;
        if(__3.shellType==ShellType.HEAT)
        {
            float chance=RicochetRules.ExplosiveChance(__3.shellType,angle,prior.M1);
            if(chance<=0)return false;
            float roll=chance<1?UnityEngine.Random.value:0;
            if(!RicochetRules.ExplosiveBounce(__3.shellType,angle,roll,prior.M1))return false;
            __0=90f; // Native reflection remains intact; bypass its AP probability gate.
        }
        current = new Bounce(__instance, __3, __4,initial);
        // Native TryRichochet reads speed only after its chance check, to
        // launch the replacement with half the supplied speed.
        __2 *= RicochetRules.SpeedRetention(__3.shellType) / NativeSpeedRetention;
        return true;
    }

    private static void AfterBounce(BulletInstance __instance, float __0, BulletData __3, RaycastHit __4, bool __result)
    {
        if (!enabled || impact.Projectile != ProjectileFrameRead.Id(__instance) || __3 == null) return;
        if (!__result || !VehicleRicochetPolicy.DedicatedSound(__3.caliber)) return;
        try
        {
            var collider = __4.collider;
            if (collider == null) return;
            if (__3.shellType == ShellType.AP &&
                (collider.GetComponent<ImpactSpecifier>()?.ImpactType == ImpactType.terrain ||
                    collider.GetIl2CppType().FullName == "UnityEngine.TerrainCollider"))
            {
                impact = impact with { Effect = new BounceEffect(__4.point, AircraftMgGroundImpact.Stock) };
                return;
            }
            // Resolve the actual hit policy before the generic cannon bounce FX.
            // M1A2 APC has an explicit solid-hit override even though its table
            // retains explosion_ap; other solid AP uses its ordinary FX setting.
            if (OrdinaryApImpact(__3))
            {
                impact = impact with { Effect = new BounceEffect(__4.point, AircraftMgGroundImpact.Stock) };
                return;
            }
            var armor = collider?.GetComponentInParent<VehicleDamagablePart>();
            if (armor != null && armor.armorThickness > 0 && collider!.GetComponentInParent<Soldier>() == null)
                impact = impact with { Effect = new BounceEffect(__4.point, "explosion_small") };
        }
        catch (Exception e) { Report("Ricochet impact visual unavailable: ", e); }
    }

    private static void BeforeImpactFx(Vector3 __0, ref string __2, string __5)
    {
        // The native branch already uses the material's ordinary bullet FX
        // at 30 mm and below. Route the large-caliber stock ricochet effect.
        if (!enabled) return;
        if (impact.Effect is { } effect && __5 == "er2fxs"
            && __2 == "explosion_ricochet" && (__0 - effect.Point).sqrMagnitude <= .0001f)
        {
            impact = impact with { Effect = null };
            __2 = effect.Id;
        }
    }

    private static Exception? EndBounce(Exception? __exception, Bounce __state)
    {
        current = __state;
        return __exception;
    }

    private static void BeforeFrame(BulletInstance __instance,ref float __0)
    {
        var bounce = current;
        if(!enabled)return;
        // Capture the firing weapon before the constructor's first simulation
        // step; M1/M9 share ammo and later weapon switches must not change it.
        if(bounce.Parent==null&&launch.Ammo!=IntPtr.Zero&&!Find(__instance,out _)
            &&ProjectileFrameRead.AmmoId(__instance)==launch.Ammo
            &&(__instance.startPosition-launch.Position).sqrMagnitude<.000001f)
            flights[ProjectileFrameRead.Id(__instance)]=new(ProjectileFrameRead.TimeOf(__instance),1,0,null,__instance.startVelocity.magnitude,true);
        if(flights.Count!=0&&Find(__instance,out var armed)&&armed.Fuse is {Remaining:>=0} ticking)
            __0=Math.Min(__0,ticking.Remaining);
        if (bounce.Parent == null || ProjectileFrameRead.Id(__instance) == bounce.Parent.Pointer) return;
        try
        {
            if (ProjectileFrameRead.AmmoId(__instance) != bounce.Data.Pointer) return;
            current = default;
            bool continued = Find(bounce.Parent, out var flight);
            flights.Remove(bounce.Parent.Pointer);
            var fuse = flight.Fuse;
            if (fuse is { } inherited)
                fuse = inherited with { Contact = null };
            else
            {
                // Only a successful vehicle ricochet starts the APHE clock.
                // Other bounces still carry the velocity/penetration loss. An
                // already armed projectile keeps its original deadline above.
                bool aphe=bounce.Data.shellType==ShellType.APHE &&
                    VehicleRicochetPolicy.HitVehicle(bounce.Hit.collider)!=null;
                bool shortFuse=RicochetRules.ShortFuse(bounce.Data.shellType,flight.M1);
                if(aphe||shortFuse||AircraftRocketData.DelayedRicochet(bounce.Data))
                    fuse=new Fuse(Time.time+(shortFuse?RicochetRules.ExplosiveDelay:aphe?ApheDelay:Rbs82Delay),
                        bounce.Data,aphe||shortFuse,Remaining:shortFuse?RicochetRules.ExplosiveDelay:-1,
                        Air:State.Shots.Source(bounce.Parent.Pointer,bounce.Parent.shootTime));
            }
            // The native replacement starts its distance counter at the bounce.
            float distance = flight.PreviousDistance + Vector3.Distance(bounce.Parent.startPosition, bounce.Hit.point);
            float scale = (continued ? flight.PenetrationScale : 1f) *
                RicochetRules.PenetrationRetention(bounce.Data.shellType);
            flights[ProjectileFrameRead.Id(__instance)] = new Flight(ProjectileFrameRead.TimeOf(__instance), scale, distance, fuse,bounce.InitialSpeed,flight.M1);
            __instance.canRicochet=true;
            __instance.canDamage=bounce.Parent.canDamage;
            if(fuse is {Remaining:>=0} tickingFuse)__0=Math.Min(__0,tickingFuse.Remaining);
        }
        catch (Exception e) { Disable(e); }
    }

    private static bool BeforeImpact(BulletInstance __instance, Vector3 __0, float __1, ref BulletData __2, RaycastHit __3,
        out ImpactScope __state)
    {
        __state = new ImpactScope(impact);
        impact = default;
        if (!enabled) return true;
        try
        {
            Flight flight = default;
            bool continued = flights.Count != 0 && Find(__instance, out flight);
            impact = new Impact(ProjectileFrameRead.Id(__instance), continued ? flight.PenetrationScale : 1f, flight.PreviousDistance);
            if(__2.shellType==ShellType.HEAT)
            {
                float angle=Vector3.Angle(-__0,__3.normal);
                if(__instance.TryRichochet(angle,__0,__1,__2,__3,__instance.tracerInstance,__instance.use_tracer))
                {
                    // AP reaches the stock OnHit ricochet-visual branch. Our
                    // early HEAT bounce skips OnHit, so emit that visual here.
                    // This is a pooled particle effect, never a HEAT explosion.
                    HeatBounceEffect(__2,__3);
                    return false;
                }
                impact=impact with{ExplosiveTested=true};
            }
            if (flight.Fuse is not { DelayedOnStop: true } fuse) return true;
            // A secondary hit still applies direct damage. The armed projectile
            // supplies its own blast and configured FX at the fuse deadline.
            var original = fuse.OriginalData;
            if (!quietImpacts.TryGetValue(original.Pointer, out var quiet))
            {
                quiet = ArmorTypePatch.CopyForArmor(original, original.shellType);
                quiet.behaviour = (BulletBehaviour)0;
                quiet.explosionDamage = quiet.explosion_radius = quiet.explosion_penetration = 0;
                quiet.explosion_particle_prefab = "";
                quietImpacts.Add(original.Pointer, quiet);
            }
            flights[ProjectileFrameRead.Id(__instance)] = flight with { Fuse = fuse with { Contact = __3.point } };
            __state = __state with { RestoreData = __instance.bulletData };
            __instance.bulletData = quiet;
            __2 = quiet;
        }
        catch (Exception e) { Disable(e); }
        return true;
    }

    internal static string HeatBounceEffectId(float caliber,bool armor,bool ground=false)=>
        ground||!VehicleRicochetPolicy.DedicatedSound(caliber)?AircraftMgGroundImpact.Stock:
            armor?"explosion_small":"explosion_ricochet";
    private static void HeatBounceEffect(BulletData data,RaycastHit hit)
    {
        try
        {
            var collider=hit.collider;
            var armor=collider?.GetComponentInParent<VehicleDamagablePart>();
            bool vehicleArmor=armor!=null&&armor.armorThickness>0&&collider!.GetComponentInParent<Soldier>()==null;
            bool ground=collider!=null&&(collider.GetComponent<ImpactSpecifier>()?.ImpactType==ImpactType.terrain
                ||collider.GetIl2CppType().FullName=="UnityEngine.TerrainCollider");
            string effect=HeatBounceEffectId(data.caliber,vehicleArmor,ground);
            impact=impact with{Effect=null};
            bool offscreen=data.RenderExplosionIfNotLooking();
            ResourcesManager.PlayImpactEffect(hit.point,Quaternion.LookRotation(hit.normal),effect,
                false,offscreen,"er2fxs",data.GetExplosionrenderDistance(),offscreen,null!);
        }
        catch(Exception e){Report("HEAT ricochet visual unavailable: ",e);}
    }

    private static Exception? EndImpact(BulletInstance __instance, Exception? __exception, ImpactScope __state)
    {
        impact = __state.Previous;
        if (__state.RestoreData != null) __instance.bulletData = __state.RestoreData;
        return __exception;
    }

    private static float ImpactPenetrationScale =>
        enabled && impact.Projectile != IntPtr.Zero ? impact.PenetrationScale : 1f;

    private static void BeforePenetration(ref float __0, out float? __state)
    {
        float scale = ImpactPenetrationScale;
        __state = scale != 1f ? scale : null;
        if (__state.HasValue && penetrationDepth++ == 0) __0 += impact.PreviousDistance;
    }

    private static void AfterPenetration(BulletData __instance,float __0, float? __state, ref float __result)
    {
        // Some ammo curves call their donor's curve. Apply loss to the
        // final curve once, before angle and intervening armor deductions.
        if (__state is not float scale || penetrationDepth != 1) return;
        // The reflected RBS projectile already starts at the reduced speed.
        if(RebuiltBallistics.DirectRocketPen(__instance,out _))return;
        __result *= scale;
    }

    private static Exception? EndPenetration(Exception? __exception, float? __state)
    {
        if (__state.HasValue) penetrationDepth--;
        return __exception;
    }

    private static void BeforeSoftImpact(ref float __1, HitType __4)
    {
        if (__4 != HitType.Projectile) return;
        float scale = ImpactPenetrationScale;
        float before = __1;
        __1 *= scale;
    }

    private static void AfterFrame(BulletInstance __instance, float __0, ref bool __result)
    {
        if (!enabled || flights.Count == 0) return;
        try
        {
            if (!Find(__instance, out var flight)) return;
            if (flight.Fuse is not { } fuse)
            {
                if (__result) flights.Remove(ProjectileFrameRead.Id(__instance));
                return;
            }
            float now = Time.time;
            if(!__result)
            {
                if(fuse.Remaining>=0)
                {
                    fuse=fuse with{Remaining=RicochetRules.AdvanceFuse(fuse.Remaining,__0)};
                    if(fuse.Remaining>0){flights[ProjectileFrameRead.Id(__instance)]=flight with{Fuse=fuse};return;}
                }
                else if(now<fuse.Deadline)return;
            }
            flights.Remove(ProjectileFrameRead.Id(__instance));
            State.Shots.Forget(ProjectileFrameRead.Id(__instance));
            var position = fuse.Contact ?? __instance.curPos;
            if (__result)
            {
                if (!fuse.DelayedOnStop) return;
                if (now >= fuse.Deadline)
                    Detonate(__instance, fuse, position);
                else if (ProjectilesManager.instance is { } manager && manager != null)
                    manager.StartCoroutine(DetonateStopped(__instance, fuse, position, generation).WrapToIl2Cpp());
                return;
            }
            __result = true;
            try { Detonate(__instance, fuse, position); }
            finally { __instance.DestroyFX(); }
        }
        catch (Exception e) { Disable(e); }
    }

    private static IEnumerator DetonateStopped(BulletInstance bullet, Fuse fuse, Vector3 position, int ticket)
    {
        while (enabled && ticket == generation && Time.time < fuse.Deadline) yield return null;
        if (!enabled || ticket != generation) yield break;
        try { Detonate(bullet, fuse, position); }
        catch (Exception e) { Disable(e); }
    }

    private static void Detonate(BulletInstance bullet, Fuse fuse, Vector3 position)
    {
        var data = fuse.OriginalData;
        var previous = AircraftSelfDamage.Projectile;
        var previousFx = AircraftMgGroundImpact.Delayed;
        AircraftMgGroundImpact.Delayed = (bullet,fuse.Air);
        AircraftSelfDamage.Projectile = bullet;
        try
        {
            Explosion.CreateExplosion(position, data.ExplosionMaxDamage, data.explosion_penetration,
                data.explosion_radius, bullet.shooter, null!, HitType.Explosion, bullet.canDamage);
            try
            {
                string effect = string.IsNullOrEmpty(data.explosion_particle_prefab) ? "explosion_small" : data.explosion_particle_prefab;
                bool offscreen = data.RenderExplosionIfNotLooking();
                ResourcesManager.PlayImpactEffect(position, Quaternion.identity, effect,
                    false, offscreen, "er2fxs", data.GetExplosionrenderDistance(), offscreen, null!);
            }
            catch (Exception e) { Report("Ricochet explosion visual unavailable: ", e); }
        }
        finally { AircraftSelfDamage.Projectile = previous; AircraftMgGroundImpact.Delayed = previousFx; }
    }

    private static void Report(string prefix, Exception e)
    {
        if (reported) return;
        reported = true;
        Plugin.Logger.LogWarning(prefix + e);
    }

    private static void Disable(Exception e)
    {
        enabled = false; Clear();
        Report("Ricochet changes disabled: ", e);
    }

    private static void Clear() { flights.Clear();overmatch.Clear(); m1Gun=false;launch=default;current = default; impact = default; generation++; }

    internal static void Shutdown()
    {
        enabled = false; harmony?.UnpatchSelf(); harmony = null; Clear();
        foreach (var data in quietImpacts.Values) FinalAmmoTables.Forget(data.Pointer);
        quietImpacts.Clear();
    }

    private static bool OrdinaryApImpact(BulletData data) => data.shellType == ShellType.AP &&
        (SupportBelt.IsM1A2Apc(data) || string.IsNullOrEmpty(data.explosion_particle_prefab) ||
            data.explosion_particle_prefab.StartsWith(AircraftMgGroundImpact.Stock, StringComparison.OrdinalIgnoreCase));
}
