namespace ERRFO;

// Quantities below are inventory entries: one detachable magazine is consumed
// by the native initial loading pass. Ammo boxes contain 20 rounds each.
internal static class UsCrewPolicy
{
    internal enum Profile { None, Scott, Lee, Sherman, ShermanLate, Destroyer42, Destroyer43, Destroyer44, Gmc42, Gmc44, CommanderThompson }
    internal enum Kind { Other, Gun, Ammo, Attachment, Melee }
    internal sealed record Member(string Id, string Role, string[] Items);
    internal static bool American(string faction) => faction is "UnitedStates_allies" or "UnitedStates_axis"
        or "UnitedStates_Afrikan_allies" or "UnitedStates_Afrikan_axis";

    internal static bool AmericanVehicle(string vehicle)
    {
        string v=GroundWeaponPolicy.Normalize(vehicle);
        return (v.StartsWith("M3",StringComparison.Ordinal)||v.StartsWith("M5",StringComparison.Ordinal))&&v.Contains("STUART",StringComparison.Ordinal)
            || v.StartsWith("M4",StringComparison.Ordinal)&&v.Contains("SHERMAN",StringComparison.Ordinal)
            || v.StartsWith("SHERMANFIREFLY",StringComparison.Ordinal)
            || v.StartsWith("M10WOLVERINE",StringComparison.Ordinal)
            || v.StartsWith("M3",StringComparison.Ordinal)&&v.Contains("HALFTRACK",StringComparison.Ordinal)
            || v.StartsWith("GMCCCKW",StringComparison.Ordinal)
            || v.StartsWith("JEEPWILLYS",StringComparison.Ordinal)
            || v is "M5E7" or "M3A1SATAN" or "M3A3RECCE" or "M8SCOTT" or "M3LEE" or "M3LEEA5" or "M3LEEM2" or "M3GRANT"
                or "M10ACHILLES" or "M36JACKSON" or "M18HELLCAT" or "M7PRIEST" or "M12GMC" or "LVTA1" or "LVTA4"
                or "M4A1HALFTRACK" or "M15CGMC" or "M15A1CGMC" or "MK28E1CGMC" or "M8GRAYHOUND" or "M8GREYHOUND"
                or "WC51DODGECARGO" or "DUKW" or "DUKWMG";
    }

    internal static Profile Select(string vehicle, int year, bool octoberOrLater=false)
    {
        string v = GroundWeaponPolicy.Normalize(vehicle);
        if (v == "M8SCOTT") return Profile.Scott;
        if (v is "M3LEE" or "M3LEEA5" or "M3LEEM2" or "M3GRANT") return Profile.Lee;
        // Year is the battle date, not a number in the vehicle prefab name.
        if (year < 1942) return Profile.None;
        if (v is "M3HALFTRACK75CMGMC" or "M3A1HALFTRACK75CMGMC"
            or "M3HALFTRACKAA" or "M15CGMC" or "M15A1CGMC" or "MK28E1CGMC" or "M3HALFTRACKM45QUADMOUNT")
            return year < 1944 ? Profile.Gmc42 : Profile.Gmc44;
        if (v is "M10WOLVERINE" or "M10WOLVERINE1943" or "M10WOLVERINE1944" or "M10WOLVERINEWINTER"
            or "M36JACKSON" or "M18HELLCAT")
            return year == 1942 ? Profile.Destroyer42 : year == 1943 ? Profile.Destroyer43 : Profile.Destroyer44;
        if (year >= 1944 && v.StartsWith("M4", StringComparison.Ordinal) && v.Contains("SHERMAN", StringComparison.Ordinal)
            && !v.Contains("SOV", StringComparison.Ordinal) && !v.Contains("UK", StringComparison.Ordinal)) return year>1944||octoberOrLater?Profile.ShermanLate:Profile.Sherman;
        return Profile.None;
    }

    internal static bool Crew(Member m) => m.Role == "loadout_tankcrew"
        || ((m.Id.Contains("tankcrew", StringComparison.Ordinal) || m.Id.Contains("spgcrew", StringComparison.Ordinal))
            && m.Role == "loadout_squadleader");

