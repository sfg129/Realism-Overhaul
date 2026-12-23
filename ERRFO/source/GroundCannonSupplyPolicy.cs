namespace ERRFO;

// Authoritative shell supply totals (including the chambered round at spawn/resupply)
// statically bound per ground vehicle. Private errfo_* shell clones resolve back to
// their donor bullet_id so every supply/loadout path shares one single source of truth.
internal static class GroundCannonSupplyPolicy
{
    private static readonly Dictionary<string, string> canonicalIds = BuildCanonicalIds();

    private static Dictionary<string, string> BuildCanonicalIds()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SixPounderPolicy.Early] = "57mm_6pounder_ap",
            [SixPounderPolicy.Late] = "57mm_6pounder_ap",
        };
        foreach (var rule in GroundWeaponPolicy.Rules)
            if (!map.ContainsKey(rule.Id)) map[rule.Id] = rule.Donor;
        return map;
    }

    internal static string Canonical(string ammoId) =>
        canonicalIds.TryGetValue(ammoId, out var donor) ? donor : ammoId;

    private static readonly Dictionary<(string Vehicle, string Ammo), int> totals = BuildTotals();

    private static Dictionary<(string Vehicle, string Ammo), int> BuildTotals()
    {
        var d = new Dictionary<(string Vehicle, string Ammo), int>();
        void Add(string vehicle, params (string Ammo, int Total)[] slots)
        {
            string key = GroundWeaponPolicy.Normalize(vehicle);
            foreach (var (ammo, total) in slots)
                d.Add((key, ammo), total);
        }
        // Fixed mounts and the ship battery. Bind by shell ID, independent of slot order.
        Add("37mm_M3", ("37mm_l45_ap", 50), ("37mm_l45_aphe", 60));
        Add("M1937 1-K", ("37mm_sa18_he", 60), ("37mm_sa18_ap", 50));
        Add("Ger Pak 36", ("37mm_l45_ap", 50), ("37mm_l45_aphe", 60));
        Add("M1937 19-K", ("45mm_19k_aphe", 50), ("45mm_19k_he", 60));
        Add("M1937 53-K", ("45mm_19k_aphe", 50), ("45mm_19k_he", 60));
        Add("Jap 47mm", ("47mm_type1_he", 60), ("47mm_type1_ap", 50));
        Add("Ger Pak 38", ("50mm_l43_he", 60), ("50mm_l43_ap", 50));
        Add("M1 Gun 57mm", ("57mm_6pounder_he", 60), ("57mm_6pounder_ap", 50));
        Add("QF6 Pounder", ("57mm_6pounder_he", 60), ("57mm_6pounder_ap", 50));
        Add("QF6 Pounder MkV", ("57mm_6pounder_he", 60), ("57mm_6pounder_ap", 50));
        Add("Ger Pak 40", ("75mm_l43_he", 50), ("75mm_l43_ap", 40));
        Add("Zis-3", ("76mm_zis3_he", 60), ("76mm_zis3_ap", 40), ("76mm_zis3_heat", 10));
        Add("QF 25-Pounder", ("87mm_qf25_he", 60), ("87mm_qf25_ap", 40), ("87mm_qf25_smoke", 20));
        Add("QF 25-Pounder LW", ("87mm_qf25_he", 60), ("87mm_qf25_ap", 40), ("87mm_qf25_smoke", 20));
        Add("Type92 10cm", ("100mm_type92_he", 40), ("100mm_type92_aphe", 30), ("100mm_type92_smoke", 20));
        Add("15mm GPF", ("155mm_m3_he", 40), ("155mm_m3_aphe", 30), ("155mm_m3_smoke", 20));
        Add("M1A1 75mm", ("75mm_m1_he", 60), ("75mm_m1_heat", 40));
        Add("Ger Flak 88", ("88mm_flak_he", 40), ("88mm_flak_ap", 40), ("88mm_flak_tf_flak", 20));
        Add("Ger Flak 88 Shield", ("88mm_flak_he", 40), ("88mm_flak_ap", 40), ("88mm_flak_tf_flak", 20));
        Add("Type10 12cm", ("120mm_type10_he", 40), ("120mm_type10_aphe", 20), ("120mm_type10_tf_flak", 20));
        Add("Type10 12cm Shield", ("120mm_type10_he", 40), ("120mm_type10_aphe", 20), ("120mm_type10_tf_flak", 20));
        Add("I5cm Sig33", ("150mm_sig33_he", 40), ("150mm_sig33_aphe", 20), ("150mm_sig33_smoke", 20));
        Add("Mortar GER", ("m1_mortar_he", 80), ("m1_mortar_smoke", 40));
        Add("Mortar USA", ("m1_mortar_he", 80), ("m1_mortar_smoke", 40));
        Add("Mortar JAP", ("m1_mortar_he", 80), ("m1_mortar_smoke", 40));
        Add("M-13_Launcher", ("114mm_rocket", 160));
        Add("TbtsK 150mm", ("150mm_sfh13_he", 60));
        Add("Battleship Gun Variant", ("naval_203mm_he", 80), ("naval_203mm_aphe", 60), ("naval_203mm_smoke", 40));
        Add("Anzio Express", ("krupp_k5_he", 60));
        Add("Battleship USA 1", ("naval_203mm_he", 80), ("naval_203mm_aphe", 60), ("naval_203mm_smoke", 40));
        Add("BA-11", ("45mm_20k_he", 60), ("45mm_20k_ap", 44));
        Add("BT5", ("45mm_20k_he", 75), ("45mm_20k_ap", 40));
        Add("BT7", ("45mm_20k_he", 112), ("45mm_20k_ap", 60));
        Add("BT7 obr 1937", ("45mm_20k_he", 120), ("45mm_20k_ap", 68));
        Add("Centaur MK4", ("95mm_qf95_he", 24), ("95mm_qf95_heat", 20), ("95mm_qf95_smoke", 6));
        Add("Char B1", ("75mm_sa35_he", 47), ("75mm_sa35_aphe", 30), ("47mm_sa35_he", 30), ("47mm_sa35_aphe", 20));
        Add("Churchill AVRE Petard", ("230mm_petard_he", 16));
        Add("Churchill Crocodile", ("75mm_mkv_he", 44), ("75mm_mkv_ap", 30), ("75mm_mkv_smoke", 10));
        Add("Churchill MK III", ("57mm_6pounder_he", 50), ("57mm_6pounder_ap", 35));
        Add("Churchill MK VII", ("75mm_mkv_he", 44), ("75mm_mkv_ap", 30), ("75mm_mkv_smoke", 10));
        Add("Comet", ("75mm_l48_he", 32), ("75mm_l48_ap", 24), ("75mm_l48_smoke", 5));
        Add("Cromwell", ("75mm_mkv_he", 32), ("75mm_mkv_ap", 24), ("75mm_mkv_smoke", 8));
        Add("Crusader MK1", ("40mm_2pounder_he", 60), ("40mm_2pounder_ap", 40));
        Add("Crusader MK2", ("40mm_2pounder_he", 60), ("40mm_2pounder_ap", 40));
        Add("Crusader MK3", ("57mm_6pounder_he", 35), ("57mm_6pounder_ap", 30));
        Add("Daimler MKII", ("40mm_2pounder_he", 32), ("40mm_2pounder_ap", 20));
        Add("FT-17", ("37mm_sa18_he", 80), ("37mm_sa18_ap", 60));
        Add("Hetzer", ("75mm_l48_he", 20), ("75mm_l48_ap", 16), ("75mm_l48_smoke", 5));
        Add("Humber MKIV", ("37mm_m5_he", 30), ("37mm_m5_ap", 20));
        Add("IS-2", ("122mm_d25t_he", 16), ("122mm_d25t_ap", 12));
        Add("IS-2 1944", ("122mm_d25t_he", 16), ("122mm_d25t_ap", 12));
        Add("IS-2 1944 DSHK", ("122mm_d25t_he", 16), ("122mm_d25t_ap", 12));
        Add("ISU-122", ("122mm_d25t_he", 18), ("122mm_d25t_ap", 12));
        Add("ISU-122S", ("122mm_d25t_he", 18), ("122mm_d25t_ap", 12));
        Add("ISU-122S DSHK", ("122mm_d25t_he", 18), ("122mm_d25t_ap", 12));
        Add("ISU-152", ("152mm_ml20s_he", 12), ("152mm_ml20s_aphe", 8));
        Add("ISU-152 DSHK", ("152mm_ml20s_he", 12), ("152mm_ml20s_aphe", 8));
        Add("Jagdpanther G1", ("88mm_pak43_he", 25), ("88mm_pak43_ap", 16), ("88mm_pak43_smoke", 8));
        Add("Jagdpanther G1 Winter", ("88mm_pak43_he", 25), ("88mm_pak43_ap", 16), ("88mm_pak43_smoke", 8));
        Add("Jagdpanzer IV 162", ("75mm_l48_he", 40), ("75mm_l48_ap", 30), ("75mm_l48_smoke", 9));
        Add("Jagdpanzer IV 162_1", ("75mm_l70_he", 30), ("75mm_l70_ap", 25));
        Add("KV1", ("76mm_l11_he", 70), ("76mm_l11_ap", 41));
        Add("KV2", ("152mm_zis53_he", 20), ("152mm_zis53_aphe", 16));
        Add("LVTA1", ("37mm_m5_he", 64), ("37mm_m5_ap", 40));
        Add("LVTA4", ("75mm_m1_he", 60), ("75mm_m1_heat", 40));
        Add("M10 Achilles", ("76mm_qf17_he", 20), ("76mm_qf17_ap", 24), ("76mm_qf17_smoke", 6));
        Add("M10 Wolverine", ("76mm_m7_he", 24), ("76mm_m7_ap", 24), ("76mm_m7_smoke", 6));
        Add("M10 Wolverine 1943", ("76mm_m7_he", 24), ("76mm_m7_ap", 24), ("76mm_m7_smoke", 6));
        Add("M10 Wolverine 1944", ("76mm_m7_he", 24), ("76mm_m7_ap", 24), ("76mm_m7_smoke", 6));
        Add("M10 Wolverine Winter", ("76mm_m7_he", 24), ("76mm_m7_ap", 24), ("76mm_m7_smoke", 6));
        Add("M12 GMC", ("155mm_m3_he", 30), ("155mm_m3_aphe", 20), ("155mm_m3_smoke", 10));
        Add("M13_40", ("47mm_mod1935_he", 50), ("47mm_mod1935_aphe", 40));
        Add("M14_41", ("47mm_mod1935_he", 42), ("47mm_mod1935_aphe", 35));
        Add("M3 Grant", ("75mm_m2_he", 35), ("75mm_m2_ap", 30), ("37mm_m5_he", 78), ("37mm_m5_ap", 50));
        Add("M3 Half-Track 7.5cm GMC", ("75mm_m2_he", 30), ("75mm_m2_ap", 30));
        Add("M3 Lee", ("75mm_m3_he", 30), ("75mm_m3_ap", 20), ("37mm_m5_he", 109), ("37mm_m5_ap", 70));
        Add("M3 Lee A5", ("75mm_m3_he", 30), ("75mm_m3_ap", 20), ("37mm_m5_he", 109), ("37mm_m5_ap", 70));
        Add("M3 Lee M2", ("75mm_m2_he", 30), ("75mm_m2_ap", 20), ("37mm_m5_he", 109), ("37mm_m5_ap", 70));
        Add("M3 Stuart", ("37mm_m5_he", 104), ("37mm_m5_ap", 70));
        Add("M3 Stuart uk", ("37mm_m5_he", 104), ("37mm_m5_ap", 70));
        Add("M3 Stuart v1", ("37mm_m5_he", 66), ("37mm_m5_ap", 40));
        Add("M3 Stuart v1 UK", ("37mm_m5_he", 66), ("37mm_m5_ap", 40));
        Add("M36 Jackson", ("90mm_m3_he", 21), ("90mm_m3_ap", 20), ("90mm_m3_smoke", 6));
        Add("M3A0 1941 Stuart", ("37mm_m5_he", 63), ("37mm_m5_ap", 40));
        Add("M4 Flamethrower Sherman", ("75mm_m2_he", 47), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4 Sherman", ("75mm_m2_he", 57), ("75mm_m2_ap", 40));
        Add("M4 Sherman Calliope", ("75mm_m2_he", 47), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4 Sherman DD", ("75mm_m2_he", 47), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4 Sherman uk", ("75mm_m2_he", 57), ("75mm_m2_ap", 40));
        Add("M4 Sherman Winter", ("75mm_m2_he", 57), ("75mm_m2_ap", 40));
        Add("M4A0 1944 105 Sherman", ("105mm_m3_he", 30), ("105mm_m3_aphe", 24), ("105mm_m3_smoke", 12));
        Add("M4A0 1944 Sherman", ("75mm_m2_he", 47), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4A1 1942 Sherman", ("75mm_m2_he", 50), ("75mm_m2_ap", 40));
        Add("M4A1 1944 Sherman", ("75mm_m2_he", 45), ("75mm_m2_ap", 35), ("errfo_us75_sherman_smoke", 10));
        Add("M4A1 76w Sherman", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A2 1942 Sherman", ("75mm_m2_he", 57), ("75mm_m2_ap", 40));
        Add("M4A2 1943 Sherman", ("75mm_m2_he", 57), ("75mm_m2_ap", 40));
        Add("M4A2 1944 Sherman", ("75mm_m2_he", 54), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4A2 76 (Sov) Sherman", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A2E8 (Sov) Sherman", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A2E8 Sherman", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A2E8 Sherman Winter", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A3 105 Sherman", ("105mm_m3_he", 30), ("105mm_m3_aphe", 24), ("105mm_m3_smoke", 12));
        Add("M4A3 75 Sherman", ("75mm_m2_he", 54), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4A3 76 Sherman", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A3E2 76 Sherman", ("76mm_m1_he", 35), ("76mm_m1_ap", 28), ("76mm_m1_smoke", 8));
        Add("M4A3E2 Sherman", ("75mm_m3_he", 54), ("75mm_m3_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4A3E2 Sherman Winter", ("75mm_m3_he", 54), ("75mm_m3_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M4A3E8 105 Sherman", ("105mm_m3_he", 30), ("105mm_m3_aphe", 24), ("105mm_m3_smoke", 12));
        Add("M4A4 1943 Sherman", ("75mm_m2_he", 58), ("75mm_m2_ap", 40));
        Add("M4A4 1944 Sherman", ("75mm_m2_he", 48), ("75mm_m2_ap", 40), ("errfo_us75_sherman_smoke", 10));
        Add("M5A0 1942 Stuart", ("37mm_m5_he", 87), ("37mm_m5_ap", 60));
        Add("M5A1 1943 Stuart", ("37mm_m5_he", 87), ("37mm_m5_ap", 60));
        Add("M5A1 1944 Stuart", ("37mm_m5_he", 87), ("37mm_m5_ap", 60));
        Add("M7 Priest", ("105mm_m3_he", 30), ("105mm_m3_aphe", 24), ("105mm_m3_smoke", 15));
        Add("M8 Grayhound", ("37mm_m5_he", 45), ("37mm_m5_ap", 35));
        Add("M8 Scott", ("75mm_m1_he", 30), ("75mm_m1_heat", 16));
        Add("Marder I", ("75mm_l43_he", 28), ("75mm_l43_ap", 20));
        Add("Marder II", ("75mm_l43_he", 20), ("75mm_l43_ap", 17));
        Add("Marder II NV", ("75mm_l43_he", 20), ("75mm_l43_ap", 17));
        Add("Matilda MK2", ("40mm_2pounder_he", 53), ("40mm_2pounder_ap", 40));
        Add("Panzer 38(t)", ("37mm_l45_aphe", 50), ("37mm_l45_ap", 40));
        Add("Panzer iii", ("37mm_l43_aphe", 81), ("37mm_l43_ap", 50));
        Add("Panzer iii F", ("37mm_l43_aphe", 81), ("37mm_l43_ap", 50));
        Add("Panzer iii G", ("37mm_l43_aphe", 81), ("37mm_l43_ap", 50));
        Add("Panzer iii H", ("50mm_l43_he", 59), ("50mm_l43_ap", 40));
        Add("Panzer iii J", ("50mm_l43_he", 59), ("50mm_l43_ap", 40));
        Add("Panzer iii J1", ("50mm_l60_he", 48), ("50mm_l60_ap", 36));
        Add("Panzer iii L", ("50mm_l60_he", 48), ("50mm_l60_ap", 36));
        Add("Panzer iii M", ("50mm_l60_he", 48), ("50mm_l60_ap", 36));
        Add("Panzer iii N", ("75mm_l24_he", 30), ("75mm_l24_heat", 24), ("75mm_l24_smoke", 10));
        Add("Panzer iv", ("75mm_l43_he", 47), ("75mm_l43_ap", 40));
        Add("Panzer iv c", ("75mm_l24_he", 40), ("75mm_l24_heat", 30), ("75mm_l24_smoke", 10));
        Add("Panzer iv d", ("75mm_l24_he", 40), ("75mm_l24_heat", 30), ("75mm_l24_smoke", 10));
        Add("Panzer iv e", ("75mm_l24_he", 40), ("75mm_l24_heat", 30), ("75mm_l24_smoke", 10));
        Add("Panzer iv f1", ("75mm_l24_he", 40), ("75mm_l24_heat", 30), ("75mm_l24_smoke", 10));
        Add("Panzer iv f2", ("75mm_l43_he", 47), ("75mm_l43_ap", 40));
        Add("Panzer iv h", ("75mm_l48_he", 45), ("75mm_l48_ap", 35), ("75mm_l48_smoke", 7));
        Add("Panzer iv h lw", ("75mm_l48_he", 45), ("75mm_l48_ap", 35), ("75mm_l48_smoke", 7));
        Add("Panzer iv h Winter", ("75mm_l48_he", 45), ("75mm_l48_ap", 35), ("75mm_l48_smoke", 7));
        Add("Panzer iv j", ("75mm_l48_he", 45), ("75mm_l48_ap", 35), ("75mm_l48_smoke", 7));
        Add("Panzer iv j lw", ("75mm_l48_he", 45), ("75mm_l48_ap", 35), ("75mm_l48_smoke", 7));
        Add("Panzer Tiger", ("88mm_flak_he", 52), ("88mm_flak_ap", 40));
        Add("Panzer Tiger E", ("88mm_flak_he", 52), ("88mm_flak_ap", 40));
        Add("Panzer Tiger E ZM", ("88mm_flak_he", 52), ("88mm_flak_ap", 40));
        Add("Panzer Tiger H1 ZM", ("88mm_flak_he", 52), ("88mm_flak_ap", 40));
        Add("Panzer v Panther", ("75mm_l70_he", 49), ("75mm_l70_ap", 30));
        Add("Panzer V Panther A", ("75mm_l70_he", 49), ("75mm_l70_ap", 30));
        Add("Panzer V Panther A ZM", ("75mm_l70_he", 49), ("75mm_l70_ap", 30));
        Add("Panzer V Panther G", ("75mm_l70_he", 52), ("75mm_l70_ap", 30));
        Add("Panzer V Panther G NV", ("75mm_l70_he", 52), ("75mm_l70_ap", 30));
        Add("Panzer v Panther Winter", ("75mm_l70_he", 49), ("75mm_l70_ap", 30));
        Add("Panzerjager 35R", ("47mm_pzgr36t_he", 51), ("47mm_pzgr36t_ap", 35));
        Add("RenaultR35", ("37mm_sa18_he", 60), ("37mm_sa18_ap", 40));
        Add("RenaultR35 VDC", ("45mm_20k_he", 20), ("45mm_20k_ap", 15));
        Add("RenaultR35_German", ("37mm_sa18_he", 60), ("37mm_sa18_ap", 40));
        Add("RenaultR35_SA38", ("errfo_fr37sa38_he", 34), ("37mm_sa38_apc", 24));
        Add("Sdkfz234-2", ("50mm_l60_he", 30), ("50mm_l60_ap", 25));
        Add("Sdkfz234-3", ("75mm_l24_he", 24), ("75mm_l24_heat", 20), ("75mm_l24_smoke", 6));
        Add("SemoventeM40", ("75mm_mod1935_he", 20), ("75mm_mod1935_heat", 16), ("75mm_mod1935_ap", 8));
        Add("SemoventeM41", ("75mm_mod1935_he", 20), ("75mm_mod1935_heat", 16), ("75mm_mod1935_ap", 8));
        Add("SemoventeM42", ("75mm_mod1935_he", 20), ("75mm_mod1935_heat", 16), ("75mm_mod1935_ap", 8));
        Add("SemoventeM42_34", ("75mm_mod1939_he", 21), ("75mm_mod1939_heat", 16), ("75mm_mod1939_ap", 8));
        Add("Sherman Firefly", ("76mm_qf17_he", 40), ("76mm_qf17_ap", 30), ("76mm_qf17_smoke", 10));
        Add("Sherman Firefly UK", ("76mm_qf17_he", 40), ("76mm_qf17_ap", 30), ("76mm_qf17_smoke", 10));
        Add("Somua S35", ("47mm_sa35_he", 49), ("47mm_sa35_aphe", 35));
        Add("Somua S739(f)", ("47mm_sa35_he", 49), ("47mm_sa35_ger_ap", 35));
        Add("Stug iii", ("75mm_l48_he", 28), ("75mm_l48_ap", 20), ("75mm_l48_smoke", 6));
        Add("Stug iii B", ("75mm_l24_he", 20), ("75mm_l24_heat", 16), ("75mm_l24_smoke", 8));
        Add("Stug iii C", ("75mm_l24_he", 20), ("75mm_l24_heat", 16), ("75mm_l24_smoke", 8));
        Add("Stug iii D", ("75mm_l24_he", 20), ("75mm_l24_heat", 16), ("75mm_l24_smoke", 8));
        Add("Stug iii E", ("75mm_l24_he", 20), ("75mm_l24_heat", 16), ("75mm_l24_smoke", 8));
        Add("Stug iii F", ("75mm_l48_he", 28), ("75mm_l48_ap", 20), ("75mm_l48_smoke", 6));
        Add("Stug iii F8", ("75mm_l48_he", 28), ("75mm_l48_ap", 20), ("75mm_l48_smoke", 6));
        Add("Stug iii G LW", ("75mm_l48_he", 28), ("75mm_l48_ap", 20), ("75mm_l48_smoke", 6));
        Add("Stuh 42", ("105mm_lefh18_he", 18), ("105mm_lefh18_aphe", 12), ("105mm_lefh18_smoke", 6));
        Add("Sturm-Panzer 43", ("150mm_43l12_he", 18), ("150mm_43l12_aphe", 12), ("150mm_43l12_smoke", 8));
        Add("Sturmpanzer I Bison", ("150mm_sig33_he", 20), ("150mm_sig33_aphe", 15), ("150mm_sig33_smoke", 10));
        Add("SU-100", ("100mm_d10s_he", 18), ("100mm_d10s_ap", 15));
        Add("SU-122", ("122mm_m30_he", 18), ("122mm_m30_heat", 12), ("errfo_su122_smoke", 10));
        Add("SU-76", ("76mm_zis3_he", 40), ("76mm_zis3_ap", 20), ("76mm_zis3_heat", 10));
        Add("SU-85", ("85mm_zis53_he", 28), ("85mm_zis53_ap", 20));
        Add("SU-85M", ("85mm_zis53_he", 35), ("85mm_zis53_ap", 25));
        Add("T26", ("45mm_20k_he", 120), ("45mm_20k_ap", 85));
        Add("T34", ("76mm_lf34_he", 47), ("76mm_lf34_ap", 30));
        Add("T34 1940", ("76mm_l11_he", 47), ("76mm_l11_ap", 30));
        Add("T34 1941", ("76mm_lf34_he", 47), ("76mm_lf34_ap", 30));
        Add("T34 1942 OT", ("76mm_lf34_he", 47), ("76mm_lf34_ap", 30));
        Add("T34 1942 STZ", ("76mm_lf34_he", 47), ("76mm_lf34_ap", 30));
        Add("T34 1943", ("76mm_lf34_he", 60), ("76mm_lf34_ap", 40));
        Add("T34 1943 Late", ("76mm_lf34_he", 60), ("76mm_lf34_ap", 40));
        Add("T34-85", ("85mm_zis53_he", 35), ("85mm_zis53_ap", 25));
        Add("T34-85 OT", ("85mm_zis53_he", 35), ("85mm_zis53_ap", 25));
        Add("Tiger II", ("88mm_pak43_he", 35), ("88mm_pak43_ap", 25), ("88mm_pak43_smoke", 10));
        Add("Toldi IIA", ("40mm_mavag_he", 35), ("40mm_mavag_ap", 20));
        Add("Turan I", ("40mm_mavag_he", 61), ("40mm_mavag_ap", 40));
        Add("Turan I Skirts", ("40mm_mavag_he", 61), ("40mm_mavag_ap", 40));
        Add("Turan II", ("75mm_41m_he", 28), ("75mm_41m_ap", 16), ("75mm_41m_heat", 8));
        Add("Turan II Skirts", ("75mm_41m_he", 28), ("75mm_41m_ap", 16), ("75mm_41m_heat", 8));
        Add("Turan III", ("75mm_43m_he", 16), ("75mm_43m_ap", 10), ("75mm_43m_heat", 6));
        Add("Turan III Skirts", ("75mm_43m_he", 16), ("75mm_43m_ap", 10), ("75mm_43m_heat", 6));
        Add("Type 2 Boat Tank", ("37mm_type1_he", 72), ("37mm_type1_aphe", 60));
        Add("Type 2 Tank", ("37mm_type1_he", 72), ("37mm_type1_aphe", 60));
        Add("Type 4 Ke-Nu", ("57mm_type97_he", 42), ("57mm_type97_heat", 30));
        Add("Type 95 Tank", ("37mm_type1_he", 69), ("37mm_type1_aphe", 50));
        Add("Type 97 Tank", ("47mm_type1_he", 54), ("47mm_type1_ap", 40));
        Add("Type 97 Tank 47mm", ("57mm_type97_he", 70), ("57mm_type97_heat", 50));
        Add("Type 97 Te-Ke", ("37mm_type1_he", 47), ("37mm_type1_aphe", 40));
        Add("Type89 Yi-Go", ("57mm_type90_he", 60), ("57mm_type90_heat", 40));
        Add("Valentine", ("40mm_2pounder_he", 41), ("40mm_2pounder_ap", 30));
        Add("Vickers E Type B", ("47mm_3pounder_he", 30), ("47mm_3pounder_ap", 20));
        Add("Wespe", ("105mm_lefh18_he", 30), ("105mm_lefh18_aphe", 20), ("105mm_lefh18_smoke", 10));
        Add("Zrinyi I", ("75mm_43m_he", 28), ("75mm_43m_ap", 16), ("75mm_43m_heat", 8));
        Add("Zrinyi I Skirts", ("75mm_43m_he", 28), ("75mm_43m_ap", 16), ("75mm_43m_heat", 8));
        Add("Zis-2", ("57mm_zis2_he", 60), ("57mm_zis2_ap", 50));
        Add("Zrinyi II", ("105mm_mavag_he", 30), ("105mm_mavag_ap", 22));
        Add("Zrinyi II Skirts", ("105mm_mavag_he", 30), ("105mm_mavag_ap", 22));
        return d;
    }

    internal static bool TryGet(string vehicle, string ammoId, out int total)
    {
        if (string.IsNullOrEmpty(vehicle) || string.IsNullOrEmpty(ammoId)) { total = 0; return false; }
        string key = GroundWeaponPolicy.Normalize(vehicle);
        if (totals.TryGetValue((key, ammoId), out total)) return true;
        string canonical = Canonical(ammoId);
        return canonical != ammoId && totals.TryGetValue((key, canonical), out total);
    }

    internal static bool TryRule(string vehicle, string ammoId, out AmmoCapacityRule rule)
    {
        if (TryGet(vehicle, ammoId, out int total))
        {
            rule = new AmmoCapacityRule(vehicle, ammoId, total, 1, ReserveOnly: false);
            return true;
        }
        rule = default;
        return false;
    }

    internal static bool IsShellRule(AmmoCapacityRule rule) => rule.Capacity == 1 && !rule.ReserveOnly;
}
