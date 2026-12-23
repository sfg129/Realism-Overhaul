using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class ShermanStabilizer
{
    internal sealed class Mount
    {
        internal readonly TurretGun Gun;
        internal readonly Vehicle Owner;
        internal readonly Transform Chassis;
        internal GameObject? Axis;
        internal Transform? Pivot,Parent;
        internal LookParameters? Current,Target;
        internal Quaternion PreviousBody;
        internal bool Enabled = true;
        internal int AppliedFrame = -1;
        internal float PendingCorrection;
        internal Mount(TurretGun gun, Vehicle owner)
        { Gun = gun; Owner = owner; Chassis=owner.transform; PreviousBody = Chassis.rotation; }
    }
    private static readonly Dictionary<IntPtr, Mount> mounts = new();
    private static readonly Dictionary<IntPtr, IntPtr> ignored = new();
    internal static bool NeedsTick(IntPtr id) => Ready && !ignored.ContainsKey(id);
    private static readonly List<Mount> active = new();
    internal static bool Ready { get; private set; }
    internal static void Initialize()
    {
        Ready = true;
    }
    internal static Mount? Find(TurretGun gun)
    {
        // Existing startup probes allocate native TurretGun objects without a
        // Unity scene component. Do not ask such probes for a root transform.
        if (!Ready || gun == null) return null;
        if (mounts.TryGetValue(gun.Pointer, out var found)) return found;
        if (ignored.ContainsKey(gun.Pointer)) return null;
        var owner = gun.rootVehicle ?? gun.GetRootVehicle();
        if (owner == null) return null;
        if (owner.TryCast<VehiclePlane>() != null)
        { ignored[gun.Pointer] = owner.Pointer; return null; }
        if (gun.weapons == null || gun.weapons.Length == 0) return null;
        string unit = GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(owner.name_id) ? owner.gameObject.name : owner.name_id);
        if (!gun.weapons.Any(w => w?.data != null && ShermanStabilizerPolicy.Matches(unit, w.data.name)))
        { ignored[gun.Pointer] = owner.Pointer; return null; }
        if (gun.xAxis == null || gun.xAxis.transform.parent == null || gun.currentRotation == null || gun.targetRotation == null) return null;
        found = new Mount(gun, owner);
        mounts.Add(gun.Pointer, found); active.Add(found);
        return found;
    }
    internal static void Tick(Mount row, bool renderPhase = false)
    {
        var gun = row.Gun;
        if (gun == null || row.Owner == null) return;
        var axis=gun.xAxis;
        if(axis==null)return;
        // Interpolated player hulls must not mix physics-step poses with the
        // displayed pose. Sample at camera / firing time, once in that frame.
        // Do not advance compensation again between a shot and that camera.
        if (VehicleRideInterpolation.IsActive(row)
            && (!renderPhase || row.AppliedFrame == Time.frameCount)) return;
        var body = row.Chassis.rotation;
        var delta = body * Quaternion.Inverse(row.PreviousBody);
        // Always refresh the reference, including OFF/pause, so enabling the
        // system never catches up with all movement that occurred while off.
        row.PreviousBody = body;
        var currentPose=row.Current=gun.currentRotation;
        var targetPose=row.Target=gun.targetRotation;
        if (!row.Enabled || Time.timeScale <= 0 || !float.IsFinite(Time.deltaTime) || Time.deltaTime <= 0
            || currentPose == null || targetPose == null)
        { row.PendingCorrection = 0; row.AppliedFrame = Time.frameCount; return; }
        if(!ReferenceEquals(axis,row.Axis))
        {
            row.Pivot=axis.transform;
            row.Axis=axis;
        }
        var pivot=row.Pivot!;
        var parent=row.Parent=pivot.parent;
        if (parent == null) return;
        var pitch = parent.right;
        if (!ShermanStabilizerPolicy.TryProjectedPitch(delta.x, delta.y, delta.z, delta.w,
            pitch.x, pitch.y, pitch.z, out float step))
        { row.PendingCorrection = 0; row.AppliedFrame = Time.frameCount; return; }
        // Sample movement in every native phase, but move the compensation
        // servo once per rendered frame. Later movement remains in the signed
        // accumulator instead of causing another immediate counter-movement.
        ShermanStabilizerPolicy.Accumulate(step, ref row.PendingCorrection);
        if (row.AppliedFrame == Time.frameCount) return;
        row.AppliedFrame = Time.frameCount;
        float correction = ShermanStabilizerPolicy.Advance(ref row.PendingCorrection, Time.deltaTime);
        if (Math.Abs(correction) < .000001f) return;
        float low = -Math.Abs(gun.xAxisBond),high = Math.Abs(gun.xAxisBondDown);
        // Read both before writing: native current/target may alias the same
        // LookParameters object. Offset once without overwriting gunner input.
        float requestedCurrent = currentPose.upDown + correction;
        float current = Math.Clamp(requestedCurrent, low, high);
        float target = Math.Clamp(targetPose.upDown + correction, low, high);
        if (current != requestedCurrent) row.PendingCorrection = 0;
        currentPose.upDown = current;
        targetPose.upDown = target;
        var euler = pivot.localEulerAngles;
        if(euler.x!=current)
        {
            euler.x = current;
            pivot.localEulerAngles = euler;
        }
    }
    internal static void TickGun(TurretGun gun, bool renderPhase = false)
    {
        try
        {
            var row = Find(gun);
            if (row != null) Tick(row, renderPhase);
        }
        catch (Exception e) { Fail(e); }
    }
    internal static void TickTurret(Turret turret)
    {
        if (!Ready || turret == null || ignored.ContainsKey(turret.Pointer)) return;
        try
        {
            if (!mounts.TryGetValue(turret.Pointer, out var row))
                row = turret.TryCast<TurretGun>() is TurretGun gun ? Find(gun) : null;
            if (row == null) return;
            Tick(row);
        }
        catch (Exception e) { Fail(e); }
    }
    internal static void TickAll(bool renderPhase = false)
    {
        if (!Ready) return;
        try { for (int i = 0; i < active.Count; i++) Tick(active[i], renderPhase); }
        catch (Exception e) { Fail(e); }
    }
    internal static bool Toggle(TurretGun gun)
    {
        var row = Find(gun);
        if (row == null) return false;
        row.Enabled = !row.Enabled;
        row.PreviousBody = row.Chassis.rotation;
        row.PendingCorrection = 0;
        row.AppliedFrame = Time.frameCount;
        return true;
    }
    internal static void ResetDisplaySample(Vehicle owner)
    {
        for (int i = 0; i < active.Count; i++)
        {
            var row = active[i];
            if (row.Owner.Pointer != owner.Pointer) continue;
            row.PreviousBody = owner.transform.rotation;
            row.PendingCorrection = 0;
            row.AppliedFrame = Time.frameCount;
        }
    }
    internal static void Forget(IntPtr owner)
    {
        VehicleRideInterpolation.Forget(owner);
        for (int i = active.Count - 1; i >= 0; i--)
            if (active[i].Owner.Pointer == owner)
            {
                var row = active[i];
                mounts.Remove(row.Gun.Pointer);
                active.RemoveAt(i);
            }
        foreach (var key in ignored.Where(r => r.Value == owner).Select(r => r.Key).ToArray()) ignored.Remove(key);
    }
    internal static void Shutdown()
    {
        Ready = false;
        VehicleRideInterpolation.Shutdown(); mounts.Clear(); ignored.Clear(); active.Clear();
    }
    internal static void Fail(Exception e)
    {
        Shutdown();
        Plugin.Logger.LogWarning("Vertical stabilizer trial disabled; other mod features retained: " + e);
    }
    internal static TurretGun? PlayerGun()
    {
        var controller = PlayerController.currentController;
        if (controller == null || controller.lockRotationAndFiring || PlayerGUI.IsChatOpen || Time.timeScale <= 0) return null;
        var seat = controller.ControlledCharacter?.GetCurrentVehicleSeat();
        if (seat == null || seat.isDriver) return null;
        return seat.connectedTurret?.TryCast<TurretGun>();
    }
    internal static Mount? HandleToggle(bool pressed, bool focused, ref bool wasDown)
    {
        bool edge = focused && pressed && !wasDown;
        wasDown = pressed;
        if (!edge) return null;
        var gun = PlayerGun();
        return gun != null && Toggle(gun) ? Find(gun) : null;
    }
}

