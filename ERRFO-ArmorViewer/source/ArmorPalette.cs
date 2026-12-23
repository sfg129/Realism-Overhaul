using V=System.Numerics.Vector3;

namespace ERRFOArmorViewer;

internal static class ArmorPalette
{
    internal const int Count=7;
    internal static V At(int index,int count)
    {
        float t=count<=1?0:Math.Clamp((float)index/(count-1),0,1);
        return Fraction(t);
    }
    internal static V Fraction(float t)
    {
        t=Math.Clamp(t,0,1);
        var green=new V(.12f,.86f,.12f);var yellow=new V(1,.92f,.02f);
        return t<=.5f?V.Lerp(green,yellow,t*2):V.Lerp(yellow,new V(.96f,.07f,.025f),t*2-1);
    }
    internal static V Thickness(float mm,float min,float max)=>Fraction(max>min?(mm-min)/(max-min):0);
    internal static V ExteriorAt(int index,int count)=>index==0?new V(.02f,.90f,.98f):At(index,count);
    internal static V ExteriorThickness(float mm,float min,float max)
    {
        float t=Math.Clamp(max>min?(mm-min)/(max-min):0,0,1),step=1f/(Count-1);
        return t<step?V.Lerp(ExteriorAt(0,Count),At(1,Count),t/step):Fraction(t);
    }
}
