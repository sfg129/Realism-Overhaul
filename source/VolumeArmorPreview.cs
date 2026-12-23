using System.Globalization;
using HarmonyLib;
namespace ERRFO;

// Change this one localized format result, not the language cache or shared
// armor scalar. Reuse the native preview's selected part/calculated ray.
internal static class VolumeArmorPreview
{
    [ThreadStatic]private static bool selected,volume;
    [ThreadStatic]private static float effective,nominal;
    internal static void Begin(){selected=volume=false;effective=nominal=0;}
    internal static void Mark(float mm){selected=float.IsFinite(mm);effective=mm;volume=true;}
    internal static void MarkFixed(float thickness,float mm)
    {selected=float.IsFinite(mm)&&float.IsFinite(thickness);nominal=thickness;effective=mm;volume=false;}
    internal static string Rounded(float mm)=>MathF.Round(mm,MidpointRounding.AwayFromZero).ToString("0",CultureInfo.CurrentCulture);
    internal static string Format(string text,float mm)=>Format(text,0,mm,true);
    internal static string Format(string text,float thickness,float mm,bool variable)
    {
        if(variable)text=text.Replace("{1} mm","--",StringComparison.Ordinal).Replace("{1}mm","--",StringComparison.Ordinal);
        return text.Replace("{1}",variable?"--":Rounded(thickness),StringComparison.Ordinal)
            .Replace("{2}",Rounded(mm),StringComparison.Ordinal);
    }
    internal static bool Ready=>AngularPreviewScope.Active&&selected;
    internal static string Rewrite(string text)=>Format(text,nominal,effective,volume);
}
[HarmonyPatch(typeof(Language),nameof(Language.GetText),new[]{typeof(string)})]
internal static class VolumeArmorPreviewText
{
    private static void Postfix(string __0,ref string __result)
    {
        if(__0=="pen_data_veh"&&VolumeArmorPreview.Ready&&!string.IsNullOrEmpty(__result))
            __result=VolumeArmorPreview.Rewrite(__result);
    }
}
