namespace ERRFO;

// ER2 recording identities and format checks only. No audio data.
internal static class SoundCatalog
{
    internal static (int Channels,int Rate,int Frames) Format(string name)=>name switch
    {
        "30mm_Fire" => (2,48000,277312),
        "Bofors_Fire_Single" => (2,48000,236125),
        "Breda37_Fire_End" => (2,48000,159950),
        "Breda37_Fire_Loop" => (2,48000,56340),
        "Breda37_Fire_Start" => (2,48000,6260),
        "Bren_Fire_Loop" => (2,48000,41888),
        "Bren_Fire_Start" => (2,48000,5769),
        "Bren_Fire_Tail" => (2,48000,234837),
        "DT_Fire_End" => (2,48000,94714),
        "DT_Fire_Loop" => (2,48000,41888),
        "DT_Fire_Start" => (2,48000,5236),
        "Dist_Flak38_440RPM_Loop" => (2,48000,58901),
        "Dist_Flak38_440RPM_Tail" => (2,48000,265248),
        "Dist_MG_1100RPM_Loop" => (2,48000,41986),
        "Dist_MG_1100RPM_Tail" => (2,48000,135217),
        "Dist_MG_520RPM_Loop" => (2,48000,49945),
        "Dist_MG_520RPM_Tail" => (2,48000,139553),
        "Dist_MG_700RPM_Loop" => (2,48000,34034),
        "Dist_MG_700RPM_Tail" => (2,48000,44034),
        "Dist_MG_750RPM_End" => (2,48000,120281),
        "Dist_MG_750RPM_Loop" => (2,48000,65429),
        "Dist_SMG_450RPM_End" => (2,48000,126293),
        "Dist_SMG_450RPM_Loop" => (2,48000,38400),
        "Dist_Type96AA_300RPM_Loop" => (2,48000,57599),
        "Dist_Type96AA_300RPM_Tail" => (2,48000,161371),
        "FLAK38_Fire_End" => (2,48000,340223),
        "FLAK38_Fire_Loop" => (2,48000,59015),
        "FLAK38_Fire_Loop_Multi" => (2,48000,38674),
        "FLAK38_Fire_Start" => (2,48000,12744),
        "FLAK38_Fire_Start_Multi" => (2,48000,8336),
        "M1919 Browning_Fire_End" => (2,48000,223670),
        "M1919 Browning_Fire_Loop" => (2,48000,47418),
        "M1919 Browning_Fire_Loop_Multi" => (2,48000,47418),
        "M1919 Browning_Fire_Start" => (2,48000,7180),
        "M2Browning_Fire_End" => (2,48000,370108),
        "M2Browning_Fire_Loop" => (2,48000,47131),
        "M2Browning_Fire_Start" => (2,48000,10062),
        "MG34_Fire_End" => (2,48000,200226),
        "MG34_Fire_Loop" => (2,48000,48000),
        "MG34_Fire_Start" => (2,48000,3907),
        "MG42_Fire_End" => (2,48000,226670),
        "MG42_Fire_Loop" => (2,48000,75000),
        "MG42_Fire_Start" => (2,48000,3174),
        "Maxim_Fire_End" => (2,48000,292040),
        "Maxim_Fire_Loop" => (2,48000,60923),
        "Maxim_Fire_Start" => (2,48000,6443),
        "Multi_M2Browning_Fire_Loop" => (2,48000,43533),
        "Multi_M2Browning_Fire_Start" => (2,48000,7502),
        "Multi_Maxim_Fire_End" => (2,48000,265945),
        "Multi_Maxim_Fire_Loop" => (2,48000,45480),
        "Multi_Maxim_Fire_Start" => (2,48000,6962),
        "Type11_Fire_End" => (2,48000,257701),
        "Type11_Fire_Loop" => (2,48000,46080),
        "Type11_Fire_Start" => (2,48000,5760),
        "Type24MG_Fire_End" => (2,48000,229474),
        "Type24MG_Fire_Loop" => (2,48000,63999),
        "Type24MG_Fire_Start" => (2,48000,6400),
        "Type92_Fire_End" => (2,48000,82955),
        "Type92_Fire_Loop" => (2,48000,62600),
        "Type92_Fire_Start" => (2,48000,6260),
        "Type96AA_Fire_End" => (2,48000,247577),
        "Type96AA_Fire_Loop" => (2,48000,48001),
        "Type96AA_Fire_Start" => (2,48000,16403),
        "ZB53_end" => (2,48000,179301),
        "ZB53_loop" => (2,48000,57600),
        "ZB53_start" => (2,48000,3840),
        "antiair_fire-01" => (2,44100,123598),
        "cannon_fire_distance_3" => (2,44100,158976),
        "distantfire_flak_aa" => (2,44100,149101),
        "flamer_loop" => (2,44100,108839),
        "flamer_start" => (2,44100,16316),
        "flamer_stop" => (2,44100,68002),
        "nebelwerfer_fire" => (2,48000,448308),
        _=>default
    };
    // Checked only for guns already selected by an RO audio rule.
    internal static string?[]? Bank(string id)=>id switch
    {
        "TWD_114mm_rocket" or "TWD_127_hvar_rocket" or "TWD_127_hvar_rocket_x8" or "TWD_RBS-82Rocket" or "TWD_RP-3Rocket" or "TWD_WGr21Rocket" =>
            new string?[]{"nebelwerfer_fire",null,null,null,null,null,null},
        "TWD_150mm_rocket" =>
            new string?[]{"nebelwerfer_fire",null,null,null,"cannon_fire_distance_3",null,null},
        "TWD_37mm_ns37_mag10" =>
            new string?[]{null,"Type96AA_Fire_Start","Type96AA_Fire_Loop","Type96AA_Fire_End",null,"Dist_Type96AA_300RPM_Tail","Dist_Type96AA_300RPM_Loop"},
        "TWD_Besa15mm" or "TWD_Flak38AA_mag20" or "TWD_Hispano20mm" or "TWD_MG151_20_mag40_multi" or "TWD_ShVAK_20mm_belt" =>
            new string?[]{null,"FLAK38_Fire_Start","FLAK38_Fire_Loop","FLAK38_Fire_End",null,"Dist_Flak38_440RPM_Loop","Dist_Flak38_440RPM_Tail"},
        "TWD_Browning30Cal" =>
            new string?[]{null,"M1919 Browning_Fire_Start","M1919 Browning_Fire_Loop","M1919 Browning_Fire_End",null,"Dist_MG_520RPM_Loop","Dist_MG_520RPM_Tail"},
        "TWD_Browning30Cal_multi" =>
            new string?[]{null,"M1919 Browning_Fire_Start","M1919 Browning_Fire_Loop_Multi","M1919 Browning_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_Browning50Cal" =>
            new string?[]{null,"M2Browning_Fire_Start","M2Browning_Fire_Loop","M2Browning_Fire_End",null,"Dist_MG_700RPM_Loop","Dist_MG_700RPM_Tail"},
        "TWD_Browning50Cal_multi" =>
            new string?[]{null,"Multi_M2Browning_Fire_Start","Multi_M2Browning_Fire_Loop","M2Browning_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_Flak38AA_mag20_multi" =>
            new string?[]{null,"FLAK38_Fire_Start_Multi","FLAK38_Fire_Loop_Multi","FLAK38_Fire_End",null,"Dist_Flak38_440RPM_Loop","Dist_Flak38_440RPM_Tail"},
        "TWD_MG131_13_mag250_multi" or "TWD_mg17_multi" or "TWD_mg42_belt" or "TWD_mg42_mag" =>
            new string?[]{null,"MG42_Fire_Start","MG42_Fire_Loop","MG42_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_Type96AA_mag15_x3" or "TWD_type99_20mm_mag20" =>
            new string?[]{null,"Type96AA_Fire_Start","Type96AA_Fire_Loop","Type96AA_Fire_End",null,"Dist_Type96AA_300RPM_Loop","Dist_Type96AA_300RPM_Tail"},
        "TWD_VYa-23_mag40_x2" =>
            new string?[]{null,"FLAK38_Fire_Start","FLAK38_Fire_Loop","FLAK38_Fire_End",null,"FLAK38_Fire_Loop","FLAK38_Fire_End"},
        "TWD_ZB57_Besa" =>
            new string?[]{null,"ZB53_start","ZB53_loop","ZB53_end",null,"Dist_MG_750RPM_Loop","Dist_MG_750RPM_End"},
        "TWD_ammo_flamethrower_1" =>
            new string?[]{null,"flamer_start","flamer_loop","flamer_stop",null,null,null},
        "TWD_breda37_belt" or "TWD_breda38_belt" =>
            new string?[]{null,"Breda37_Fire_Start","Breda37_Fire_Loop","Breda37_Fire_End",null,"Dist_MG_520RPM_Loop","Dist_MG_520RPM_Tail"},
        "TWD_breda38_belt_multi" or "TWD_mg34_belt" or "TWD_mg34_mag" =>
            new string?[]{null,"MG34_Fire_Start","MG34_Fire_Loop","MG34_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_breda_SAFATs_belt_multi" =>
            new string?[]{null,"Multi_Maxim_Fire_Start","Multi_Maxim_Fire_Loop","Multi_Maxim_Fire_End",null,"Dist_Flak38_440RPM_Loop","Dist_Flak38_440RPM_Tail"},
        "TWD_bren_mag100" or "TWD_bren_mag30" or "TWD_lewis_gun_mag47" =>
            new string?[]{null,"Bren_Fire_Start","Bren_Fire_Loop","Bren_Fire_Tail",null,"Dist_MG_520RPM_Loop","Dist_MG_520RPM_Tail"},
        "TWD_cal303_belt" =>
            new string?[]{null,"Type24MG_Fire_Start","Type24MG_Fire_Loop","Type24MG_Fire_End",null,"Dist_SMG_450RPM_Loop","Dist_SMG_450RPM_End"},
        "TWD_cal303_belt_x8" =>
            new string?[]{null,"Multi_Maxim_Fire_Start","Multi_Maxim_Fire_Loop","Maxim_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_dp28_mag49_multi" or "TWD_maxim_belt_multi" or "TWD_type92_mag_multi" or "TWD_type97_belt_multi" =>
            new string?[]{null,"Multi_Maxim_Fire_Start","Multi_Maxim_Fire_Loop","Multi_Maxim_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_dshk_mag300" =>
            new string?[]{null,"M2Browning_Fire_Start","M2Browning_Fire_Loop","M2Browning_Fire_End",null,"Dist_MG_520RPM_Loop","Dist_MG_520RPM_Tail"},
        "TWD_dt29_mag63" =>
            new string?[]{null,"DT_Fire_Start","DT_Fire_Loop","DT_Fire_End",null,"Dist_MG_520RPM_Loop","Dist_MG_520RPM_Tail"},
        "TWD_maxim_belt" =>
            new string?[]{null,"Maxim_Fire_Start","Maxim_Fire_Loop","Maxim_Fire_End",null,"Dist_MG_1100RPM_Loop","Dist_MG_1100RPM_Tail"},
        "TWD_type92_belt" =>
            new string?[]{null,"Type92_Fire_Start","Type92_Fire_Loop","Type92_Fire_End",null,"Dist_MG_520RPM_Loop","Dist_MG_520RPM_Tail"},
        "TWD_type97_belt" =>
            new string?[]{null,"Maxim_Fire_Start","Maxim_Fire_Loop","Maxim_Fire_End",null,"Dist_SMG_450RPM_Loop","Dist_SMG_450RPM_End"},
        _=>null
    };
}
