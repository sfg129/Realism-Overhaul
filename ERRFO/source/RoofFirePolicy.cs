namespace ERRFO;

internal static class RoofFirePolicy
{
    internal readonly record struct Window(float Fire,float Pause);
    internal static Window Sample(float visibility,float fireRoll,float pauseRoll)
    {
        fireRoll=Math.Clamp(fireRoll,0,1);pauseRoll=Math.Clamp(pauseRoll,0,1);
        return visibility>=.7f?new(1.2f+.6f*fireRoll,.4f+.8f*pauseRoll):new(1.4f+.6f*fireRoll,.6f+.8f*pauseRoll);
    }
    internal static float NativeBase(float accuracy)
        => GroundCombatPolicy.InterpolateAccuracy(accuracy, 7f, 1.35f, .2f);

    internal static float ScaleBase(float original, float setting, float atSettingOne, float reductionMultiplier=1f)
        => ScaleBasis(original, NativeBase(setting), atSettingOne, reductionMultiplier);

    internal static float ScaleBasis(float original, float basis, float atSettingOne, float reductionMultiplier)
    {
        float reduction = Math.Clamp((1f - atSettingOne / 1.35f) * reductionMultiplier, 0f, 1f);
        return Math.Max(0, original - basis * reduction);
    }
    internal static float Accuracy(float original,float setting) => ScaleBase(original, setting, .6f);
}
