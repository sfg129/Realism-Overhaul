namespace ERRFOArmorViewer;

// Presentation range only. Volume inputs are moderate uniform representatives,
// not local casting-edge extremes or actual oblique penetration distances.
internal static class ArmorScale
{
    internal readonly record struct Result(float[] Steps,bool Saturated);
    internal static Result Create(IEnumerable<float> fixedArmor,IEnumerable<float> volumeArmor,int count)
    {
        var ordinary=fixedArmor.Where(float.IsFinite).ToArray();
        var variable=volumeArmor.Where(float.IsFinite).OrderBy(v=>v).ToArray();
        float min=Math.Min(ordinary.Length>0?ordinary.Min():float.PositiveInfinity,variable.Length>0?variable[0]:float.PositiveInfinity);
        if(!float.IsFinite(min))min=0;
        float max=ordinary.Length>0?ordinary.Max():min;
        if(variable.Length>0)
        {
            max=Math.Max(max,MathF.Ceiling(variable[^1]/5)*5);
        }
        if(max<=min)max=min+1;
        bool saturated=variable.Length>0&&variable[^1]>max+.0001f;
        return new(Enumerable.Range(0,count).Select(i=>min+(max-min)*i/Math.Max(1,count-1)).ToArray(),saturated);
    }
}
