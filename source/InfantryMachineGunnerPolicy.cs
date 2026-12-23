namespace ERRFO;

internal static class InfantryMachineGunnerPolicy
{
    internal const string AmmoBox = "droppable_refill_crate";
    internal const string Gunner = "loadout_gunner";
    internal const string M1919A4 = "browning_1919a4";
    internal const string M1919A6 = "browning_30cal";
    internal const string M1919Belt = "browning_30cal_belt";
    internal enum AirborneIssue { Standard, M1919A4, Bar, M1919A6 }
    internal sealed record Member(string Id, string Role, string[] Items);
    internal sealed record Template(string Kit, string? Bar = null, bool RetainRiflemanClothing = false);

    internal static bool IsBarOrBren(string item) => item is "bar" or "bar_1918" or "bar_converted" or "bren" or "bren_mk2";
    internal static bool IsM1919(string? item) => item is M1919A4 or M1919A6;
    internal const string Johnson = "johnson_lmg";

    private static bool IsSquadMachineGun(string item) => IsBarOrBren(item) || IsM1919(item)
        || item is "fm_24_29" or Johnson or "mg34" or "mg42" or "dp28" or "dt"
        or "type11_lmg" or "type92_lmg" or "type96" or "type99" or "zb26" or "zb30" or "breda_m30" or "fn_mod30"
        or "mg30_31m" or "mg30_43m" or "madsen24h" or "fg42_ew";

    internal static bool NeedsAmmoBox(string role, string[] items) => role == Gunner
        && !items.Contains(AmmoBox) && items.Any(IsSquadMachineGun);

    internal static AirborneIssue Airborne(InfantryAmmoPolicy.Nation nation, string? battleId, int year,
        int month, int day, string? squadType, string? squadId, string? squadName, Member[] members,
        out bool explicitAirborne)
    {
        explicitAirborne = false;
        if (nation != InfantryAmmoPolicy.Nation.US) return AirborneIssue.Standard;
        bool bulge = battleId?.StartsWith("bulge_", StringComparison.OrdinalIgnoreCase) == true;
        if (!bulge && !BeforeBulge(year, month, day)) return AirborneIssue.Standard;
        explicitAirborne = IdentifiesAirborne(squadType, squadId, squadName)
            || members.Any(member => HasAirborneName(member.Id));
        bool airborne = explicitAirborne || !bulge && members.Any(member =>
            member.Items.Any(item => item.StartsWith("us_para_uniform_", StringComparison.Ordinal)));
        if (!airborne) return AirborneIssue.Standard;
        if (!bulge) return AirborneIssue.M1919A4;
        // Existing BAR teams retain their roster. M1919 teams gain a BAR,
        // while unarmed rifle/assault teams receive the winter M1919A6 kit.
        if (members.Any(member => member.Items.Any(IsBarOrBren))) return AirborneIssue.Standard;
        return members.Any(member => member.Items.Any(IsM1919)) ? AirborneIssue.Bar : AirborneIssue.M1919A6;
    }

    private static bool HasAirborneName(string? name) => name != null
        && (name.Contains("paratroop", StringComparison.OrdinalIgnoreCase)
            || name.Contains("airborne", StringComparison.OrdinalIgnoreCase)
            || name.Contains("_para_", StringComparison.OrdinalIgnoreCase));

    internal static bool IdentifiesAirborne(string? squadType, string? squadId, string? squadName)
        => IsAirborneSquadType(SquadType(squadType)) || HasAirborneName(squadId) || HasAirborneName(squadName);

    private static string? SquadType(string? type)
    {
        int marker = type?.IndexOf('@') ?? -1;
        return marker >= 0 ? type![..marker] : type;
    }

    private static bool IsAirborneSquadType(string? type) => type is "paratrooper_fireteam"
        or "paratroopers_fireteam" or "paratrooper_section" or "paratrooper_at_section";

    internal static bool BeforeBulge(int year, int month, int day)
        => year is > 0 and < 1944 || year == 1944 && (month < 12 || month == 12 && day < 16);

    internal static int MoveSelectedMember(int index, (int Remove, int Insert) slots)
    {
        if (index == slots.Remove) return slots.Insert;
        int remaining = index > slots.Remove ? index - 1 : index;
        return remaining >= slots.Insert ? remaining + 1 : remaining;
    }

