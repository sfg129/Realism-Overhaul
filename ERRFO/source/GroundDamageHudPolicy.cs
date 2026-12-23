namespace ERRFO;

internal static class GroundDamageHudPolicy
{
    // A living part must never show as destroyed; a damaged part cannot round to full.
    internal static int Percent(double life,double maximum)
        =>life<=0?0:life>=maximum?100:Math.Clamp((int)Math.Ceiling(life/Math.Max(1,maximum)*100),1,99);
}
