namespace ERRFO;

internal static class MountedGunArmorPolicy
{
    internal const string DriverPlate = "armour (flip front).001";
    // The GMC driver plate and gun shield are independent armor owners.
    // Only independent gun/mount/shield armor owners, never the carrier hull
    // or a vehicle turret that merely uses the same ammunition/weapon data.
    internal static readonly IReadOnlyDictionary<string, string[]> Parts = new Dictionary<string, string[]>(StringComparer.Ordinal) {
        ["M3 Half-Track 7.5cm GMC"] = new[] { "TurretGun/AxisY/gun mount base", DriverPlate },
        ["Crusader MK1 AA"] = new[] { "Bofors 40mm", "Bofors 40mm/Bofors_40mm_turret" },
        ["M3 Half-Track AA"] = new[] { "AA_Turret/AxisY/AixsX", "AA_Turret/AxisY/m15 shield" },
        ["M15A1 CGMC"] = new[] { "AA_Turret/AxisY/AixsX", "AA_Turret/AxisY/shield assembly" },
        ["Mk28E1 CGMC"] = new[] { "AA_Turret/AxisY/AixsX" },
        ["M3 Half-Track M45 Quadmount"] = new[] { "M45Quadmount/AxisY/pivotX" },
        ["ZisTruck AA"] = new[] { "MaximMG_AA/AxisY/pivotX" },
        ["M4A1 Half-Track"] = new[] { "Mortar USA/yAxis/xAxis" },
        ["Wespe"] = new[] { "Turret" },
        ["Marder II"] = new[] { "Ger Pak 40 (1)" },
        ["Marder II NV"] = new[] { "Ger Pak 40 (1)" },
        ["Panzerjager 35R"] = new[] { "Turret/AxisY/AxisX" },
        ["BM-13"] = new[] { "M-13_Launcher" },
        ["BM-13N"] = new[] { "M-13_Launcher" }
    };
    internal static float Resolve(string vehicle, string path, float original)
    {
        vehicle = ArmorThicknessPolicy.Normalize(vehicle);
        if (!float.IsFinite(original) || original < 0 ||
            !Parts.TryGetValue(vehicle, out var paths) || !paths.Contains(path, StringComparer.Ordinal))
            return original;
        if (vehicle == "M3 Half-Track 7.5cm GMC") return path == DriverPlate ? 12.7f : 15.9f;
        if (vehicle == "M3 Half-Track M45 Quadmount") return 4f;
        if (ArmorThicknessPolicy.M3.Contains(vehicle)) return 6.35f;
        return Math.Max(8f, original);
    }
}