    internal static void AddAmmoBox(List<string> items, Func<string, bool>? clothing = null)
    {
        // Native gunner inventories place the box after clothing and before
        // bandages, food and grenades, so use their bandage slot as the anchor.
        int first = clothing == null ? 0 : items.FindLastIndex(item => clothing(item)) + 1;
        int index = items.FindIndex(first, item => item is "bandages" or "tuna_can" or "aspirine"
            || item.StartsWith("grenade_", StringComparison.Ordinal)
            || item.StartsWith("smokegrenade_", StringComparison.Ordinal));
        items.Insert(index >= 0 ? index : first > 0 ? first : items.Count, AmmoBox);
    }

    internal static bool Eligible(InfantryAmmoPolicy.Nation nation, string faction, string? squadType)
    {
        squadType = SquadType(squadType);
        return nation is InfantryAmmoPolicy.Nation.US or InfantryAmmoPolicy.Nation.British
            && !faction.StartsWith("Poland_", StringComparison.Ordinal)
            && (IsAirborneSquadType(squadType) || squadType is "infantry_fireteam" or "infantry_section" or "maneuver_fireteam"
                or "AT_fireteam" or "AT_section" or "MG_fireteam" or "rifle_fireteam"
                or "rangers_fireteam" or "commando_fireteam" or "raf_fireteam" or "marine_fireteam"
                or "mechanized_section" or "scoutsniper_squad" or "AT_engineer_fireteam");
    }

    internal static (int Remove, int Insert)? FindSlots(Member[] members, bool followingM1919 = false)
    {
        int rifleman = -1,leaders = -1,firstAt = members.Length,firstRifle = members.Length;
        bool leader = false;
        int lastM1919 = -1;
        for (int i = 0; i < members.Length; i++)
        {
            var member = members[i];
            if (member.Role is "loadout_tankcrew" or "loadout_pilot" or "loadout_flamethrower"
                || member.Items.Any(item => IsSquadMachineGun(item) && !(followingM1919 && IsM1919(item))
                    || item is "m2flamethrower" or "type93_flamethrower"))
                return null;
            if (followingM1919 && member.Items.Any(IsM1919))
            {
                lastM1919 = i;
                continue;
            }
            if (member.Role is "loadout_squadleader" or "loadout_radioman" || member.Items.Any(InfantryAmmoDefinitions.Radios.Contains))
            {
                leader |= member.Role == "loadout_squadleader";
                leaders = i;
                continue;
            }
            if (member.Role is "loadout_AT" or "loadout_at" || member.Items.Any(InfantryAmmoPolicy.DedicatedAT))
            {
                firstAt = Math.Min(firstAt, i);
                continue;
            }
            if (member.Role != "loadout_rifleman") continue;
            firstRifle = Math.Min(firstRifle, i);
            rifleman = i;
        }
        if (!leader || rifleman < 0 || Math.Min(firstAt, firstRifle) <= leaders) return null;
        if (followingM1919)
        {
            if (lastM1919 < 0) return null;
            return (rifleman, lastM1919 + 1 - (rifleman < lastM1919 ? 1 : 0));
        }
        return (rifleman, leaders + 1);
    }

