using Corvostudio.Weapons;
using HarmonyLib;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ERRFO;

// Use the native ray, damage, ricochet and lifetime code. Only continue a ray
// after a soft target has received its normal hit and left a layer in reserve.
internal static class ProjectilePassThrough
{
    internal struct Progress
    {
        internal float ShotTime,Travel;
        internal int Spent;
        internal ProjectilePassMotion? Motion;
    }

    internal struct Frame
    {
        internal BulletInstance? Bullet;
        internal IntPtr BulletPointer,Ammo;
        internal int Layers;
        internal Progress Flight;
        internal float Start,End,HitTime;
        internal bool Queried,Hitting,Intermediate,StopOnHit,Abort;
    }

    internal readonly record struct HitScope(bool Entered, bool Hitting, bool Ricochet);
    private const int MaxQueries = 128;
    [ThreadStatic] private static Frame current;
    [ThreadStatic] private static int queryDepth;
    private static readonly Dictionary<IntPtr, Progress> flights = new();
    private static readonly Dictionary<IntPtr, int> ammunition = new();
    private static readonly HashSet<IntPtr> antiTankRounds = new(),heavyMachineGunRounds = new(),rockets = new();
    private static Harmony? harmony;
    private static bool enabled,warned;

    internal static void Initialize()
    {
        if (enabled) return;
        foreach (string id in new[] { "12mm", "792x107mm", "145x114mm_rus", "cal55_boys", "errfo_ground_boys", "errfo_ground_type97_at" })
            if (MappedResources.bullets.TryGetValue(id, out var data) && data != null) antiTankRounds.Add(data.Pointer);
        foreach (string id in PenetrationPolicy.HeavyMachineGuns.Keys.Append("15mm_besa"))
            if (MappedResources.bullets.TryGetValue(id, out var data) && data != null) heavyMachineGunRounds.Add(data.Pointer);
        foreach (var pair in MappedResources.bullets)
        {
            if (pair.Value != null && (pair.Key.Contains("rocket", StringComparison.OrdinalIgnoreCase)
                || AircraftRocketData.AmmoName(pair.Value) != null)) rockets.Add(pair.Value.Pointer);
        }

        var h = new Harmony(Plugin.Id + ".projectilepass");
        try
        {
            void Patch(string native, string? before = null, string? after = null, string? final = null)
                => h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), native),
                    prefix: before == null ? null : new HarmonyMethod(typeof(ProjectilePassThrough), before) { priority = Priority.First },
                    postfix: after == null ? null : new HarmonyMethod(typeof(ProjectilePassThrough), after) { priority = Priority.First },
                    finalizer: final == null ? null : new HarmonyMethod(typeof(ProjectilePassThrough), final));

            Patch(nameof(BulletInstance.ProcessFrame), nameof(BeforeFrame), nameof(AfterFrame), nameof(EndFrame));
            Patch(nameof(BulletInstance.ProcessPosition), after: nameof(AfterPosition));
            Patch(nameof(BulletInstance.RaycastAll), after: nameof(AfterRaycast));
            Patch(nameof(BulletInstance.OnHit), nameof(BeforeHit), final: nameof(EndHit));
            Patch(nameof(BulletInstance.DestroyFX), nameof(KeepTracer));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletData), nameof(BulletData.CalculateMmPenetrationWithFallof)),
                postfix: new HarmonyMethod(typeof(ProjectilePassThrough), nameof(AfterPenetration)) { priority = Priority.Low });
            // Native soft impacts read the raw mm field instead of calling the
            // distance/armour curve. Adjust their argument in the hit scope.
            var softHit = new HarmonyMethod(typeof(ProjectilePassThrough), nameof(BeforeSoftHit));
            h.Patch(AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.HitPart)), prefix: softHit);
            h.Patch(AccessTools.DeclaredMethod(typeof(BuildingImpact), nameof(BuildingImpact.HitPart)), prefix: softHit);
            h.Patch(AccessTools.DeclaredMethod(typeof(ProjectilesManager), nameof(ProjectilesManager.Awake)),
                prefix: new HarmonyMethod(typeof(ProjectilePassThrough), nameof(ClearFlights)));
            harmony = h;
            enabled = true;
        }
        catch
        {
            h.UnpatchSelf();
            throw;
        }
    }

    internal static bool IsRocket(BulletData data)
        =>rockets.Contains(data.Pointer)||AircraftRocketData.AmmoName(data)!=null;

    private static int Layers(BulletData data,IntPtr pointer)
    {
        if (ammunition.TryGetValue(pointer, out int layers)) return layers;
        bool pureAp = data.shellType == ShellType.AP;
        if (pureAp && data.caliber >= 10 && data.caliber <= 155)
        {
            string name = FinalAmmoTables.Find(data, out var rule) ? rule.Name : AmmoDetailNames.Name(data) ?? "AP";
            bool rocket = IsRocket(data);
            var source = AircraftMuzzleVelocity.SourcePointer(pointer);
            bool antiTank = antiTankRounds.Contains(pointer) || antiTankRounds.Contains(source);
            layers = ProjectilePassPolicy.Layers(data.caliber, pureAp, rocket, antiTank, heavyMachineGunRounds.Contains(source), name);
        }
        ammunition[pointer] = layers;
        return layers;
    }

    private static void BeforeFrame(BulletInstance __instance, float __0, out Frame __state)
    {
        __state = current;
        current = default;
        if (!enabled) return;
        // This fast rejection is local to cover penetration. It never skips
        // the original ProcessFrame, the first hit, drag, fuses or ricochet.
        var ammoPointer=ProjectileFrameRead.AmmoId(__instance);
        if(ammoPointer==IntPtr.Zero)return;
        if(!ammunition.TryGetValue(ammoPointer,out int layers))
        {
            if(__instance.bulletData is not { } ammo)return;
            ammoPointer=ammo.Pointer;
            layers=Layers(ammo,ammoPointer);
        }
        if(layers==0)return;
        var pointer = ProjectileFrameRead.Id(__instance);
        float shotTime = ProjectileFrameRead.TimeOf(__instance);
        bool existing = flights.TryGetValue(pointer, out var flight) && flight.ShotTime == shotTime;
        if (!existing)
        {
            flight = new Progress { ShotTime = shotTime };
            // Native ricochet creates its replacement inside the parent hit.
            // Its launch velocity already includes the earlier material loss.
            if (__state.Hitting && __state.BulletPointer != pointer && __state.Ammo == ammoPointer)
            {
                flight.Travel = __state.Flight.Travel;
                flight.Spent = __state.Flight.Spent;
                if (__state.Flight.Motion is { } parent) flight.Motion = CreateMotion(__instance, parent);
            }
        }

        current = new Frame
        {
            Bullet = __instance, BulletPointer = pointer, Ammo = ammoPointer, Layers = layers,
            Flight = flight, Start = Math.Max(0, __instance.nextUpdate - shotTime),
            End = Time.time - shotTime + __0, HitTime = float.NaN
        };
    }

    private static ProjectilePassMotion CreateMotion(BulletInstance bullet, ProjectilePassMotion? parent = null)
    {
        var velocity = bullet.startVelocity;
        if(RebuiltBallistics.Motion(bullet) is {} drag)return new(velocity,Vector3.zero,parent,drag);
        var gravity = (bullet.ProcessPosition(1f) - bullet.startPosition - velocity) * 2f;
        return new(velocity, gravity, parent);
    }

    private static void AfterPosition(BulletInstance __instance, float __0, ref Vector3 __result)
    {
        if (current.Flight.Motion is { UsesDrag:false } motion && ProjectileFrameRead.Same(__instance,current.BulletPointer))
            __result += motion.Offset(__0);
    }

    private static void AfterFrame(BulletInstance __instance, ref bool __result)
    {
        if (!ProjectileFrameRead.Same(__instance,current.BulletPointer)) return;
        if (current.Abort)
        {
            __instance.DestroyFX();
            __result = true;
        }
        if (__result)
        {
            flights.Remove(current.BulletPointer);
            return;
        }
        if (current.Queried || current.Flight.Travel > 0)
            flights[current.BulletPointer] = current.Flight;
        if (current.Queried && current.Flight.Motion is { } motion)
            __instance.curVelocity = motion.Velocity(current.End);
    }

    private static Exception? EndFrame(Exception? __exception, Frame __state)
    {
        if (__exception != null && current.Bullet != null) flights.Remove(current.BulletPointer);
        current = __state;
        return __exception;
    }

    private static void AfterRaycast(BulletInstance __instance, Vector3 __0, Vector3 __1, ref RaycastHit __2,
        float __3, ref bool __result)
    {
        if (queryDepth > 0 || !ProjectileFrameRead.Same(__instance,current.BulletPointer) || current.Queried) return;
        current.Queried = true;
        // The original call has already performed the ordinary native raycast.
        // Empty flights only add its step length and never query again.
        if (!__result)
        {
            current.Flight.Travel += __3;
            return;
        }

        var from = __0;
        var direction = __1.normalized;
        float distance = __3,start = current.Start;
        bool appliedHit = false;
        try
        {
            for (int attempts = 0; attempts < MaxQueries; attempts++)
            {
                if (!__result)
                {
                    current.Flight.Travel += distance;
                    return;
                }
                float step = Math.Clamp(Vector3.Dot(__2.point - from, direction), 0, distance);
                current.Flight.Travel += step;
                float fraction = distance > 0 ? step / distance : 0;
                float time = start + (current.End - start) * fraction;
                current.HitTime = time;

                var collider = __2.collider;
                var target = collider != null ? ProjectilePassCover.Identify(collider) : default;
                if (target.Layers == 0) return;
                var motion = current.Flight.Motion;
                if (motion == null || !motion.Passed.Contains(target))
                {
                    int remaining = ProjectilePassPolicy.Remaining(current.Layers, current.Flight.Spent, current.Flight.Travel);
                    if (remaining <= target.Layers)
                    {
                        // Let the native hit take effect once, at the incoming
                        // strength. This target cannot be exited by the round.
                        current.StopOnHit = true;
                        return;
                    }

                    motion ??= current.Flight.Motion = CreateMotion(__instance);
                    appliedHit = true;
                    current.Intermediate = true;
                    try { __instance.OnHit(direction, motion.Velocity(time).magnitude, __instance.bulletData, __2); }
                    finally { current.Intermediate = false; }
                    motion.Passed.Add(target);
                    int previous = current.Flight.Spent;
                    current.Flight.Spent += target.Layers;
                    motion.Slow(time, previous, current.Flight.Spent);
                }

                var end = __instance.ProcessPosition(current.End);
                var remainder = end - __2.point;
                float length = remainder.magnitude;
                __instance.curPos = end;
                __result = false;
                if (length <= .0001f) return;
                direction = remainder / length;
                float epsilon = Math.Min(.002f, length);
                from = __2.point + direction * epsilon;
                distance = length - epsilon;
                current.Flight.Travel += epsilon;
                if (distance <= .0001f) return;
                start = time + (current.End - time) * (epsilon / length);
                queryDepth++;
                try { __result = ContinueQuery(__instance, from, direction, out __2, distance); }
                finally { queryDepth--; }
            }
            throw new InvalidOperationException("Soft cover ray query budget exceeded");
        }
        catch (Exception error)
        {
            // Continuing after a partial native hit could apply that hit twice.
            // A failure before the first hit leaves the native result in place.
            if (appliedHit || !__result)
            {
                current.Abort = true;
                __result = false;
            }
            if (!warned)
            {
                warned = true;
                Plugin.Logger.LogWarning("Projectile pass-through fell back after a collision query failed: " + error);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ContinueQuery(BulletInstance bullet, Vector3 origin, Vector3 direction, out RaycastHit hit, float distance)
        => bullet.RaycastAll(origin, direction, out hit, distance, 0);

    private static void BeforeHit(BulletInstance __instance, ref Vector3 __0, ref float __1, RaycastHit __3, out HitScope __state)
    {
        __state = default;
        if (!ProjectileFrameRead.Same(__instance,current.BulletPointer)) return;
        __state = new(true, current.Hitting, __instance.canRicochet);
        current.Hitting = true;
        if (current.Intermediate || current.StopOnHit) __instance.canRicochet = false;
        if (current.Flight.Motion is not { } motion) return;
        // The earlier rebuilt hit hook already resolved contact time, world
        // direction and target-relative speed for this particular collider.
        if (motion.UsesDrag && RebuiltBallistics.Motion(__instance) is {AirGun:true}) return;
        float time = float.IsFinite(current.HitTime) ? current.HitTime : current.End;
        var velocity = motion.HitVelocity(time);
        __instance.curPos = __3.point;
        __instance.curVelocity = velocity;
        __0 = velocity.normalized;
        __1 = velocity.magnitude;
    }

    private static Exception? EndHit(BulletInstance __instance, Exception? __exception, HitScope __state)
    {
        if (__state.Entered)
        {
            current.Hitting = __state.Hitting;
            __instance.canRicochet = __state.Ricochet;
        }
        return __exception;
    }

    private static void AfterPenetration(BulletData __instance, ref float __result)
    {
        if (current.Hitting && current.Flight.Spent != 0 && current.Ammo == __instance.Pointer)
            __result *= ProjectilePassPolicy.Retained(current.Flight.Spent);
    }

    private static void BeforeSoftHit(ref float __1, HitType __4)
    {
        if (__4 == HitType.Projectile && current.Hitting && current.Flight.Spent != 0)
            __1 *= ProjectilePassPolicy.Retained(current.Flight.Spent);
    }

    

    private static bool KeepTracer(BulletInstance __instance) =>
        !current.Intermediate || !ProjectileFrameRead.Same(__instance,current.BulletPointer);

    private static void ClearFlights()
    {
        ammunition.Clear();
        State.Shots.ReleaseViews();
        flights.Clear();
        ProjectilePassCover.Clear();
        current = default;
        queryDepth = 0;
    }

    internal static void Shutdown()
    {
        enabled = false;
        harmony?.UnpatchSelf();
        harmony = null;
        ClearFlights();
        antiTankRounds.Clear();
        heavyMachineGunRounds.Clear();
        rockets.Clear();
        warned = false;
    }
}
