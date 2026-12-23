using Member = ERRFO.UsCrewPolicy.Member;
using Kind = ERRFO.UsCrewPolicy.Kind;

namespace ERRFO;

internal static class OtherCrewPolicy
{
    internal enum Profile { None, BritishCommander, BritishSecondSten, CommonwealthSecondThompson, Churchill, GermanAssault, GermanOpen, Italian, Japanese }
    internal static Profile Select(string faction, string vehicle, int year)
    {
        string v = GroundWeaponPolicy.Normalize(vehicle);
        if (faction is "England_allies" or "England_axis" or "Canada_allies" or "Canada_axis"
            or "Poland_allies" or "Poland_axis" or "India_allies" or "India_axis"
            or "NewZealand_allies" or "NewZealand_axis" or "Gurkha_allies" or "Gurkha_axis"
            or "Australia_allies" or "Australia_axis")
        {
            if (v.StartsWith("CHURCHILL", StringComparison.Ordinal)) return Profile.Churchill;
            if (v.StartsWith("CRUSADER", StringComparison.Ordinal) && !v.Contains("AA", StringComparison.Ordinal)
                || v.StartsWith("CROMWELL", StringComparison.Ordinal) || v=="COMET" || v.StartsWith("MATILDA", StringComparison.Ordinal)
                || v.StartsWith("VALENTINE", StringComparison.Ordinal) || v.Contains("SHERMAN", StringComparison.Ordinal))
            {
                bool british=faction is "England_allies" or "England_axis";
                bool commonwealth=faction is "Canada_allies" or "Canada_axis" or "India_allies" or "India_axis"
                    or "NewZealand_allies" or "NewZealand_axis" or "Gurkha_allies" or "Gurkha_axis"
                    or "Australia_allies" or "Australia_axis";
                if((british||commonwealth)&&year>=1944)return Profile.BritishSecondSten;
                if(commonwealth&&year==1943)return Profile.CommonwealthSecondThompson;
                return Profile.BritishCommander;
            }
        }
        if (faction is "Germany_allies" or "Germany_axis")
        {
            if (v is "WESPE" or "STURMPANZERIBISON") return Profile.GermanOpen;
            if (year >= 1943 && (v.StartsWith("STUG", StringComparison.Ordinal) || v.StartsWith("STUH", StringComparison.Ordinal)))
                return Profile.GermanAssault;
        }
        if (faction is "Italy_allies" or "Italy_axis") return Profile.Italian;
        if (faction is "Japan_allies" or "Japan_axis") return Profile.Japanese;
        return Profile.None;
    }

    private static readonly Dictionary<string, string[]> SmgAmmo = new(StringComparer.Ordinal) {
        ["thompson_eng"] = new[] { "thompson_eng_mag20", "thompson_eng_mag50" },
        ["thompson_1928_a1"] = new[] { "thompson_eng_mag20", "thompson_eng_mag50" },
        ["thompson_1928_a1_ew"] = new[] { "thompson_eng_mag20", "thompson_eng_mag50" },
        ["thompson_eng_a1"] = new[] { "thompson_eng_mag20", "thompson_eng_mag50" },
        ["thompson_eng_a1_ew"] = new[] { "thompson_eng_mag20", "thompson_eng_mag50" },
        ["thompson_1921"] = new[] { "thompson_eng_mag20", "thompson_eng_mag50" },
        ["stenmk2"] = new[] { "stenmk2_mag32" },
        ["stenmk5"] = new[] { "stenmk2_mag32" },
        ["mp38"] = new[] { "mp40_mag32" }, ["mp40"] = new[] { "mp40_mag32" },
        ["mab38"] = new[] { "mab38_mag20", "mab38_mag40" }
    };
    private static readonly Dictionary<string, string> PistolAmmo = new(StringComparer.Ordinal) {
        ["walter_p38"] = "walter_p38_mag8", ["luger"] = "luger_mag7",
        ["enfield_no2_mk1"] = "ammo_38_saw", ["enfield_no2_mk1s"] = "ammo_38_saw",
        ["beretta"] = "beretta_mag7", ["nambu"] = "nambu_mag8", ["type_26_revolver"] = "ammo_9x22jap"
    };
    private static bool Rifle(string id) => id is "carcano" or "carcano_cav" or "carcano_cav91" or "carcano_m91"
        or "arisaka" or "arisaka_t30" or "arisaka_t30m" or "arisaka_t38ew" or "arisaka_t38carbine"
        or "arisaka_t44" or "arisaka_t97" or "arisaka_t99ew" or "arisaka_t99lw" or "kar98";

    // Required types are checked before any clone is registered, including on older game versions.
    internal static Kind? ExpectedKind(string id)
    {
        if (SmgAmmo.ContainsKey(id) || PistolAmmo.ContainsKey(id) || Rifle(id)) return Kind.Gun;
        if (SmgAmmo.Values.Any(a => a.Contains(id)) || PistolAmmo.Values.Contains(id) || id == "ammo_792mm") return Kind.Ammo;
        return null;
    }

