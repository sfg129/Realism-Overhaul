namespace ERRFO;

internal static class ShermanStabilizerPolicy
{
    internal const float Gain = .8f;
    internal const float MaxRate = 24f;
    internal const float ResetAngle = 30f;
    internal const float ResponseTime = .06f;
    internal const float MaxPending = 2f;
    private static readonly Dictionary<string, string[]> WeaponsByUnit = new(StringComparer.Ordinal)
    {
        [GroundWeaponPolicy.Normalize("LVTA1")] = new[] { "TWD_37mm_m5" },
        [GroundWeaponPolicy.Normalize("M3 Grant")] = new[] { "TWD_37mm_m5", "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M3 Lee")] = new[] { "TWD_37mm_m5", "TWD_75mm_m2", "TWD_75mm_m3" },
        [GroundWeaponPolicy.Normalize("M3 Lee M2")] = new[] { "TWD_37mm_m5", "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M3 Lee A5")] = new[] { "TWD_37mm_m5", "TWD_75mm_m3" },
        [GroundWeaponPolicy.Normalize("M3 Stuart")] = new[] { "TWD_37mm_m5" },
        [GroundWeaponPolicy.Normalize("M3 Stuart uk")] = new[] { "TWD_37mm_m5" },
        [GroundWeaponPolicy.Normalize("M3 Stuart v1")] = new[] { "TWD_37mm_m5" },
        [GroundWeaponPolicy.Normalize("M4 Flamethrower Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4 Sherman Calliope")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4 Sherman DD")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4 Sherman Winter")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4 Sherman uk")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A0 1944 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A1 1942 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A1 1944 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A1 76w Sherman")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A2 1942 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A2 1943 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A2 1944 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A2 76 (Sov) Sherman")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A2E8 (Sov) Sherman")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A2E8 Sherman")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A2E8 Sherman Winter")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A3 75 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A3 76 Sherman")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A3E2 76 Sherman")] = new[] { "TWD_76mm_m1" },
        [GroundWeaponPolicy.Normalize("M4A3E2 Sherman")] = new[] { "TWD_75mm_m3" },
        [GroundWeaponPolicy.Normalize("M4A3E2 Sherman Winter")] = new[] { "TWD_75mm_m3" },
        [GroundWeaponPolicy.Normalize("M4A4 1943 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M4A4 1944 Sherman")] = new[] { "TWD_75mm_m2" },
        [GroundWeaponPolicy.Normalize("M5A0 1942 Stuart")] = new[] { "TWD_37mm_m5" },
        [GroundWeaponPolicy.Normalize("M5A1 1943 Stuart")] = new[] { "TWD_37mm_m5" },
        [GroundWeaponPolicy.Normalize("M5A1 1944 Stuart")] = new[] { "TWD_37mm_m5" },
    };
    internal static readonly HashSet<string> Units = new(WeaponsByUnit.Keys, StringComparer.Ordinal);
    internal static bool Matches(string unit, string weapon) => WeaponsByUnit.TryGetValue(unit, out var allowed)
        && Array.IndexOf(allowed, weapon) >= 0;
    internal static float ProjectedCorrection(float x, float y, float z, float w,
        float pitchX, float pitchY, float pitchZ, float dt)
    {
        return TryProjectedPitch(x, y, z, w, pitchX, pitchY, pitchZ, out float step)
            ? Correction(step, 1, dt) : 0;
    }
    internal static bool TryProjectedPitch(float x, float y, float z, float w,
        float pitchX, float pitchY, float pitchZ, out float step)
    {
        step = 0;
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || !float.IsFinite(w)
            || !float.IsFinite(pitchX) || !float.IsFinite(pitchY) || !float.IsFinite(pitchZ)) return false;
        float length = MathF.Sqrt(x * x + y * y + z * z);
        if (!float.IsFinite(length)) return false;
        if (length < .00000001f) return true;
        // atan2 retains sub-frame small rotations when float w has rounded to1;
        // acos(w)-based angle extraction can erase low-speed pitch entirely.
        float angle = 2 * MathF.Atan2(length, w) * (180 / MathF.PI);
        if (angle > 180) angle -= 360;
        if (Math.Abs(angle) > ResetAngle) return false;
        float projection = (x * pitchX + y * pitchY + z * pitchZ) / length;
        step = angle * Math.Clamp(projection, -1, 1);
        return float.IsFinite(step);
    }
    internal static void Accumulate(float step, ref float pending)
    {
        // Retain signed changes, including slow drift. Bound pending correction
        // so saturation cannot store a long delayed sweep.
        pending = Math.Clamp(pending - Gain * step, -MaxPending, MaxPending);
    }
    internal static float Advance(ref float pending, float dt)
    {
        // No angular dead zone: ease the whole pending correction while
        // retaining the established response time and maximum servo rate.
        float correction = pending * (1 - MathF.Exp(-Math.Clamp(dt, 0, .05f) / ResponseTime));
        float limit = MaxRate * Math.Clamp(dt, 0, .05f);
        correction = Math.Clamp(correction, -limit, limit);
        pending -= correction;
        return correction;
    }
    internal static float Correction(float angle, float projection, float dt)
    {
        if (!float.IsFinite(angle) || !float.IsFinite(projection) || !float.IsFinite(dt) || dt <= 0) return 0;
        if (angle > 180) angle -= 360;
        if (Math.Abs(angle) > ResetAngle) return 0;
        float limit = MaxRate * Math.Clamp(dt, 0, .05f);
        return Math.Clamp(-angle * Math.Clamp(projection, -1, 1) * Gain, -limit, limit);
    }
}
