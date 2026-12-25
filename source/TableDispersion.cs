namespace ERRFO;

// Tables 00–03. Distinct mounts can reuse a single native data asset.
// Only instance fields are changed, never the shared TurretWeaponData.
internal static class TableDispersion
{
    internal static float? Infantry(string? item) => item switch
    {
        "arisaka_t38carbine" or "arisaka_t44" or "arisaka_t99lw" or
            "boys_at_rifle" or "carcano" or "carcano_cav" or
            "carcano_cav91" or "g33_40" or "mas36" or
            "mas36_51" or "mosin_9130" or "mosin_m44" or
            "ptrd-41" or "pzb39" or "wz35" => 0.01f,
        "avs36" or "avt40" or "carbine" or
            "garand" or "gewehr41" or "gewehr43" or
            "johnson_rifle" or "m1_carbine" or "m1a1_carbine" or
            "svt38" or "svt40" or "type97_at" => 0.04f,
        "bar" or "bar_1918" or "bren" or
            "bren_mk2" or "fg42" or "fg42_ew" or
            "fn_mod30" or "johnson_lmg" or "zb26" or
            "zb30" => 0.06f,
        "breda_m30" or "browning_1919a4" or "browning_30cal" or
            "c96" or "c96_712" or "c96stock" or
            "c96stock_712" or "dp28" or "dt" or
            "fm_24_29" or "m60" or "madsen24h" or
            "mg30_31m" or "mg30_43m" or "mg34" or
            "mg42" or "mp44" or "type11_lmg" or
            "type96" or "type99" => 0.08f,
        "mosin_sawedoff" => 0.1f,
        _ => null
    };

    internal static float? Mounted(string unit, string weapon) => weapon switch
    {
        "TWD_bren_mag100" => unit == "BRENCARRIER100RND" ? .06f : .08f,
        "TWD_mg17_multi" => unit is "PANZERIII" or "PANZERIIIE" or "PANZERIIIF" or "PANZERIIIG" ? .12f : .08f,
        "TWD_mg42_mag" => unit == "PANZERIA" ? .08f : .1f,
        "TWD_75mm_m1" when unit is "M8SCOTT" or "LVTA4" or "M1A175MM" => .15f,
        "TWD_122mm_m30" => unit == "SU122" ? .1f : .08f,
        "TWD_boys_at_rifle_mag5" => 0.01f,
        "TWD_type97_at_mag7" => 0.04f,
        "TWD_bren_mag30" => 0.06f,
        "ER2_TWD_BredaSAFAT_multi" or "ER2_TWD_I16_wing_ShKAS" or "ER2_TWD_MAC1934_multi" or
            "ER2_TWD_MGFFM_multi" or "ER2_TWD_MGFF_multi" or "ER2_TWD_MK103_multi" or
            "ER2_TWD_Type99_fixed" or "ER2_TWD_Type99_rear" or "ERRFO_TWD_Ki30_Type89_front" or
            "ERRFO_TWD_Ki30_Type89_rear" or "TWD_100mm_d10s" or "TWD_122mm_d25t" or
            "TWD_20mm_36m_belt" or "TWD_30mm_mk108" or
            "TWD_30mm_mk108_multi" or "TWD_57mm_zis2" or "TWD_75mm_43m" or
            "TWD_75mm_l48" or "TWD_76mm_m1" or "TWD_76mm_m7" or
            "TWD_76mm_qf17" or "TWD_85mm_zis53" or "TWD_88mm_AA" or
            "TWD_88mm_kwk36" or "TWD_88mm_pak43" or "TWD_90mm_m3" or
            "TWD_Besa15mm" or "TWD_Browning30Cal" or "TWD_Browning30Cal_multi" or
            "TWD_Browning50Cal" or "TWD_Browning50Cal_multi" or "TWD_Flak38AA_mag20" or
            "TWD_Gebauer_34_40m" or "TWD_Hispano20mm" or "TWD_MG131_13_mag250_multi" or
            "TWD_MG151_20_mag40_multi" or "TWD_MG30" or "TWD_ShVAK_20mm_belt" or
            "TWD_VYa-23_mag40_x2" or "TWD_ZB57_Besa" or "TWD_ammo_20mm_fc_smod39" or
            "TWD_ammo_20mm_flak" or "TWD_ammo_strip_8x50_lebel" or "TWD_breda37_belt" or
            "TWD_breda38_belt" or "TWD_breda_SAFATs_belt_multi" or "TWD_cal303_belt" or
            "TWD_cal303_belt_multi" or "TWD_cal303_belt_x8" or "TWD_dp28_mag49_multi" or
            "TWD_dshk_mag300" or "TWD_dt29_mag63" or "TWD_mac31_belt" or
            "TWD_madsen24h_mag32" or "TWD_maxim_belt" or "TWD_maxim_belt_multi" or
            "TWD_mg34_belt" or "TWD_mg34_mag" or "TWD_shwarzlose_31m" or
            "TWD_type24_hmg" or "TWD_type92_belt" or "TWD_type92_mag_multi" or
            "TWD_type97_belt" or "TWD_type97_belt_multi" or "TWD_type99_20mm_mag20" => 0.08f,
        "TWD_37mm_ns37" or "TWD_37mm_ns37_mag10" or "TWD_45mm_ns45" or
            "TWD_mg42_belt" => 0.1f,
        "TWD_37mm_bk37" or "TWD_breda38_belt_multi" => 0.12f,
        "TWD_127_hvar_rocket" when unit=="P51D20M8" => 0.15f,
        "TWD_230mm_petard_he" => 0.15f,
        // Independent uniform yaw/pitch in [-a,a] degrees. For CEP radius r
        // (radians), a² = 2 integral[0,r] acos(cos(r)/cos(x)) dx in rad².
        "TWD_127_hvar_rocket" or "TWD_127_hvar_rocket_x8" or "TWD_RBS-82Rocket" => 1.436204f, // 20 mrad
        "TWD_RP-3Rocket" => 2.154329f, // 30 mrad
        "TWD_WGr21Rocket" => 2.872480f, // 40 mrad
        "TWD_Flak38AA_mag20_multi" or "TWD_Type96AA_mag15_x3" => 0.24f,
        _ => null
    };
}
