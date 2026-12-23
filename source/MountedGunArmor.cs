using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class MountedGunArmor
{
    private static void Set(string vehicle, string path, VehicleDamagablePart part)
    {
        float before = part.armorThickness;
        float after = MountedGunArmorPolicy.Resolve(vehicle, path, before);
        if (after == before) return;
        part.armorThickness = after;
        Compatibility.Report("MountedGunArmor", vehicle + "/" + path, "APPLIED", $"native armor {before} -> {after} mm; carrier hull unchanged");
    }
    internal static void Prepare(Vehicle vehicle)
    {
        string name = ArmorThickness.Name(vehicle);
        if (!MountedGunArmorPolicy.Parts.TryGetValue(name, out var paths)) return;
        foreach (string path in paths)
        {
            var node = vehicle.transform.Find(path);
            var part = node == null ? null : node.GetComponent<VehicleDamagablePart>();
            if (part == null)
            {
                Compatibility.Report("MountedGunArmor", name + "/" + path, "MISSING", "independent gun armor owner absent; other parts and carrier hull retained");
                continue;
            }
            Set(name, path, part);
        }
    }
    internal static void Registered(Vehicle vehicle, VehicleDamagablePart part)
    {
        if (part is null) return;
        string name = ArmorThickness.Name(vehicle);
        if (!MountedGunArmorPolicy.Parts.ContainsKey(name)) return;
        var names = new List<string>();
        Transform? t = part.transform;
        var root = vehicle.transform;
        for (int depth = 0; t != null && t.Pointer != root.Pointer && depth < 32; depth++, t = t.parent)
            names.Add(t.name);
        if (t == null || t.Pointer != root.Pointer) return;
        names.Reverse();
        Set(name, string.Join("/", names), part);
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class MountedGunArmorStartPatch
{
    private static void Postfix(Vehicle __instance)
    {
        try { MountedGunArmor.Prepare(__instance); }
        catch (Exception e) { Compatibility.Error("MountedGunArmor", "start", e); }
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.RegisterDamageablePart))]
internal static class MountedGunArmorRegistrationPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Vehicle __instance, VehicleDamagablePart __0)
    {
        try { MountedGunArmor.Registered(__instance, __0); }
        catch (Exception e) { Compatibility.Error("MountedGunArmor", "registration", e); }
    }
}