    internal static string[][]? Build(Profile profile, Member[] members, Func<string, Kind> classify)
    {
        if (profile == Profile.None || members.Length == 0) return null;
        int[] crew = Enumerable.Range(0, members.Length).Where(i => Crew(members[i])).ToArray();
        int[] leaders = crew.Where(i => members[i].Role == "loadout_squadleader").ToArray();
        if (leaders.Length != 1 || crew.Length < 2) return null;
        int leader = leaders[0];
        if(profile==Profile.CommanderThompson)
        {
            var items=members[leader].Items;
            string? gun=items.FirstOrDefault(id=>id is "thompson_eng" or "thompson_1928_a1" or "thompson_1928_a1_ew"
                or "thompson_eng_a1" or "thompson_eng_a1_ew" or "thompson_1921" or "thompson_m1" or "thompson_usa");
            if(gun==null)return null;
            bool Magazine(string id)=>id is "thompson_eng_mag20" or "thompson_eng_mag50" or "thompson_mag20" or "thompson_mag30";
            int count=items.Count(Magazine);
            var toppedUp=members.Select(m=>m.Items.ToArray()).ToArray();
            // Keep the original magazine/drum type and all non-ammo equipment.
            // Native spawn loads one, leaving five in reserve.
            string magazine=items.FirstOrDefault(Magazine)
                ?? (gun is "thompson_m1" or "thompson_usa" ? "thompson_mag20" : "thompson_eng_mag20");
            if(count<6&&(classify(gun)!=Kind.Gun || classify(magazine)!=Kind.Ammo))
                throw new InvalidOperationException("Thompson commander equipment contract changed");
            var ordered=items.Concat(Enumerable.Repeat(magazine,Math.Max(0,6-count))).ToList();
            LoadoutAmmoOrder.GroupAfterWeapon(ordered,gun,ordered.Where(Magazine));
            toppedUp[leader]=ordered.ToArray();
            return toppedUp;
        }
        int extra = crew.First(i => i != leader); // stable original squad slot, never spawn order
        string? commanderSmg=members[leader].Items.FirstOrDefault(IsUsSmg);
        bool sherman=profile is Profile.Sherman or Profile.ShermanLate;
        if(sherman&&commanderSmg==null)return null;
        bool grease=commanderSmg is "m3gg" or "m3a1gg";
        var extraCrew=crew.Where(i=>i!=leader).Take(profile==Profile.ShermanLate&&grease?2:1).ToHashSet();
        string[] matchingMagazines=Array.Empty<string>();
        if(sherman)
        {
            // Clone the commander's final supply, including its magazine type mix.
            // Existing US standard: five Thompson or three M3 spare magazines.
            var magazines=members[leader].Items.Where(id=>SmgMagazine(commanderSmg!,id)).ToList();
            string standard=grease?"m3gg_mag30":magazines.FirstOrDefault()
                ??(commanderSmg is "thompson_m1" or "thompson_usa"?"thompson_mag20":"thompson_eng_mag20");
            while(magazines.Count<(grease?4:6))magazines.Add(standard);
            matchingMagazines=magazines.ToArray();
        }
        var result = members.Select(m => m.Items.ToArray()).ToArray();
        foreach (int i in crew)
        {
            string? gun = profile switch {
                Profile.Scott => i == leader ? "thompson_1928_a1" : "m1_carbine",
                Profile.Lee => i == leader || i == extra ? "thompson_1928_a1" : null,
                Profile.Sherman or Profile.ShermanLate => i==leader||extraCrew.Contains(i)?commanderSmg:null,
                Profile.Destroyer42 or Profile.Gmc42 => i == leader ? "springfield_1903" : "m1_carbine",
                Profile.Destroyer43 => i == leader ? "thompson_1928_a1" : i == extra ? "springfield_1903" : "m1_carbine",
                Profile.Destroyer44 => i==leader?"thompson_1928_a1":i==extra?"garand":"m1_carbine",
                Profile.Gmc44 => i == leader ? "garand" : "m1_carbine",
                _ => null
            };
            var armament = new List<string>();
            if (gun == null)
            {
                // Unspecified Lee/Sherman crew keep any existing primary weapon.
                armament.AddRange(members[i].Items.Where(id => id is not ("colt1911" or "colt1911_mag7")
                    && classify(id) is Kind.Gun or Kind.Ammo or Kind.Attachment));
                if (armament.Any(id => id is "m3gg" or "m3a1gg"))
                { armament.RemoveAll(id => id == "m3gg_mag30"); Add(armament, "m3gg_mag30", 4); }
                if (armament.Contains("m1_carbine"))
                { armament.RemoveAll(id => id == "carbine_mag10"); Add(armament, "carbine_mag10", 6); }
                string? thompson = armament.FirstOrDefault(id => id is "thompson_eng" or "thompson_1928_a1"
                    or "thompson_1928_a1_ew" or "thompson_eng_a1" or "thompson_eng_a1_ew"
                    or "thompson_1921" or "thompson_m1" or "thompson_usa");
                if (thompson != null)
                {
                    bool Magazine(string id) => id is "thompson_eng_mag20" or "thompson_eng_mag50" or "thompson_mag20" or "thompson_mag30";
                    var magazines = armament.Where(Magazine).Take(6).ToList();
                    string standard = thompson is "thompson_m1" or "thompson_usa" ? "thompson_mag20" : "thompson_eng_mag20";
                    while (magazines.Count < 6) magazines.Add(standard);
                    armament.RemoveAll(Magazine); armament.AddRange(magazines);
                }
            }
            else
            {
                armament.Add(gun);
                if(sherman)armament.AddRange(matchingMagazines);
                else switch (gun)
                {
                    case "thompson_1928_a1": Add(armament, "thompson_eng_mag20", 6); break;
                    case "m1_carbine": Add(armament, "carbine_mag10", 6); break;
                    case "m3gg": case "m3a1gg": Add(armament, "m3gg_mag30", 4); break;
                    case "springfield_1903": Add(armament, "ammo_30_06", 3); break;
                    case "garand": Add(armament, "ammo_30_06", 4); break;
                }
            }
            bool primary = armament.Any(id => classify(id) == Kind.Gun);
            armament.Add("colt1911");
            Add(armament, "colt1911_mag7", primary ? 3 : 7);
            // Weapon order chooses the native primary/secondary slots.
            armament.AddRange(members[i].Items.Where(id => classify(id) is Kind.Other or Kind.Melee));
            result[i] = armament.ToArray();
        }
        return result;
    }
    internal static bool IsUsSmg(string id)=>id is "m3gg" or "m3a1gg" or "thompson_eng" or "thompson_1928_a1"
        or "thompson_1928_a1_ew" or "thompson_eng_a1" or "thompson_eng_a1_ew" or "thompson_1921" or "thompson_m1" or "thompson_usa";
    private static bool SmgMagazine(string gun,string id)=>gun is "m3gg" or "m3a1gg"?id=="m3gg_mag30"
        :id is "thompson_eng_mag20" or "thompson_eng_mag50" or "thompson_mag20" or "thompson_mag30";
    private static void Add(List<string> items, string id, int count)
    { for (int i = 0; i < count; i++) items.Add(id); }
}
