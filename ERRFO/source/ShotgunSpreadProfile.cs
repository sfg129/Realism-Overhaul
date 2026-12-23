using UnityEngine;

namespace ERRFO;

internal static class ShotgunSpreadProfile
{
    // Native spread samples two axes independently. These are full widths
    // on each axis, not a half angle and not a guaranteed nine-pellet diameter.
    internal const float NearMoa = 80f,MiddleMoa = 100f,FarMoa = 120f;
    internal const float NearHalfDegrees = NearMoa / 120f;
    internal const float FirstDistance = 10f,SecondDistance = 25f;
    internal static float HalfRadians(float moa) => moa * MathF.PI / (180f * 120f);
    internal static float Radius(float distance)
        => Math.Clamp(distance, 0, FirstDistance) * MathF.Tan(HalfRadians(NearMoa))
        + Math.Clamp(distance - FirstDistance, 0, SecondDistance - FirstDistance) * MathF.Tan(HalfRadians(MiddleMoa))
        + Math.Max(0, distance - SecondDistance) * MathF.Tan(HalfRadians(FarMoa));
}

// Only change the linear displacement. Native gravity remains in ProcessPosition;
// native ProcessFrame uses the resulting segment for collision and hit direction.
internal sealed class ShotgunSpreadMotion
{
    internal readonly float ShotTime,FirstTime,SecondTime;
    internal readonly Vector3 InitialVelocity,MiddleVelocity,FarVelocity;
    private readonly Vector3 firstDelta,secondDelta;

    internal ShotgunSpreadMotion(float shotTime, Vector3 initialVelocity, Vector3 aim, float initialHalfDegrees)
    {
        ShotTime = shotTime; InitialVelocity = initialVelocity;
        var axis = aim.normalized;
        float speed = initialVelocity.magnitude,forward = Vector3.Dot(initialVelocity, axis);
        if (!float.IsFinite(speed) || speed < .001f || forward <= .001f || !float.IsFinite(initialHalfDegrees) || initialHalfDegrees <= 0)
            throw new ArgumentException("Invalid shotgun launch geometry");
        var lateral = initialVelocity - axis * forward;
        float angle = MathF.Atan2(lateral.magnitude, forward);
        var side = lateral.normalized;
        Vector3 Stage(float fullMoa)
        {
            // GenericGun adds AI accuracy to the base half angle. Preserve that
            // share instead of multiplying all AI error by the spread increase.
            float factor = 1f + (fullMoa / 120f - ShotgunSpreadProfile.NearHalfDegrees) / initialHalfDegrees;
            float nextAngle = Math.Min(angle * factor, MathF.PI * .49f);
            return (axis * MathF.Cos(nextAngle) + side * MathF.Sin(nextAngle)) * speed;
        }
        MiddleVelocity = Stage(ShotgunSpreadProfile.MiddleMoa);
        FarVelocity = Stage(ShotgunSpreadProfile.FarMoa);
        FirstTime = ShotgunSpreadProfile.FirstDistance / forward;
        SecondTime = FirstTime + (ShotgunSpreadProfile.SecondDistance - ShotgunSpreadProfile.FirstDistance)
            / Math.Max(.001f, Vector3.Dot(MiddleVelocity, axis));
        firstDelta = MiddleVelocity - InitialVelocity;
        secondDelta = FarVelocity - MiddleVelocity;
    }
    internal Vector3 Offset(float time) => firstDelta * Math.Max(0, time - FirstTime)
        + secondDelta * Math.Max(0, time - SecondTime);
}
