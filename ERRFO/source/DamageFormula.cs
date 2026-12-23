namespace ERRFO;

public static class DamageFormula
{
    public static int Calculate(float massGrains, float speed, float distance)
    {
        if (!float.IsFinite(massGrains) || !float.IsFinite(speed) || !float.IsFinite(distance)
            || massGrains <= 0 || speed < 0) throw new ArgumentOutOfRangeException();
        float t = Math.Clamp(distance / 500f, 0f, 1f);
        float damage = 62.5f * MathF.Pow(massGrains / 115f, 0.75f)
            * MathF.Pow(speed / 400f, 0.85f) * MathF.Sqrt(1f - 0.3f * t * t);
        return damage >= int.MaxValue ? int.MaxValue : (int)damage;
    }
}
