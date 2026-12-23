using HarmonyLib;
using System.Reflection;

namespace ERRFO;

// Instance settings after native ApplyData. In a prefab, a negative value is
// reset by native initialization; the requested final -1 must be applied after it.
internal static class GroundAaRecoil
{
    private sealed record Entry(TurretWeapon Weapon, IntPtr Vehicle, string Data, int Barrels,
        float Original, float Desired);
    private static readonly Dictionary<IntPtr, Entry> entries = new();
    private static bool ready;
    internal static void Initialize()
    {
        if (!Compatibility.HasHook(nameof(M1A2ProjectileImpulse)) || !Compatibility.HasHook(nameof(GroundCombatShotPatch)) || !Compatibility.HasHook(nameof(MixedAaCameraRecoil)) || !Compatibility.HasHook(nameof(GroundAaRecoilSpawn)) || !Compatibility.HasHook(nameof(GroundAaRecoilReload))
            || !Compatibility.HasHook(nameof(GroundAaRecoilVehicleStart)) || !Compatibility.HasHook(nameof(GroundAaRecoilVehicleDestroy)))
            throw new InvalidOperationException("AA recoil lifecycle hooks unavailable");
        ready = true;
    }
    internal static float? Value(string weapon, int barrels) =>
        (weapon is "TWD_Browning50Cal" or "TWD_Browning50Cal_multi") && barrels is 2 or 4 ? -1f
        : weapon == "TWD_37mm_gun_m1" ? 0f : null;
    internal static void Prepare(TurretGun gun)
    {
        if (!ready || gun == null) return;
        var vehicle = gun.rootVehicle ?? gun.GetRootVehicle();
        if (vehicle == null || vehicle.IsAirVehicle() || gun.weapons == null) return;
        foreach (var weapon in gun.weapons)
        {
            if (weapon?.data == null) continue;
            if (entries.ContainsKey(weapon.Pointer)) { Reapply(weapon); continue; }
            string data = weapon.data.name; int barrels = weapon.firePosMulti?.Length ?? 0;
            if (Value(data, barrels) is not float desired) continue;
            entries.Add(weapon.Pointer, new(weapon, vehicle.Pointer, data, barrels, weapon.recoilIntensity, desired));
            weapon.recoilIntensity = desired;
            // Compatibility.Report intentionally suppresses ordinary successful
            // setup messages; persist one bounded per-instance setup record here.
            Plugin.Logger.LogInfo("AA RECOIL: vehicle=" + vehicle.name_id + ";weapon=" + data
                + ";barrels=" + barrels + ";runtime=" + desired + ";native ApplyData override;M1A2 camera kick disabled;hull impulse independent");
        }
    }
    internal static bool SuppressCamera(TurretWeapon weapon)
        =>weapon!=null&&entries.TryGetValue(weapon.Pointer,out var entry)&&entry.Data==MixedAAPolicy.Weapon;
    internal static void Reapply(TurretWeapon weapon)
    {
        if (!ready || !entries.TryGetValue(weapon.Pointer, out var e)) return;
        if (weapon.data?.name != e.Data || (weapon.firePosMulti?.Length ?? 0) != e.Barrels)
        { entries.Remove(weapon.Pointer); return; }
        weapon.recoilIntensity = e.Desired;
    }
    internal static void Forget(Vehicle vehicle)
    { foreach (var key in entries.Where(p => p.Value.Vehicle == vehicle.Pointer).Select(p => p.Key).ToArray()) entries.Remove(key); }
    internal static void Clear()
    {
        ready = false;
        foreach (var e in entries.Values)
            try { if (e.Weapon.data?.name == e.Data && e.Weapon.recoilIntensity == e.Desired) e.Weapon.recoilIntensity = e.Original; }
            catch (Exception error) { Compatibility.Error("GroundAaRecoil", "restore", error); }
        entries.Clear();
    }
}
[HarmonyPatch]
internal static class GroundAaRecoilSpawn
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(TurretGun), nameof(TurretGun.Awake));
        yield return AccessTools.Method(typeof(TurretGun), nameof(TurretGun.Start));
    }
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretGun __instance)
    { try { GroundAaRecoil.Prepare(__instance); } catch (Exception e) { Compatibility.Error("GroundAaRecoil", "spawn", e); } }
}
[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.ApplyData))]
internal static class GroundAaRecoilReload
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretWeapon __instance) => GroundAaRecoil.Reapply(__instance);
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class GroundAaRecoilVehicleStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    {
        if (__instance.IsAirVehicle()) return;
        try { foreach (var gun in __instance.GetComponentsInChildren<TurretGun>(true)) GroundAaRecoil.Prepare(gun); }
        catch (Exception e) { Compatibility.Error("GroundAaRecoil", "vehicle spawn", e); }
    }
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class GroundAaRecoilVehicleDestroy
{ private static void Prefix(Vehicle __instance) => GroundAaRecoil.Forget(__instance); }

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.GiveCameraRecoil))]
internal static class MixedAaCameraRecoil
{
    private static bool Prefix(TurretWeapon __0) => !GroundAaRecoil.SuppressCamera(__0);
}
