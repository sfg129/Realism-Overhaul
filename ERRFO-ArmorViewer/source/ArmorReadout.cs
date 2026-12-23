namespace ERRFOArmorViewer;

// Display-only line-of-sight thickness. No ammunition/overmatch correction,
// projectile redirection or damage side effects. Required is the separate
// accumulated geometry-only cost to a damage-capable interior entry.
internal readonly record struct ArmorReadout(float Thickness,float Geometric,bool Volume=false,float Required=float.NaN,float Simulated=float.NaN)
{
    internal static string Amount(float value)=>float.IsNaN(value)?"--":float.IsPositiveInfinity(value)?"∞":value.ToString("0.00");
    internal static string Mm(float value)=>float.IsNaN(value)?"--":Amount(value)+" mm";
    internal static ArmorReadout From(float thickness,float incidenceCosine)
    {
        float cosine=Math.Clamp(MathF.Abs(incidenceCosine),0,1);
        float effective=thickness<=0?0:cosine<=1e-6f?float.PositiveInfinity:thickness/cosine;
        return new(Round(thickness),Round(effective));
    }
    internal static float Round(float value)=>float.IsFinite(value)?MathF.Round(value,2,MidpointRounding.AwayFromZero):value;
}
