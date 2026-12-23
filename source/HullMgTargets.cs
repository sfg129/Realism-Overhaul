using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class HullMgTargets
{
    private readonly record struct Mount(IntPtr Owner, bool Limited);
    private static readonly Dictionary<IntPtr, Mount> mounts = new();
    // Bound both retention and retry rate if an otherwise live native target
    // has incomplete internals. This is not a permanent blacklist (pool reuse).
    private static readonly Dictionary<IntPtr, float> rejected = new();
    private static float nextRejectionReport;
    [ThreadStatic] internal static TurretAI? Current;

    internal static bool Applies(TurretAI ai)
    {
        var turret = ai.turret;
        if (turret == null) return false;
        if (mounts.TryGetValue(turret.Pointer, out var cached)) return cached.Limited;
        var gun = turret.TryCast<TurretGun>();
        if (gun == null) return false;
        var owner = gun.rootVehicle ?? gun.GetRootVehicle();
        if (owner == null || gun.weapons == null || gun.weapons.Length == 0) return false;
        string vehicle = GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(owner.name_id) ? owner.gameObject.name : owner.name_id);
        bool limited = !NativeVehicleViews.Is<VehiclePlane>(owner) && !gun.isAA && gun.weapons.Length == 1
            && HullMgPolicy.Matches(vehicle, gun.gameObject.name, gun.weapons[0]?.data?.name ?? "")
            && !HullMgPolicy.ScopedJapanese(vehicle,gun.scopePosition!=null,gun.scopeSprite_id);
        mounts[gun.Pointer] = new(owner.Pointer, limited);
        return limited;
    }
    internal static bool AllowedRaw(TurretAI ai, IntPtr pointer)
    {
        if (pointer == IntPtr.Zero) return false;
        float now = Time.unscaledTime;
        if (rejected.TryGetValue(pointer, out float until) && now < until) return false;
        try
        {
            var turret = ai.turret;
            if (turret == null) return false;
            var actual = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(pointer);
            var sc = Il2CppInterop.Runtime.Il2CppClassPointerStore<Soldier>.NativeClassPtr;
            if (actual != IntPtr.Zero && sc != IntPtr.Zero && (actual == sc || Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_assignable_from(sc, actual)))
            {
                var soldier = Il2CppInterop.Runtime.Runtime.Il2CppObjectPool.Get<Soldier>(pointer);
                if (soldier == null || !soldier.IsAlive || !soldier.gameObject.activeInHierarchy) return false;
                var delta = soldier.GetCenterOfUnit() - turret.GetFirePos();
                return float.IsFinite(delta.sqrMagnitude) && delta.sqrMagnitude <= HullMgPolicy.RangeSquared;
            }
            var vc = Il2CppInterop.Runtime.Il2CppClassPointerStore<Vehicle>.NativeClassPtr;
            if (actual != IntPtr.Zero && vc != IntPtr.Zero && (actual == vc || Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_assignable_from(vc, actual)))
            {
                var veh = Il2CppInterop.Runtime.Runtime.Il2CppObjectPool.Get<Vehicle>(pointer);
                if (veh == null || !veh.gameObject.activeInHierarchy) return false;
                var delta = veh.GetCenterOfUnit() - turret.GetFirePos();
                return float.IsFinite(delta.sqrMagnitude) && delta.sqrMagnitude <= HullMgPolicy.RangeSquared;
            }
            return Allowed(ai, new Spottable(pointer));
        }
        catch
        {
            return Allowed(ai, new Spottable(pointer));
        }
    }
    internal static bool Allowed(TurretAI ai, Spottable? target)
    {
        if (target == null) return false;
        float now = Time.unscaledTime;
        IntPtr pointer=IntPtr.Zero;
        try
        {
            pointer=target.Pointer;
            if (rejected.TryGetValue(pointer, out float until) && now < until) return false;
            var turret = ai.turret;
            if (turret == null) return false;
            // Spottable is an IL2CPP interface: its non-null wrapper does not
            // establish that the backing Unity object still exists.
            var views = RoofTargetTypes.Read(target);
            var component = views.Component;
            if (component == null || !component.gameObject.activeInHierarchy) return false;
            var soldier = views.Soldier;
            if (soldier != null && !soldier.IsAlive) return false;
            var delta = target.GetCenterOfUnit() - turret.GetFirePos();
            return float.IsFinite(delta.sqrMagnitude) && delta.sqrMagnitude <= HullMgPolicy.RangeSquared;
        }
        catch (Exception error)
        {
            if (rejected.Count >= 256) rejected.Clear();
            if(pointer!=IntPtr.Zero)rejected[pointer] = now + 2;
            // Error messages can include native pointers; do not rely on
            // per-message de-duplication to prevent a new log flood.
            if (now >= nextRejectionReport)
            {
                nextRejectionReport = now + 60;
                Compatibility.Report("HullMgTargets", "invalid-target", "RECOVERED",
                    "target rejected; firing blocked; retry delay=2s; " + error.GetType().Name);
            }
            return false;
        }
    }
    // Re-read the live getter on each check. Never cache a firing decision:
    // the target can die or change between selection and trigger dispatch.
    internal static bool CurrentAllowed(TurretAI ai,bool allowEmpty)
    {
        if(NativeVehicleViews.Read(ai,out var raw))
            return raw==IntPtr.Zero?allowEmpty:AllowedRaw(ai,raw);
        var target=ai.CurrentVisibleTarget;
        return target==null?allowEmpty:Allowed(ai,target);
    }
    internal static void ClearDistantTarget(TurretAI ai)
    {
        if (!CurrentAllowed(ai,true))
        { ai.CurrentVisibleTarget = null; ai.targetInWeaponRange = false; }
        // Do not allow a ground support request to bypass the range check.
        if (float.IsFinite(HullMgPolicy.RangeSquared)) ai.supportedSquad = null;
    }
    internal static void Forget(IntPtr owner)
    {
        foreach (var key in mounts.Where(r => r.Value.Owner == owner).Select(r => r.Key).ToArray()) mounts.Remove(key);
    }
}