    internal static string[][]? Build(Profile profile, Member[] members, Func<string, Kind> classify)
    {
        if (profile == Profile.None) return null;
        var crew = Enumerable.Range(0, members.Length).Where(i => UsCrewPolicy.Crew(members[i])).ToArray();
        var leaders = crew.Where(i => members[i].Role == "loadout_squadleader").ToArray();
        if (crew.Length < 2 || leaders.Length != 1) return null;
        int leader = leaders[0],second = crew.First(i => i != leader);
        var result = members.Select(m => m.Items.ToArray()).ToArray();
        if (profile is Profile.BritishCommander or Profile.Churchill or Profile.BritishSecondSten or Profile.CommonwealthSecondThompson)
        {
            string? smg=members[leader].Items.FirstOrDefault(SmgAmmo.ContainsKey);
            if(smg!=null)
            {
                string[] ammoIds=SmgAmmo[smg];
                var magazines=members[leader].Items.Where(ammoIds.Contains).Take(7).ToList();
                while(magazines.Count<7)magazines.Add(ammoIds[0]);
                var items=members[leader].Items.Where(id=>!ammoIds.Contains(id)).ToList();
                items.InsertRange(items.IndexOf(smg)+1,magazines);
                result[leader]=items.ToArray();
                if(profile==Profile.Churchill)
                    result[second]=ReplacePrimary(members[second].Items,smg,magazines,classify);
            }
            if(profile==Profile.BritishSecondSten)
                result[second]=ReplacePrimary(members[second].Items,"stenmk2",Enumerable.Repeat("stenmk2_mag32",7),classify);
            else if(profile==Profile.CommonwealthSecondThompson)
                result[second]=ReplacePrimary(members[second].Items,"thompson_1928_a1",Enumerable.Repeat("thompson_eng_mag20",7),classify);
            return result;
        }
        if (profile == Profile.GermanAssault)
        {
            string smg = members[leader].Items.FirstOrDefault(id => id is "mp38" or "mp40") ?? "mp40";
            result[second] = ReplacePrimary(members[second].Items, smg, Enumerable.Repeat("mp40_mag32", 4), classify);
            return result;
        }
        if (profile == Profile.GermanOpen)
        {
            foreach (int i in crew) result[i] = ReplacePrimary(members[i].Items, "kar98", Enumerable.Repeat("ammo_792mm", 3), classify);
            return result;
        }
        int rifles = 0,smgs = 0;
        foreach (int i in crew.OrderBy(i => i == leader ? -1 : i))
        {
            var guns = members[i].Items.Where(id => classify(id) == Kind.Gun && !PistolAmmo.ContainsKey(id)).ToArray();
            bool excess = false;
            foreach (string gun in guns)
            {
                if (Rifle(gun)) excess |= ++rifles > (profile == Profile.Italian ? 1 : 2);
                else if (profile == Profile.Italian && SmgAmmo.ContainsKey(gun)) excess |= ++smgs > 1;
                else throw new InvalidOperationException("unrecognized crew primary weapon: " + gun);
            }
            if (!excess) continue;
            if (profile == Profile.Italian)
                result[i] = new[] { "beretta" }.Concat(Enumerable.Repeat("beretta_mag7", 7))
                    .Concat(members[i].Items.Where(id => classify(id) is Kind.Other or Kind.Melee)).ToArray();
            else
            {
                var retained = RetainSidearmAndEquipment(members[i].Items, classify);
                if (!retained.Any(PistolAmmo.ContainsKey))
                { retained.InsertRange(0, new[] { "nambu", "nambu_mag8", "nambu_mag8", "nambu_mag8", "nambu_mag8" }); }
                result[i] = retained.ToArray();
            }
        }
        return result;
    }

    private static string[] ReplacePrimary(string[] original, string gun, IEnumerable<string> ammo, Func<string, Kind> classify)
        => new[] { gun }.Concat(ammo).Concat(RetainSidearmAndEquipment(original, classify)).ToArray();

    private static List<string> RetainSidearmAndEquipment(string[] original, Func<string, Kind> classify)
    {
        var pistols = original.Where(PistolAmmo.ContainsKey).ToArray();
        var ammo = pistols.Select(id => PistolAmmo[id]).ToHashSet(StringComparer.Ordinal);
        foreach (string gun in original.Where(id => classify(id) == Kind.Gun))
            if (!PistolAmmo.ContainsKey(gun) && !SmgAmmo.ContainsKey(gun) && !Rifle(gun))
                throw new InvalidOperationException("unrecognized crew weapon: " + gun);
        return original.Where(id => pistols.Contains(id) || ammo.Contains(id) || classify(id) is Kind.Other or Kind.Melee).ToList();
    }
}
