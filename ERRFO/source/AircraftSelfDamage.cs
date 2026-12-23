using HarmonyLib;
using Corvostudio.Weapons;

namespace ERRFO;

internal static class AircraftSelfDamage
{
    // No Unity calls or allocation per projectile frame. Resolve the shooter
    // only when a hit/blast actually needs its ownership checked.
    [ThreadStatic] internal static BulletInstance? Projectile;

    // BulletInstance.<OnHit>b__0 actually calls CreateExplosion from the
    // pooled FX callback. It can run after FlightPatch has forgotten the shot,
    // or inside a different shot. Do not retain the pooled ImpactContext.
    internal static void InvokeImpact(BulletInstance bullet,AirImpactSource source,
        UnityEngine.GameObject effect,Il2CppSystem.Action<UnityEngine.GameObject> callback)
    {
        var prior=Projectile;
        var delayed=AircraftMgGroundImpact.Delayed;
        Projectile=bullet;
        AircraftMgGroundImpact.Delayed=(bullet,source);
        try
        {
#if AIR_DECISIONS
            if(callbackSamples<6 && prior is null)
            {
                callbackSamples++;
                try { Plugin.Logger.LogInfo("Aircraft gun blast callback restored after projectile scope, source="+source.LaunchPlane); } catch { }
            }
#endif
            callback.Invoke(effect);
        }
        finally { AircraftMgGroundImpact.Delayed=delayed; Projectile=prior; }
    }
#if AIR_DECISIONS
    private static int callbackSamples;
#endif

    internal static Vehicle? Occupied(Soldier? soldier)
    {
        if(soldier==null)return null;
        var v=soldier.GetCurrentVehicle();
        if(v!=null)return v;
        var seat=soldier.currentVehicleSeat;
        return seat!=null && seat.unitSet?.Pointer==soldier.Pointer ? seat.GetSeatVehicle() : null;
    }

    // A nested fuel/vehicle blast owns its own context, even when the enclosing
    // projectile is still on the stack. Never inherit a projectile exemption there.
    internal static IntPtr DamageOwner()
        => AircraftProtection.Blast?.ImmuneAircraft ?? AircraftMgGroundImpact.CurrentSource().LaunchPlane;

    internal static bool IsOwnAircraft(Vehicle? target,Soldier? shooter)
    {
        if(target==null)return false;
        var owner=DamageOwner();
        if(owner!=IntPtr.Zero || AircraftProtection.Blast!=null)return target.Pointer==owner;
        return NativeVehicleViews.Is<VehiclePlane>(target) && Occupied(shooter)?.Pointer==target.Pointer;
    }

    internal static bool ProtectCrew(BodyPart part)
    {
        var owner=DamageOwner();
        return owner!=IntPtr.Zero && Occupied(part.unit?.TryCast<Soldier>())?.Pointer==owner;
    }

    internal static IntPtr ExplosionOwner(Soldier? responsible)
    {
        var bullet = Projectile;
        // Native defensive gun calls can have no responsible soldier. Use
        // the actual mount recorded when this specific round was created.
        var source=AircraftMgGroundImpact.CurrentSource();
        if(source.LaunchPlane!=IntPtr.Zero)
        {
            if(responsible!=null && bullet?.shooter is {} firedBy && firedBy.Pointer!=responsible.Pointer
                && Occupied(responsible)?.Pointer!=source.LaunchPlane)
                return IntPtr.Zero;
            return source.LaunchPlane;
        }
        if(bullet is null || (responsible!=null && bullet.shooter?.Pointer!=responsible.Pointer))return IntPtr.Zero;
        var plane = Occupied(bullet.shooter) is {} rv ? NativeVehicleViews.As<VehiclePlane>(rv) : null;
        return plane == null ? IntPtr.Zero : plane.Pointer;
    }
}

// Native internal hits may debit the airframe directly. Restrict the
// fallback to the exact launch vehicle; collisions and unrelated blasts
// outside this shot have no owner.
[HarmonyPatch]
internal static class AircraftOwnVitalDamage
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(MovableVehicle),nameof(MovableVehicle.DamageHull));
        yield return AccessTools.DeclaredMethod(typeof(VehiclePlane),nameof(VehiclePlane.DamageEngine));
        yield return AccessTools.DeclaredMethod(typeof(VehiclePlane),nameof(VehiclePlane.DamageFuelTank));
        yield return AccessTools.DeclaredMethod(typeof(VehiclePlane),nameof(VehiclePlane.DamageTracks));
    }
    private static bool Prefix(MovableVehicle __instance,ref bool __result)
    {
        var owner=AircraftSelfDamage.DamageOwner();
        if(owner==IntPtr.Zero || owner!=__instance.Pointer)return true;
        __result=false;
        return false;
    }
}

// Native gun hits and detachable damage can bypass TryPenetrateArmor.
[HarmonyPatch]
internal static class AircraftOwnPartDamage
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.HitPart));
        yield return AccessTools.DeclaredMethod(typeof(VehicleDamagableDetachablePart),nameof(VehicleDamagableDetachablePart.Damage));
    }
    private static bool Prefix(VehicleDamagablePart __instance,ref bool __result)
    {
        var owner=AircraftSelfDamage.DamageOwner();
        if(owner==IntPtr.Zero || __instance.rootVeh?.Pointer!=owner)return true;
        __result=false;
        return false;
    }
}

[HarmonyPatch(typeof(VehicleDamageableWheelPart),nameof(VehicleDamageableWheelPart.TryDamageWithExplosion))]
internal static class AircraftOwnWheelBlast
{
    private static bool Prefix(VehicleDamageableWheelPart __instance)
        => AircraftProtection.Blast is not { } blast || blast.ImmuneAircraft==IntPtr.Zero
            || __instance.rootVeh?.Pointer!=blast.ImmuneAircraft;
}

[HarmonyPatch(typeof(BulletInstance), nameof(BulletInstance.ProcessFrame))]
internal static class AircraftProjectileOwnership
{
    // Native projectile explosions occur in ProcessFrame AFTER OnHit returns.
    // A stack scope also covers synchronous ricochet children and delayed fuses.
    internal readonly record struct State(BulletInstance? Previous);
    private static void Prefix(BulletInstance __instance, out State __state)
    { __state = new(AircraftSelfDamage.Projectile); AircraftSelfDamage.Projectile = __instance; }
    private static Exception? Finalizer(Exception? __exception, State __state)
    { AircraftSelfDamage.Projectile = __state.Previous; return __exception; }
}