[HarmonyPatch(typeof(TurretAI), nameof(TurretAI.CanSee))]
internal static class HullMgVisibilityPatch
{
    private static bool Prefix(TurretAI __instance, Spottable __0, ref bool __result)
    {
        if (!HullMgTargets.Applies(__instance) || HullMgTargets.Allowed(__instance, __0)) return true;
        __result = false; return false;
    }
}

[HarmonyPatch(typeof(TurretAI), nameof(TurretAI.FindBestTarget))]
internal static class HullMgSelectionPatch
{
    private static void Postfix(TurretAI __instance)
    {
        if (HullMgTargets.Applies(__instance)) HullMgTargets.ClearDistantTarget(__instance);
    }
}

[HarmonyPatch(typeof(TurretAI), nameof(TurretAI.AutoPilot))]
internal static class HullMgAutopilotPatch
{
    private static void Prefix(TurretAI __instance, ref TurretAI? __state)
    {
        __state = HullMgTargets.Current;
        HullMgTargets.Current = HullMgTargets.Applies(__instance) ? __instance : null;
        if (HullMgTargets.Current != null) HullMgTargets.ClearDistantTarget(__instance);
    }
    private static void Finalizer(TurretAI? __state) => HullMgTargets.Current = __state;
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.SetGunTriggerPressed))]
internal static class HullMgTriggerPatch
{
    private static void Prefix(TurretGun __instance, ref bool __0)
    {
        var ai = HullMgTargets.Current;
        // Scope to the native AI call stack: a player's trigger request never
        // inherits the range limit, even when an AI object remains on the gun.
        if (__0 && ai?.turret?.Pointer == __instance.Pointer && !HullMgTargets.CurrentAllowed(ai,float.IsPositiveInfinity(HullMgPolicy.RangeSquared))) __0 = false;
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class HullMgCleanupPatch
{
    private static void Prefix(Vehicle __instance) => HullMgTargets.Forget(__instance.Pointer);
}
