namespace ERRFO;

internal static class GroundCannonPolicy
{
    internal const string Hungarian105Heat = "105mm_mavag_ap";
    internal const string VickersAp = "47mm_3pounder_ap",VickersHe = "47mm_3pounder_he",RemovedVickersHeat = "47mm_3pounder_heat";
    internal const string Removed75Heat = "75mm_m3_heat";
    internal const string Converted105Heat = "105mm_m3_aphe";
    internal const int Heat105Penetration = 130;
    // Shared HE defaults; the M12 instance binds a separate 10.1-m shell.
    internal const string Of540He = "152mm_ml20s_he";
    internal const float Of540Radius = 13.9f;
    internal const string M12He = "errfo_m12_he";
    internal static readonly IReadOnlyDictionary<string,float> HeRadii = new Dictionary<string,float>(StringComparer.Ordinal) {
        [Of540He] = Of540Radius, ["152mm_zis53_he"] = 13.9f,
        ["155mm_m3_he"] = 7f, ["150mm_sig33_he"] = 7f,
        ["150mm_sfh13_he"] = 7f, ["150mm_43l12_he"] = 7f,
        ["naval_203mm_he"] = 9.1f
    };
    // Same native visual as75/76-mm HE; leave blast damage/radius alone.
    internal const string Heat105Effect = "explosion_medium";
    internal const string Ap75 = "75mm_m3_ap";
    internal const string He75 = "75mm_m3_he";
    internal static readonly IReadOnlyDictionary<string, int> Speeds = Create();
    internal static readonly HashSet<string> ConvertedGermanHeat = new(StringComparer.Ordinal) {
        "105mm_lefh18_aphe", "150mm_sig33_aphe", "150mm_43l12_aphe"
    };
    internal static bool MediumHeatEffect(string id) => id == Converted105Heat || id == Hungarian105Heat || ConvertedGermanHeat.Contains(id);
    private static IReadOnlyDictionary<string, int> Create()
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal) {
            ["20mm_qf36m"] = 735,
            ["75mm_41m_ap"] = 535, ["75mm_41m_he"] = 450, ["75mm_41m_heat"] = 450,
            ["75mm_43m_ap"] = 770, ["75mm_43m_he"] = 550, ["75mm_43m_heat"] = 550,
            ["105mm_mavag_he"] = 448, [Hungarian105Heat] = 492,
            [VickersAp] = 488, [VickersHe] = 302,
            ["37mm_sa18_ap"] = 388, ["37mm_sa18_he"] = 367,
            ["37mm_sa38_apc"] = 700,
            ["47mm_sa35_he"] = 590, ["47mm_sa35_aphe"] = 700, ["47mm_sa35_ger_ap"] = 700,
            ["75mm_sa35_aphe"] = 470, ["75mm_sa35_he"] = 490,
            ["37mm_m5_ap"] = 883, ["37mm_m5_he"] = 792,
            ["37mm_m1_flak"] = 792, ["40mm_bofors_aphe"] = 875,
            ["75mm_m1_heat"] = 304, ["75mm_m1_he"] = 381,
            ["76mm_m7_ap"] = 792, ["76mm_m7_he"] = 853,
            ["90mm_m3_ap"] = 823, ["90mm_m3_he"] = 823, ["90mm_m3_smoke"] = 823,
            ["76mm_m1_ap"] = 792, ["76mm_m1_he"] = 823, ["76mm_m1_smoke"] = 274,
            ["105mm_m3_he"] = 472, [Converted105Heat] = 381, ["105mm_m3_smoke"] = 472,
            ["40mm_2pounder_ap"] = 792, ["40mm_2pounder_he"] = 792,
            ["76mm_qf17_ap"] = 884, ["76mm_qf17_he"] = 899,
            ["95mm_qf95_he"] = 320, ["95mm_qf95_heat"] = 503, ["95mm_qf95_smoke"] = 201,
            ["87mm_qf25_he"] = 145, ["87mm_qf25_ap"] = 145, ["230mm_petard_he"] = 53,
            ["45mm_19k_aphe"] = 760, ["45mm_19k_he"] = 350,
            ["45mm_20k_ap"] = 760, ["45mm_20k_he"] = 335,
            ["57mm_zis2_ap"] = 990, ["57mm_zis2_he"] = 700,
            ["76mm_l11_ap"] = 612, ["76mm_l11_he"] = 612,
            ["76mm_lf34_ap"] = 662, ["76mm_lf34_he"] = 680,
            ["76mm_zis3_ap"] = 662, ["76mm_zis3_he"] = 680, ["76mm_zis3_heat"] = 355,
            ["85mm_zis53_ap"] = 792, ["85mm_zis53_he"] = 785,
            ["100mm_d10s_ap"] = 895, ["100mm_d10s_he"] = 900,
            ["122mm_d25t_ap"] = 781, ["122mm_d25t_he"] = 781,
            // SU-122: retain HE515, use the requested HEAT335.
            ["122mm_m30_he"] = 515, ["122mm_m30_heat"] = 335,
            ["152mm_ml20s_aphe"] = 600, ["152mm_ml20s_he"] = 655,
            // The KV2 M10T is misnamed zis53 in the original game.
            ["152mm_zis53_aphe"] = 435, ["152mm_zis53_he"] = 525,
            ["37mm_l43_ap"] = 745, ["37mm_l43_aphe"] = 745,
            ["37mm_l45_ap"] = 745, ["37mm_l45_aphe"] = 745,
            ["47mm_pzgr36t_ap"] = 775, ["47mm_pzgr36t_he"] = 775,
            ["50mm_l43_ap"] = 685, ["50mm_l43_he"] = 450,
            ["50mm_l60_ap"] = 835, ["50mm_l60_he"] = 550,
            ["75mm_l24_he"] = 450, ["75mm_l24_heat"] = 450, ["75mm_l24_smoke"] = 450,
            ["75mm_l43_ap"] = 740, ["75mm_l43_he"] = 550,
            ["75mm_l48_ap"] = 750, ["75mm_l48_he"] = 550, ["75mm_l48_smoke"] = 550,
            ["75mm_l70_ap"] = 935, ["75mm_l70_he"] = 700,
            ["88mm_flak_ap"] = 773, ["88mm_flak_he"] = 820, ["88mm_flak_tf_flak"] = 820,
            ["88mm_pak43_ap"] = 1000, ["88mm_pak43_he"] = 750,
            ["105mm_lefh18_he"] = 470, ["105mm_lefh18_aphe"] = 495,
            ["150mm_sig33_he"] = 240, ["150mm_sig33_aphe"] = 275,
            ["150mm_43l12_he"] = 240, ["150mm_43l12_aphe"] = 275,
            // TbtsK150 uses the native sfh13 shell definition; retain its stock velocity.
            ["37mm_type1_aphe"] = 760, ["37mm_type1_he"] = 760,
            ["47mm_type1_ap"] = 829, ["47mm_type1_he"] = 834,
            ["57mm_type90_he"] = 351, ["57mm_type90_heat"] = 351,
            // Explicit user selection254 (not354).
            ["57mm_type97_he"] = 254, ["57mm_type97_heat"] = 378,
            ["25mm_type96"] = 820,
            ["47mm_mod1935_aphe"] = 630, ["47mm_mod1935_he"] = 250,
            ["75mm_mod1935_ap"] = 425, ["75mm_mod1935_he"] = 425, ["75mm_mod1935_heat"] = 425,
            ["75mm_mod1939_ap"] = 624, ["75mm_mod1939_he"] = 624, ["75mm_mod1939_heat"] = 624,
            // Keep the game's100-mm caliber/ammo names as requested.
            ["100mm_type92_aphe"] = 762, ["100mm_type92_he"] = 762, ["100mm_type92_smoke"] = 762
        };
        // QF75 fires the same US ammunition family. Do not include the short
        // 75-mm howitzer, the 3-inch M7, the 17-pdr or unrelated same-caliber guns.
        foreach (string family in new[] { "75mm_m2", "75mm_m3", "75mm_mkv" })
        {
            values.Add(family + "_ap", 619);
            values.Add(family + "_he", family=="75mm_mkv"?603:463);
            values.Add(family + "_smoke", 274);
        }
        return values;
    }
    internal static (int Ap, int He) Split75(int total)
    {
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        return (total / 2 + total % 2, total / 2);
    }
}