public sealed class ShermanStabilizerRunner : MonoBehaviour
{
    public ShermanStabilizerRunner(IntPtr pointer) : base(pointer) { }
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    private bool gDown;
    private string notice = "";
    private float noticeUntil;
    private IntPtr noticeGun;
    private GUIStyle? style;
    private bool uiFailed;
    private void Update()
    {
        VehicleRideInterpolation.Refresh();
        bool pressed = (GetAsyncKeyState(0x47) & 0x8000) != 0;
        var row = ShermanStabilizer.HandleToggle(pressed, Application.isFocused, ref gDown);
        if (row == null) return;
        notice = "STABILIZER: " + (row.Enabled ? "ON" : "OFF") + "  [G]";
        noticeGun = row.Gun.Pointer; noticeUntil = Time.unscaledTime + 2.5f;
    }
    private void LateUpdate() => ShermanStabilizer.TickAll();
    private void OnGUI()
    {
        if (uiFailed) return;
        try { DrawNotice(); }
        catch (Exception e)
        {
            uiFailed = true;
            Compatibility.Report("ShermanStabilizer", "OnGUI", "ERROR_DISABLED", CompatibilityLedger.Describe(e) + "; notice only; no frame retries; stabilizer continues");
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void DrawNotice()
    {
        if (Time.unscaledTime > noticeUntil || string.IsNullOrEmpty(notice)
            || ShermanStabilizer.PlayerGun()?.Pointer != noticeGun) return;
        style ??= OverlayGui.LabelStyle();
        style.fontSize = Math.Max(16, (int)(22 * Screen.height / 1080f));
        style.fontStyle = FontStyle.Bold;
        style.normal.textColor = Color.yellow;
        GUI.Label(new Rect(Screen.width * .40f, Screen.height * .80f, Screen.width * .5f, 42), notice, style);
    }
    private void OnDestroy() => ShermanStabilizer.Shutdown();
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Start))]
internal static class ShermanStabilizerStartPatch
{
    private static void Postfix(TurretGun __instance)
    {
        GroundTurretTraverse.Register(__instance);
        try { ShermanStabilizer.Find(__instance); } catch (Exception e) { ShermanStabilizer.Fail(e); }
    }
}

[HarmonyPatch(typeof(Turret), nameof(Turret.ApplyRotation))]
internal static class ShermanStabilizerRotationPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Turret __instance, out GroundTurretTraverse.Request __state)
    {
        ShermanStabilizer.TickTurret(__instance);
        __state = GroundTurretTraverse.Before(__instance);
    }
    private static void Finalizer(GroundTurretTraverse.Request __state) => __state.Restore();
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Shoot))]
internal static class ShermanStabilizerShotPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(TurretGun __instance)
    {
        ShermanStabilizer.TickGun(__instance, true);
    }
}

[HarmonyPatch(typeof(PlayerController), nameof(PlayerController.UpdateCameraPosVehicle))]
internal static class ShermanStabilizerCameraPatch
{
    private static void Prefix()
    {
        VehicleRideInterpolation.Refresh();
        ShermanStabilizer.TickAll(true);
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class ShermanStabilizerCleanupPatch
{
    private static void Prefix(Vehicle __instance)
    {
        GroundTurretTraverse.Forget(__instance.Pointer);
        ShermanStabilizer.Forget(__instance.Pointer);
    }
}