    internal static Template Choose(InfantryAmmoPolicy.Nation nation, string squadId, Member leader, Member rifle, int year)
    {
        string ids = squadId + "|" + leader.Id + "|" + rifle.Id;
        bool Has(string token) => ids.Contains(token, StringComparison.OrdinalIgnoreCase);
        bool Outfit(string token) => rifle.Items.Any(item => item.StartsWith(token, StringComparison.Ordinal));
        if (nation == InfantryAmmoPolicy.Nation.US)
        {
            if (Has("usmc_1945")) return new(Has("landing") ? "usmc_1945_bar_gunner_landing" : "usmc_1945_bar_gunner");
            if (Has("usa_marines_kwaj") || Has("usa_kwaj_marine")) return new("usa_kwaj_marine_bar_gunner");
            if (Has("usa_marine") || Has("usmc_") || Outfit("us_marine_")) return new("usa_marine_gunner");
            if (Has("usa_kwaj") && Has("inland")) return new("usa_kwaj_hbt_inland_bar_gunner");
            if (Has("usa_kwaj")) return new("usa_kwaj_hbt_bar_gunner");
            if (Has("usa_pacific")) return new("usa_pacific_hbt_bar_gunner");
            if (Has("usa_africa_para")) return new("usa_paratrooper_gunner", "bar_1918", true);
            if (Has("usa_italy_para")) return new("usa_italy_paratrooper_gunner");
            if (Has("usa_paratroopers_win") || Has("usa_para_win") || Has("usa_infantry_win_rifleman_c"))
                return new("usa_infantry_win_gunner_c");
            if (Has("usa_paratroop") || Outfit("us_para_uniform_1")) return new("usa_paratrooper_gunner", "bar");
            if (Has("usa_italy_3id") || Has("usa_italy_3rdid"))
                return new(Has("_win_") ? "usa_italy_3id_win_bar_gunner" : "usa_italy_3id_bar_gunner");
            if (Has("usa_italy_ranger")) return new("usa_italy_ranger_bar_gunner");
            if (Has("usa_ranger")) return new(Has("dday") ? "usa_ranger_dday_gunner" : "usa_ranger_gunner");
            if (Has("usa_cassino")) return new("usa_cassino_win_bar_gunner");
            if (Has("usa_mtn")) return new("usa_mtn_win_bar_gunner");
            if (Has("usa_italy")) return new("usa_italy_win_bar_gunner");
            if (Has("usa_tun_red1")) return new("usa_tun_red1_bar_gunner");
            if (Has("usa_tun")) return new("usa_tun_bar_gunner");
            if (Has("_africa") || year is > 0 and < 1944) return new("usa_infantry_gunner_africa");
            if (Has("dday") && Has("hbt")) return new("usa_infantry_gunner_hbt_dday");
            if (Has("dday")) return new("usa_infantry_gunner_dday");
            if (Has("_win_") || Has("_1944_fall") || Outfit("us_winter_uniform_")) return new("usa_infantry_win_gunner");
            if (Has("usa_hbt") || Outfit("us_hbt_")) return new("usa_hbt_gunner");
            return new("usa_infantry_gunner");
        }

        if (Has("can_italy")) return new("can_italy_infantry_gunner");
        if (Has("can_")) return new("can_infantry_gunner");
        if (Has("nzl_")) return new(Has("_africa") ? "nzl_infantry_gunner_africa" : "nzl_infantry_gunner");
        if (Has("ind_")) return new(Has("_cas") ? "ind_cas_infantry_gunner" : "ind_africa_infantry_gunner");
        if (Has("gkh_")) return new(Has("_cas") ? "gkh_cas_infantry_gunner" : "gkh_africa_infantry_gunner");
        if (Has("aus_")) return new("aus_infantry_gunner");
        if (Has("eng_commando") || Has("eng_nmdy_commando")) return new("eng_commando_gunner");
        if (Has("eng_paratrooper")) return new(Has("_africa") ? "eng_paratrooper_gunner_africa" : "eng_paratrooper_gunner");
        if (Has("eng_raf")) return new("eng_raf_gunner");
        if (Has("eng_italy")) return new(Has("_win_") ? "eng_italy_win_gunner" : "eng_italy_gunner");
        if (Has("1939")) return new("eng_infantry_gunner_africa_win", RetainRiflemanClothing: true);
        if (Has("_africa") || year is > 0 and < 1944)
            return new(Has("_win") ? "eng_infantry_gunner_africa_win" : "eng_infantry_gunner_africa");
        return new("eng_infantry_gunner");
    }

    internal static bool MatchesNation(InfantryAmmoPolicy.Nation nation, string id) =>
        nation == InfantryAmmoPolicy.Nation.US
            ? id.StartsWith("usa_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("usmc_", StringComparison.OrdinalIgnoreCase)
            : id.StartsWith("eng_", StringComparison.OrdinalIgnoreCase) && !id.StartsWith("eng_pol_", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("can_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("aus_", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("nzl_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("ind_", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("gkh_", StringComparison.OrdinalIgnoreCase);
}
