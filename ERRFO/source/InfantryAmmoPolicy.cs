namespace ERRFO;

internal static class InfantryAmmoPolicy
{
    internal enum Nation { None, US, British, Soviet }
    internal static Nation Country(string faction) => faction switch {
        "UnitedStates_allies" or "UnitedStates_axis" or "UnitedStates_Afrikan_allies" or "UnitedStates_Afrikan_axis" => Nation.US,
        "England_allies" or "England_axis" or "Canada_allies" or "Canada_axis" or "Poland_allies" or "Poland_axis"
            or "India_allies" or "India_axis" or "NewZealand_allies" or "NewZealand_axis" or "Gurkha_allies" or "Gurkha_axis"
            or "Australia_allies" or "Australia_axis" => Nation.British,
        "Ussr_allies" or "Ussr_axis" => Nation.Soviet,
        _ => Nation.None
    };
    internal static readonly string[] Thompson20 = { "thompson_mag20", "thompson_eng_mag20" };
    internal static readonly string[] Thompson30 = { "thompson_mag30" };
    internal static readonly string[] Thompson50 = { "thompson_eng_mag50" };
    internal static bool M1Thompson(string id) => id is "thompson_usa" or "thompson_m1";
    internal static bool Thompson(string id) => M1Thompson(id) || EarlyThompson(id);
    private static bool EarlyThompson(string id) => id is "thompson_eng"
        or "thompson_eng_a1" or "thompson_eng_a1_ew" or "thompson_1928_a1" or "thompson_1928_a1_ew" or "thompson_1921";
    internal static bool DedicatedAT(string id) => id is "bazooka" or "bazooka_m9a1" or "ptrd-41"
        or "panzershreck" or "panzershreck43" or "panzershreck44m" or "piat";
    internal static bool ExcludedRole(string role) => role is "loadout_tankcrew" or "loadout_pilot";
    internal static bool Standardized(string id) => id is "bren" or "bren_mk2" or "bar" or "bar_1918" or "bar_converted"
        or "zb26" or "fm_24_29" or "mp40" or "fg42" or "fg42_ew" or "sig20" or "sig20_tb"
        or "bazooka" or "bazooka_m9a1" or InfantryMachineGunnerPolicy.Johnson;
    internal static bool Relevant(Nation n, string id)
        => EarlyThompson(id) || Standardized(id) || (n switch {
        Nation.US => id is "m1_carbine" or "m1a1_carbine" or "m3gg" or "m3a1gg" || M1Thompson(id),
        Nation.British => id is "stenmk2" or "stenmk5" || M1Thompson(id),
        Nation.Soviet => id is "ppsh41" or "pps42" or "pps43" or "dp28",
        _ => false
    });

    // Native spawn consumes the first compatible magazine. Targets here are spare
    // magazines; preserve the existing loaded type except for the PPSh drum rule.
    internal static bool LateSoviet(int year, string map) => year >= 1945 || map is "Budapest" or "Balaton";

    internal static string[] Build(Nation nation, string[] original, bool radio, bool lateSoviet = false)
    {
        var result = original.ToList();
        bool at = original.Any(DedicatedAT);
        foreach (string gun in original.Where(id => Relevant(nation, id)).Distinct())
        {
            if (Standardized(gun))
            {
                var (ammo, total) = gun switch {
                    "bren" or "bren_mk2" => ("bren_mag30", original.Contains("droppable_refill_crate") ? 6 : 9),
                    "bar" or "bar_1918" or "bar_converted" => ("bar_mag20", 13),
                    InfantryMachineGunnerPolicy.Johnson => ("johnson_lmg_mag25", 7),
                    "zb26" => ("zb26_mag20", 7),
                    "fm_24_29" => ("fm_24_29_mag25", 7),
                    "mp40" => ("mp40_mag32", 7),
                    "fg42" or "fg42_ew" => ("fg42_mag20", 7),
                    "sig20" or "sig20_tb" => ("sig20_mag50", 5),
                    "bazooka" or "bazooka_m9a1" => ("bazooka_rocket", 4),
                    _ => throw new InvalidOperationException("Unhandled infantry ammunition standard: " + gun)
                };
                // Exact new standards; magazines include one loaded, rockets are
                // the total allocation. Other weapons retain their minimum rules.
                result.RemoveAll(id => id == ammo);
                result.AddRange(Enumerable.Repeat(ammo, total));
                LoadoutAmmoOrder.GroupAfterWeapon(result, gun, new[] { ammo });
            }
            else if (gun is "m1_carbine" or "m1a1_carbine")
                TopUp(gun, new[] { new Group(new[] { "carbine_mag10" }, radio || at ? 8 : 12) });
            else if (gun is "m3gg" or "m3a1gg") TopUp(gun, new[] { new Group(new[] { "m3gg_mag30" }, 6) });
            else if (gun is "stenmk2" or "stenmk5") TopUp(gun, new[] { new Group(new[] { "stenmk2_mag32" }, 6) });
            else if (gun is "pps42" or "pps43") TopUp(gun, new[] { new Group(new[] { gun + "_mag35" }, 6) });
            else if (gun == "dp28") TopUp(gun, new[] { new Group(new[] { "dp28_mag49" }, 5) });
            else if (gun == "ppsh41") TopUp(gun, new[] {
                new Group(new[] { "ppsh41_mag71" }, lateSoviet ? (at ? 1 : 2) : (at ? 2 : 4)),
                new Group(new[] { "ppsh41_mag30" }, lateSoviet ? 8 : 6)
            }, "ppsh41_mag71");
            else if (Thompson(gun))
            {
                string box = original.FirstOrDefault(Thompson20.Contains)
                    ?? (M1Thompson(gun) ? "thompson_mag20" : "thompson_eng_mag20");
                var twenties = new[] { box }.Concat(Thompson20.Where(x => x != box)).ToArray();
                if (original.Any(Thompson50.Contains)) TopUp(gun, new[] {
                    new Group(Thompson50, 2), new Group(twenties, 6), new Group(Thompson30, 0)
                });
                else if (original.Count(Thompson30.Contains) > original.Count(Thompson20.Contains))
                    TopUp(gun, new[] { new Group(Thompson30, 6), new Group(twenties, 0) });
                else TopUp(gun, new[] { new Group(twenties, 9), new Group(Thompson30, 0) });
            }
        }
        return result.ToArray();

        void TopUp(string gun, Group[] groups, string? forceLoaded = null)
        {
            var ids = groups.SelectMany(g => g.Ids).ToHashSet(StringComparer.Ordinal);
            string? beforeLoaded = original.FirstOrDefault(ids.Contains);
            string loaded = forceLoaded ?? beforeLoaded ?? groups[0].Ids[0];
            foreach (var group in groups)
            {
                int oldSpare = original.Count(group.Ids.Contains) - (beforeLoaded != null && group.Ids.Contains(beforeLoaded) ? 1 : 0);
                int required = Math.Max(oldSpare, group.Spares) + (group.Ids.Contains(loaded) ? 1 : 0);
                int missing = required - result.Count(group.Ids.Contains);
                for (int i = 0; i < missing; i++) result.Add(group.Ids[0]);
            }
            LoadoutAmmoOrder.GroupAfterWeapon(result, gun, ids, loaded);
        }
    }
    private sealed record Group(string[] Ids, int Spares);
}
