using System.Text.RegularExpressions;

namespace ERRFO;

internal static class AircraftVariantNames
{
    internal const string OriginalZero="ZeroDrivableOriginal";
    internal const string MustangM8="P51D20 M8";
    internal const string MustangHvar="P51D20";
    internal static readonly string[] Training={"I16 1937","I16 1939","I16 1942","A6M2",MustangM8};
    internal static string Donor(string profile)=>profile==MustangM8?MustangHvar:profile=="A6M2"||profile==OriginalZero?"ZeroDrivable":profile.StartsWith("I16 ",StringComparison.Ordinal)?"I16":profile;
    internal static bool Relevant(string profile)=>profile is MustangHvar or MustangM8 or "I16" or "I16 1937" or "I16 1939" or "I16 1942" or "A6M2" or OriginalZero or "ZeroDrivable" or "I15" or "I15 RBS-82" or "I153 RBS-82";
    private static readonly Dictionary<(string Profile,string Original),string?> names=new();
    internal static string? Display(string profile,string original)
    {
        if(!Relevant(profile))return null;
        var key=(profile,original);if(names.TryGetValue(key,out var value))return value;
        value=Format(profile,original);names[key]=value;return value;
    }
    private static string? Format(string profile,string original)
    {
        if(profile is MustangM8 or MustangHvar)
        {
            string clean=Regex.Replace(original,@"\s*[\(\[]?(?:HVAR|M8)[\)\]]?\s*$","",RegexOptions.IgnoreCase);
            return clean.TrimEnd()+(profile==MustangM8?" (M8)":" (HVAR)");
        }
        if(profile is "I16 1937" or "I16 1939" or "I16 1942")
        {
            string suffix=profile=="I16 1937"?"Type5":profile=="I16 1939"?"Type10":"Type24";
            string clean=Regex.Replace(original,@"\s*Type\s*(5|10|24)\b","",RegexOptions.IgnoreCase);
            return clean.TrimEnd()+" "+suffix;
        }
        if(profile=="A6M2"||profile==OriginalZero)
            return Regex.Replace(original,@"A6M(?:2)?\b",profile=="A6M2"?"A6M2":"A6M",RegexOptions.IgnoreCase);
        if(profile is "I15" or "I15 RBS-82")
            return Regex.Replace(original.Replace("RBS-82","RS-82"),@"I-?15(?:bis)?\b","I-15bis",RegexOptions.IgnoreCase);
        return profile=="I153 RBS-82"?original.Replace("RBS-82","RS-82"):null;
    }
}
