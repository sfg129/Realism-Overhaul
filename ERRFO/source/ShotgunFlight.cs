using Corvostudio.Weapons;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class ShotgunFlight
{
    internal readonly record struct GunScope(bool Active, string? Id);
    internal readonly record struct Launch(IntPtr Ammo, Vector3 Position, Vector3 Aim, float HalfDegrees);
    internal readonly record struct Frame(IntPtr Bullet, ShotgunSpreadMotion? Motion);
    [ThreadStatic] private static bool gun;
    [ThreadStatic] private static string? gunId;
    [ThreadStatic] private static Launch launch;
    [ThreadStatic] private static Frame current;
    private static readonly Dictionary<IntPtr, ShotgunSpreadMotion> flights = new();
    private static Harmony? harmony;
    private static bool enabled,reported;

    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Plugin.Id + ".shotgunflight");
        try
        {
            foreach (var name in new[] { nameof(Projectile.Shoot), nameof(Projectile.FakeShoot) })
                h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), name),
                    prefix: new HarmonyMethod(typeof(ShotgunFlight), nameof(BeforeShot)),
                    finalizer: new HarmonyMethod(typeof(ShotgunFlight), nameof(EndShot)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.ProcessFrame)),
                prefix: new HarmonyMethod(typeof(ShotgunFlight), nameof(BeforeFrame)),
                postfix: new HarmonyMethod(typeof(ShotgunFlight), nameof(AfterFrame)),
                finalizer: new HarmonyMethod(typeof(ShotgunFlight), nameof(EndFrame)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.ProcessPosition)),
                postfix: new HarmonyMethod(typeof(ShotgunFlight), nameof(AfterPosition)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ProjectilesManager), nameof(ProjectilesManager.Awake)),
                prefix: new HarmonyMethod(typeof(ShotgunFlight), nameof(Clear)));
            harmony = h; enabled = true; reported = false;
        }
        catch { h.UnpatchSelf(); Clear(); throw; }
    }

    internal static GunScope BeginGun(GenericGun weapon)
    {
        var previous = new GunScope(gun, gunId);
        gun = enabled && ShotgunChanges.Ready && ShotgunChanges.Matches(weapon.item_id);
        gunId = gun ? weapon.item_id : null;
        return previous;
    }
    internal static void EndGun(GunScope previous) { gun = previous.Active; gunId = previous.Id; }

    private static void BeforeShot(Vector3 __0, Vector3 __1, float __2, float __3, BulletData __4, Soldier __6,
        System.Reflection.MethodBase __originalMethod, out Launch __state)
    {
        __state = launch; launch = default;
        if (enabled && gun && __4 != null && __4.Pointer == ShotgunChanges.Ammo)
            launch = new(__4.Pointer, __0, __1, __3);
    }
    private static Exception? EndShot(Exception? __exception, Launch __state)
    { launch = __state; return __exception; }

    private static bool Find(BulletInstance bullet, out ShotgunSpreadMotion? motion)
    {
        motion = null;
        if (flights.Count == 0 || !flights.TryGetValue(ProjectileFrameRead.Id(bullet), out motion)) return false;
        if (motion.ShotTime == ProjectileFrameRead.TimeOf(bullet)) return true;
        flights.Remove(ProjectileFrameRead.Id(bullet)); motion = null; return false;
    }
    private static void BeforeFrame(BulletInstance __instance, out Frame __state)
    {
        __state = current; current = default;
        // Most frames have no live shotgun pellets. Avoid native field access,
        // scanning activeBullets, or allocating anything on that common path.
        if (!enabled || (flights.Count == 0 && launch.Ammo == IntPtr.Zero)) return;
        try
        {
            if (!Find(__instance, out var motion) && launch.Ammo != IntPtr.Zero && __state.Motion == null
                && ProjectileFrameRead.AmmoId(__instance) == launch.Ammo
                && (__instance.startPosition - launch.Position).sqrMagnitude < .000001f)
            {
                // The constructor enters its first ProcessFrame before the
                // bullet is added to activeBullets: cover point-blank hits too.
                motion = new(ProjectileFrameRead.TimeOf(__instance), __instance.startVelocity, launch.Aim, launch.HalfDegrees);
                flights[ProjectileFrameRead.Id(__instance)] = motion;
            }
            if (motion != null) current = new(ProjectileFrameRead.Id(__instance), motion);
        }
        catch (Exception e)
        {
            flights.Remove(ProjectileFrameRead.Id(__instance));
            if (!reported) { reported = true; Compatibility.Error("ShotgunFlight", "launch", e); }
        }
    }
    private static void AfterPosition(BulletInstance __instance, float __0, ref Vector3 __result)
    {
        if (!enabled) return;
        if (current.Motion is { } motion && current.Bullet == ProjectileFrameRead.Id(__instance))
        {
            __result += motion.Offset(__0);
        }
        else if (Find(__instance, out var outside) && outside != null)
            __result += outside.Offset(__0);
    }
    private static void AfterFrame(BulletInstance __instance, bool __result)
    {
        if (__result && flights.Count != 0) flights.Remove(ProjectileFrameRead.Id(__instance));
    }
    
    private static Exception? EndFrame(BulletInstance __instance, Exception? __exception, Frame __state)
    {
        if (__exception != null && flights.Count != 0) flights.Remove(ProjectileFrameRead.Id(__instance));
        current = __state; return __exception;
    }
    private static void Clear()
    { flights.Clear(); launch = default; current = default; gun = false; gunId = null; }
    internal static void Shutdown()
    { enabled = false; harmony?.UnpatchSelf(); harmony = null; Clear(); }
}
