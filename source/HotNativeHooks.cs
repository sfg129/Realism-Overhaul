using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;

namespace ERRFO;

// Replaces the hottest sparse Harmony patches on IL2CPP methods with raw native
// detours so untouched instances/frames skip ReversePInvoke DMD overhead and
// Il2CppObjectPool lookups. Each target installs independently; any failure
// leaves its Harmony patches untouched for Compatibility.Install.
internal static unsafe class HotNativeHooks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Void0(IntPtr self, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Void1(IntPtr self, IntPtr a, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte Bool0(IntPtr self, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte Bool1(IntPtr self, IntPtr a, IntPtr method);

    private static readonly List<INativeDetour> detours = new();
    private static readonly List<Delegate> roots = new();
    private static readonly HashSet<string> replaced = new(StringComparer.Ordinal);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float Float0(IntPtr self, IntPtr method);
    private static Float0? origTraverseSpeed;
    private static Void0? origApplyRotation;
    private static Void1? origAutoPilot;
    private static Bool1? origCanSee;
    private static Bool0? origIsFireTime;

    private const byte AiRear = 1, AiHull = 2, AiRoofFire = 4, AiRoofGunner = 8;
    private static readonly Dictionary<IntPtr, byte> aiFlags = new();

    internal static bool IsReplaced(string patchClassName) => replaced.Contains(patchClassName);
    internal static bool ApplyRotationHooked => origApplyRotation != null;
    internal static void InvalidateAi() { aiFlags.Clear(); AircraftRearTargets.Clear(); }

    private static IntPtr ResolveMethod(Type type, IntPtr klass, string name, int paramCount, Type returnType, params Type[] paramTypes)
    {
        if (klass == IntPtr.Zero) return IntPtr.Zero;
        const BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var m = type.GetMethod(name, bf, null, paramTypes, null);
        if (m == null || m.IsStatic || m.ReturnType != returnType) return IntPtr.Zero;
        if (HarmonyLib.Harmony.GetPatchInfo(m) is { } patchInfo && patchInfo.Owners.Count > 0) return IntPtr.Zero;
        RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        var info = IL2CPP.il2cpp_class_get_method_from_name(klass, name, paramCount);
        if (info == IntPtr.Zero || IL2CPP.il2cpp_method_get_class(info) != klass) return IntPtr.Zero;
        return UnityVersionHandler.Wrap((Il2CppMethodInfo*)info).MethodPointer;
    }

    private static bool TryInstall<T>(string label, IntPtr ptr, T callback, out T? original, params string[] patchNames) where T : Delegate
    {
        original = null;
        if (ptr == IntPtr.Zero)
        {
            Compatibility.Report("HotNativeHooks", label, "HARMONY_RETAINED", "method pointer unavailable");
            return false;
        }
        try
        {
            var detour = INativeDetour.CreateAndApply(ptr, callback, out T orig);
            detours.Add(detour);
            roots.Add(callback);
            original = orig;
            foreach (var p in patchNames)
            {
                replaced.Add(p);
                Compatibility.RegisterHook(p);
            }
            Compatibility.Report("HotNativeHooks", label, "APPLIED", $"native detour; replaced {patchNames.Length} Harmony patch(es)");
            return true;
        }
        catch (Exception e)
        {
            Compatibility.Report("HotNativeHooks", label, "HARMONY_RETAINED", e.GetType().Name + ": " + e.Message);
            return false;
        }
    }

    internal static void Initialize()
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return;
        if (WorkshopAiIsolation.Enabled)
        {
            Compatibility.Report("HotNativeHooks", "summary", "HARMONY_RETAINED", "WorkshopAiIsolation enabled; skipping native detours to avoid overlap");
            return;
        }
        int ok = 0;

        // Vehicle.Update / FixedUpdate are patched by PerformanceProbe's Harmony
        // capture; keep them on Harmony to avoid overlapping native detours.

        if (TryInstall<Void0>("Turret.ApplyRotation",
            ResolveMethod(typeof(Turret), Il2CppClassPointerStore<Turret>.NativeClassPtr, "ApplyRotation", 0, typeof(void)),
            OnApplyRotation, out origApplyRotation,
            "GermanRoofTraverse", "MixedAaCabRotation", "NestedTurretRotation", "OpenMountTraverseRotation", "RearDeckAimBoundary", "ShermanStabilizerRotationPatch")) ok++;

        if (TryInstall<Float0>("Turret.GetTurretRotationSpeed",
            ResolveMethod(typeof(Turret), Il2CppClassPointerStore<Turret>.NativeClassPtr, nameof(Turret.GetTurretRotationSpeed), 0, typeof(float)),
            OnTraverseSpeed, out origTraverseSpeed, nameof(GroundTraverseSpeedPatch))) ok++;

        if (TryInstall<Void1>("TurretAI.AutoPilot",
            ResolveMethod(typeof(TurretAI), Il2CppClassPointerStore<TurretAI>.NativeClassPtr, "AutoPilot", 1, typeof(void), typeof(Soldier)),
            OnAutoPilot, out origAutoPilot,
            "AircraftRearAutopilotPatch", "HullMgAutopilotPatch", "RoofFirePilot", "RoofAiPilot", "RebuiltBallisticAutoPilot")) ok++;

        if (TryInstall<Bool1>("TurretAI.CanSee",
            ResolveMethod(typeof(TurretAI), Il2CppClassPointerStore<TurretAI>.NativeClassPtr, "CanSee", 1, typeof(bool), typeof(Spottable)),
            OnCanSee, out origCanSee,
            "AircraftRearVisibilityPatch", "HullMgVisibilityPatch")) ok++;

        if (TryInstall<Bool0>("TurretAI.IsFireTime",
            ResolveMethod(typeof(TurretAI), Il2CppClassPointerStore<TurretAI>.NativeClassPtr, "IsFireTime", 0, typeof(bool)),
            OnIsFireTime, out origIsFireTime,
            "RoofFireWindow")) ok++;

        // TurretGun.SetGunTriggerPressed is dynamically patched by RearDeckFireScope
        // and AircraftGroundAttack; keep it on Harmony to avoid overlapping detours.

        Compatibility.Report("HotNativeHooks", "summary", ok > 0 ? "READY" : "HARMONY_RETAINED",
            $"targets={ok}/5; replaced={replaced.Count}");
    }

    internal static void Shutdown()
    {
        for (int i = detours.Count - 1; i >= 0; i--) detours[i].Dispose();
        detours.Clear();
        roots.Clear();
        origTraverseSpeed = null;
        origApplyRotation = null;
        replaced.Clear();
        aiFlags.Clear();
    }

    private static float OnTraverseSpeed(IntPtr self, IntPtr method) =>
        GroundTurretTraverse.TryRate(self, out var rate) ? rate.Yaw : origTraverseSpeed!(self, method);

    private static void OnApplyRotation(IntPtr self, IntPtr method)
    {
        VehicleMotionFrames.NotifyTurretRotation(self);
        bool german = M4RoofGun.HasGerman(self);
        bool mixed = MixedAaCabClearance.Has(self);
        bool nested = NestedTurretTraverse.HasParent(self);
        bool open = OpenMountTraverse.Has(self);
        bool rear = RearDeckGun.Has(self);
        bool stab = ShermanStabilizer.NeedsTick(self);
        if (!(german | mixed | nested | open | rear | stab) && !GroundTurretTraverse.Has(self))
        {
            origApplyRotation!(self, method);
            return;
        }
        OnApplyRotationSlow(self, method, german, mixed, nested, open, rear, stab);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OnApplyRotationSlow(IntPtr self, IntPtr method, bool german, bool mixed, bool nested, bool open, bool rear, bool stab)
    {
        var turret = Il2CppObjectPool.Get<Turret>(self);
        (bool Changed, float Yaw, float Pitch) mixedState = default;
        NestedTurretTraverse.RotationState nestedState = default;
        if (mixed) MixedAaCabClearance.Before(turret, out mixedState);
        if (open) OpenMountTraverse.Before(turret);
        if (rear) RearDeckAim.Validate(turret);
        if (german) M4RoofGun.LimitGerman(turret);
        if (nested) nestedState = NestedTurretTraverse.Before(turret);
        if (stab) ShermanStabilizer.TickTurret(turret);
        var request = GroundTurretTraverse.Before(turret);
        try { origApplyRotation!(self, method); }
        finally { request.Restore(); }
        if (nested) NestedTurretTraverse.After(turret, nestedState);
        if (mixed) MixedAaCabClearance.After(turret, mixedState);
        if (open) OpenMountTraverse.After(turret);
        if (german) M4RoofGun.UpdateGermanRail(turret);
    }

    private static byte GetOrComputeAiMask(IntPtr self, out TurretAI? ai)
    {
        ai = null;
        if (aiFlags.TryGetValue(self, out byte mask)) return mask;
        if (self == IntPtr.Zero) return 0;
        ai = Il2CppObjectPool.Get<TurretAI>(self);
        if (ai == null) return 0;
        var turret = ai.turret;
        if (turret == null) return 0; // Do not cache until turret is assigned.
        mask = 0;
        if (AircraftRearTargets.Applies(ai)) mask |= AiRear;
        if (HullMgTargets.Applies(ai)) mask |= AiHull;
        if (RoofFireControl.Owns(turret)) mask |= AiRoofFire;
        if (RoofGunnerAI.For(turret) != null) mask |= AiRoofGunner;
        if (aiFlags.Count >= 4096) aiFlags.Clear();
        aiFlags[self] = mask;
        return mask;
    }

    private static void OnAutoPilot(IntPtr self, IntPtr soldier, IntPtr method)
    {
        if (aiFlags.TryGetValue(self, out byte mask) && mask == 0 && !NativeRoofCover.HasAny && HullMgTargets.Current is null && RebuiltBallistics.TryFastSkipAi(self))
        {
            origAutoPilot!(self, soldier, method);
            return;
        }
        OnAutoPilotSlow(self, soldier, method);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OnAutoPilotSlow(IntPtr self, IntPtr soldier, IntPtr method)
    {
        byte mask = GetOrComputeAiMask(self, out var ai);
        bool coverAny = NativeRoofCover.HasAny;
        var prevHull = HullMgTargets.Current;
        bool skipAim = RebuiltBallistics.TryFastSkipAi(self);
        if (mask == 0 && !coverAny && prevHull is null && skipAim)
        {
            origAutoPilot!(self, soldier, method);
            return;
        }
        ai ??= Il2CppObjectPool.Get<TurretAI>(self);
        if (ai == null)
        {
            origAutoPilot!(self, soldier, method);
            return;
        }
        object? aimState = null;
        bool enteredAim = false;
        try
        {
            if (!skipAim) { RebuiltBallistics.EnterAi(ai, out aimState); enteredAim = true; }
            if ((mask & AiRear) != 0) AircraftRearTargets.ClearGroundTarget(ai);
            HullMgTargets.Current = (mask & AiHull) != 0 ? ai : null;
            if (HullMgTargets.Current != null) HullMgTargets.ClearDistantTarget(ai);
            var fireState = (mask & AiRoofFire) != 0 ? RoofFireControl.Before(ai) : default;
            bool runOriginal = true;
            if (coverAny || (mask & AiRoofGunner) != 0)
            {
                var user = soldier == IntPtr.Zero ? null! : Il2CppObjectPool.Get<Soldier>(soldier);
                runOriginal = (!coverAny || NativeRoofCover.Autopilot(ai, user))
                    && ((mask & AiRoofGunner) == 0 || RoofGunnerAI.Autopilot(ai, user));
            }
            if (runOriginal)
            {
                origAutoPilot!(self, soldier, method);
                if (fireState.Scoped) RoofFireControl.After(ai, fireState);
            }
        }
        finally
        {
            HullMgTargets.Current = prevHull;
            if (enteredAim) RebuiltBallistics.ExitAi(aimState);
        }
    }

    private static byte OnCanSee(IntPtr self, IntPtr target, IntPtr method)
    {
        if (aiFlags.TryGetValue(self, out byte mask) && (mask & (AiRear | AiHull)) == 0)
            return origCanSee!(self, target, method);
        return OnCanSeeSlow(self, target, method);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte OnCanSeeSlow(IntPtr self, IntPtr target, IntPtr method)
    {
        byte mask = GetOrComputeAiMask(self, out var ai);
        if ((mask & (AiRear | AiHull)) == 0)
            return origCanSee!(self, target, method);
        ai ??= Il2CppObjectPool.Get<TurretAI>(self);
        if (ai == null) return origCanSee!(self, target, method);
        if (target == IntPtr.Zero) return 0;
        if ((mask & AiRear) != 0 && !NativeVehicleViews.IsAirSpottable(target)) return 0;
        if ((mask & AiHull) != 0 && !HullMgTargets.AllowedRaw(ai, target)) return 0;
        return origCanSee!(self, target, method);
    }

    private static byte OnIsFireTime(IntPtr self, IntPtr method)
    {
        if (aiFlags.TryGetValue(self, out byte mask) && (mask & AiRoofFire) == 0)
            return origIsFireTime!(self, method);
        return OnIsFireTimeSlow(self, method);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte OnIsFireTimeSlow(IntPtr self, IntPtr method)
    {
        byte mask = GetOrComputeAiMask(self, out var ai);
        if ((mask & AiRoofFire) == 0) return origIsFireTime!(self, method);
        ai ??= Il2CppObjectPool.Get<TurretAI>(self);
        if (ai == null) return origIsFireTime!(self, method);
        var state = RoofFireControl.Before(ai);
        byte result = origIsFireTime!(self, method);
        if (state.Scoped) RoofFireControl.After(ai, state);
        return result;
    }
}
