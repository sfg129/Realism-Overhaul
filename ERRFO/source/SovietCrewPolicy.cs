using Member = ERRFO.UsCrewPolicy.Member;
using Kind = ERRFO.UsCrewPolicy.Kind;

namespace ERRFO;

internal static class SovietCrewPolicy
{
    internal enum Profile { None, Early1939, OnePpsh, TwoPpsh, Pistols }
    internal static bool Soviet(string faction) => faction is "Ussr_allies" or "Ussr_axis";
    internal static Profile Select(string vehicle, int year)
    {
        if (year < 1939) return Profile.None; // No battle date, no inferred period.
        string v = GroundWeaponPolicy.Normalize(vehicle);
        Profile p = Profile.None;
        if (v.StartsWith("T34", StringComparison.Ordinal) || v.StartsWith("BT5", StringComparison.Ordinal)
            || v.StartsWith("BT7", StringComparison.Ordinal) || v is "T26" or "KHT26" or "T28"
            || v.Contains("SHERMAN", StringComparison.Ordinal) || v.Contains("STUART", StringComparison.Ordinal)
            || v.StartsWith("VALENTINE", StringComparison.Ordinal) || v.StartsWith("MATILDA", StringComparison.Ordinal)
            || v is "M3LEE" or "M3LEEA5" or "M3LEEM2" or "M3GRANT") p = Profile.OnePpsh;
        if (v.StartsWith("KV1", StringComparison.Ordinal) || v == "KV2" || v.StartsWith("IS2", StringComparison.Ordinal)
            || v.StartsWith("ISU", StringComparison.Ordinal) || v.StartsWith("CHURCHILL", StringComparison.Ordinal)
            || v is "T35" or "SU76" or "SU85" or "SU85M" or "SU100" or "SU122"
                or "BA10" or "BA11" or "BA20" or "BA64" or "M8GRAYHOUND" or "M8GREYHOUND" or "M8SCOTT"
                or "M3HALFTRACK75CMGMC" or "M3A1HALFTRACK75CMGMC" or "M3HALFTRACKAA"
                or "M15CGMC" or "M15A1CGMC" or "MK28E1CGMC" or "M3HALFTRACKM45QUADMOUNT"
            || v.StartsWith("M10WOLVERINE", StringComparison.Ordinal) || v is "M36JACKSON" or "M18HELLCAT") p = Profile.TwoPpsh;
        if (v is "M3HALFTRACK" or "M3HALFTRACKARMED" or "M3HALFTRACKCOVER" or "M3HALFTRACKCOVERMG"
            or "M3HALFTRACKSOVIET" or "M3HALFTRACKTRANSPORT" or "M3HALFTRACKM2M1917" or "M3A1HALFTRACKM1917"
            or "BRENCARRIER" or "BRENCARRIERVICKERS" or "BRENCARRIER100RND") p = Profile.Pistols;
        return p != Profile.None && year == 1939 ? Profile.Early1939 : p;
    }

    // All detachable magazine counts include the magazine consumed by spawn.
    internal static string[][]? Build(Profile profile, Member[] members, Func<string, Kind> classify, bool nagantAvailable)
    {
        if (profile == Profile.None) return null;
        int[] crew = Enumerable.Range(0, members.Length).Where(i => UsCrewPolicy.Crew(members[i])).ToArray();
        int[] leaders = crew.Where(i => members[i].Role == "loadout_squadleader").ToArray();
        if (crew.Length < 2 || leaders.Length != 1) return null;
        int leader = leaders[0],second = crew.First(i => i != leader);
        var result = members.Select(m => m.Items.ToArray()).ToArray();
        bool ttAssigned = false;
        foreach (int i in crew.OrderBy(i => i == leader ? -1 : i))
        {
            var items = new List<string>();
            if (profile == Profile.Early1939 && i != second)
            {
                // Preserve the 1939 commander's rifle and other original long arms.
                items.AddRange(members[i].Items.Where(id => id is not ("tt33" or "tt33_mag8" or "nagant_m1895" or "ammo_762×38rus")
                    && classify(id) is Kind.Gun or Kind.Ammo or Kind.Attachment));
            }
            else if ((profile is Profile.OnePpsh or Profile.TwoPpsh) && (i == leader || profile == Profile.TwoPpsh && i == second))
            {
                items.Add("ppsh41"); Add(items, "ppsh41_mag71", 3); Add(items, "ppsh41_mag30", 4);
            }
            bool primary = items.Any(id => classify(id) == Kind.Gun);
            bool tt = profile == Profile.Early1939 ? i == second : !primary && !ttAssigned;
            if (tt) ttAssigned = true;
            if (tt || !nagantAvailable) { items.Add("tt33"); Add(items, "tt33_mag8", 7); }
            else { items.Add("nagant_m1895"); items.Add("ammo_762×38rus"); }
            items.AddRange(members[i].Items.Where(id => classify(id) is Kind.Other or Kind.Melee));
            if (i == leader && !items.Contains("aspirine")) items.Add("aspirine");
            result[i] = items.ToArray();
        }
        return result;
    }
    private static void Add(List<string> items, string id, int count)
    { for (int i = 0; i < count; i++) items.Add(id); }
}
