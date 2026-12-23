namespace ERRFO;

internal static class OrdnanceBeltPolicy
{
    internal static readonly SupportFamily[] Families = {
        new("mg17","7.92mm MG 17","7.92mm","792mm",760,new[]{0,1,2,3},new[]{
            new SupportRound("AP-I",ShellType.AP,false,12f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("AP-T",ShellType.AP,true,10f,new float[]{7f,3f,1f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("mg15","7.92mm MG 15","7.92mm","792mm",760,new[]{3,1,1,0,2},new[]{
            new SupportRound("AP-I",ShellType.AP,false,12f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("AP-T",ShellType.AP,true,10f,new float[]{7f,3f,1f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("mg81","7.92mm MG 81","7.92mm","792mm",760,new[]{3,1,1,0,2},new[]{
            new SupportRound("AP-I",ShellType.AP,false,12f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("AP-T",ShellType.AP,true,10f,new float[]{7f,3f,1f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("mg81z","7.92mm MG 81Z","7.92mm","792mm",760,new[]{3,1,1,0,2},new[]{
            new SupportRound("AP-I",ShellType.AP,false,12f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("AP-T",ShellType.AP,true,10f,new float[]{7f,3f,1f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("mg131","13mm MG 131","13mm","13mm_mg131",750,new[]{0,1,2},new[]{
            new SupportRound("AP-T",ShellType.AP,true,15f,new float[]{19f,8f,4f,1f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,13f,new float[]{8f,4f,1f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("IT",ShellType.AP,true,16f,new float[]{16f,7f,3f,1f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("mgff","20mm MG FF","20mm","20mm_mg151",585,new[]{0,1,2,2},new[]{
            new SupportRound("APHE",ShellType.APHE,false,90f,new float[]{16f,8f,6f,4f},0.3f,6,60f,true,true,"impactFX_autocannon",false),
            new SupportRound("IT",ShellType.AP,true,100f,new float[]{7f,4f,3f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("FI-T",ShellType.HE,true,100f,new float[]{11f},0.9f,4,60f,true,false,"impactFX_autocannon",false) }),
        new("mgffm","20mm MG FF/M","20mm","20mm_mg151",585,new[]{0,1,2},new[]{
            new SupportRound("APHE",ShellType.APHE,false,90f,new float[]{16f,8f,6f,4f},0.3f,6,60f,true,true,"impactFX_autocannon",false),
            new SupportRound("IT",ShellType.AP,true,100f,new float[]{7f,4f,3f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("HEI",ShellType.HE,false,100f,new float[]{11f},0.9f,7,85f,true,false,"impactFX_autocannon",false) }),
        new("mg151","20mm MG 151","20mm","20mm_mg151",700,new[]{0,1,2,2},new[]{
            new SupportRound("AP-I",ShellType.AP,false,100f,new float[]{27f,14f,7f,2f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IT",ShellType.AP,true,100f,new float[]{7f,4f,3f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("HEI",ShellType.HE,false,100f,new float[]{11f},0.9f,6,75f,true,false,"impactFX_autocannon",false) }),
        new("mk108","30mm MK 108","30mm","30mm_mk108_aphe",500,new[]{0,0,0,1},new[]{
            new SupportRound("HEI-T",ShellType.HE,true,164f,new float[]{14f},1.4f,11,90f,true,false,"impactFX_autocannon",false),
            new SupportRound("HEF-I",ShellType.HE,false,164f,new float[]{9f},1.6f,9,80f,true,false,"impactFX_autocannon",false) }),
        new("mk103","30mm MK 103","30mm","30mm_mk108_aphe",700,new[]{0,1,2},new[]{
            new SupportRound("AP-I",ShellType.AP,false,152f,new float[]{58f,44f,33f,19f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEI-T",ShellType.HE,true,152f,new float[]{14f},1.4f,11,90f,true,false,"impactFX_autocannon",false),
            new SupportRound("SAPHEI-T",ShellType.HE,true,152f,new float[]{38f,28f,20f,11f},0.8f,11,80f,true,true,"impactFX_autocannon",false) }),
        new("bk37","37mm BK3.7","37mm","37mm_bk37_aphe",900,new[]{0,1},new[]{
            new SupportRound("HVAP-T",ShellType.AP,true,180f,new float[]{80f,55f,38f,18f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEF-T",ShellType.HE,true,192f,new float[]{11f},3f,6,120f,true,false,"explosion_medium",false) }),
        new("safat","12.7mm Breda-SAFAT","12.7mm","127x81_SR",760,new[]{0,1,2,3,4},new[]{
            new SupportRound("AP",ShellType.AP,false,15f,new float[]{21f,12f,7f,3f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AP-I",ShellType.AP,false,16f,new float[]{20f,11f,6f,2f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEF",ShellType.HE,false,15f,new float[]{4f},0.2f,2,18f,true,false,"impactFX_autocannon",true),
            new SupportRound("API-T",ShellType.AP,true,16f,new float[]{19f,10f,5f,1f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("I",ShellType.AP,false,16f,new float[]{13f,7f,3f,1f},0f,0,0f,false,false,"",false) }),
        new("mac1934","7.5mm MAC1934","7.5mm","750x54_mas",830,new[]{0,0,1,1,2},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("I",ShellType.AP,false,12f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"",false),
            new SupportRound("T",ShellType.AP,true,10f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("type97","7.7mm Type97","7.7mm","770x58mm_jap",744,new[]{0,1,0,2},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("T",ShellType.AP,true,10f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("type89","7.7mm Type89","7.7mm","770x58mm_jap",800,new[]{0,1,0,2},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("T",ShellType.AP,true,10f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("type92","7.7mm Type92","7.7mm","770x58mm_jap",744,new[]{0,1,0,2},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("T",ShellType.AP,true,10f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("type97_ground","7.7mm Type97","7.7mm","770x58mm_jap",724,new[]{0,1,0,2},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,12f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("T",ShellType.AP,true,10f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("type92_ground","7.7mm Type92","7.7mm","770x58mm_jap",732,new[]{0,1,0,2},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,9f,new float[]{2f,0f,0f,0f},0f,0,0f,true,false,"errfo_incendiary_impact_small",false),
            new SupportRound("T",ShellType.AP,true,10f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("type99m1","20 mm Type 99","20mm","20mm_type97",650,new[]{0,1,2},new[]{
            new SupportRound("APHE",ShellType.APHE,false,90f,new float[]{22f,14f,8f,4f},0.3f,6,60f,true,true,"impactFX_autocannon",false),
            new SupportRound("T",ShellType.AP,true,100f,new float[]{19f,12f,7f,4f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEF",ShellType.HE,false,90f,new float[]{11f},0.75f,6,64f,true,false,"impactFX_autocannon",false) }),
        new("type99m2","20 mm Type 99","20mm","20mm_type97",650,new[]{0,1,2},new[]{
            new SupportRound("APHE",ShellType.APHE,false,104f,new float[]{26f,17f,10f,4f},0.3f,6,60f,true,true,"impactFX_autocannon",false),
            new SupportRound("T",ShellType.AP,true,100f,new float[]{19f,12f,7f,4f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("FI",ShellType.HE,false,108f,new float[]{6f},0.8f,4,64f,true,false,"impactFX_autocannon",false) }),
        new("flak38","20mm FlaK38","20mm","20mm_flak",800,new[]{0,1,1,1},new[]{
            new SupportRound("API-T",ShellType.AP,true,110f,new float[]{37f,23f,14f,5f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEFI-T",ShellType.HE,true,110f,new float[]{6f},0.8f,6,64f,true,false,"impactFX_autocannon",false) }),
        new("kwk30","20mm KwK30","20mm","20mm_flak",780,new[]{0,1},new[]{
            new SupportRound("API-T",ShellType.AP,true,110f,new float[]{37f,23f,14f,5f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEFI-T",ShellType.HE,true,110f,new float[]{6f},0.8f,6,64f,true,false,"impactFX_autocannon",false) }),
        new("kwk38","20mm KwK38","20mm","20mm_flak",780,new[]{0,1},new[]{
            new SupportRound("API-T",ShellType.AP,true,110f,new float[]{37f,23f,14f,5f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEFI-T",ShellType.HE,true,110f,new float[]{6f},0.8f,6,64f,true,false,"impactFX_autocannon",false) }),
        new("breda20","20mm Breda Mod.35","20mm","20mm_type97",838,new[]{0,1},new[]{
            new SupportRound("API-T",ShellType.AP,true,110f,new float[]{38f,27f,19f,10f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEFI-T",ShellType.HE,true,110f,new float[]{6f},0.8f,6,64f,true,false,"impactFX_autocannon",false) }),
        new("type98","20mm Type98","20mm","20mm_type99",792,new[]{0,1},new[]{
            new SupportRound("API-T",ShellType.AP,true,108f,new float[]{39f,28f,18f,8f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEFI-T",ShellType.HE,true,108f,new float[]{11f},0.75f,6,60f,true,false,"impactFX_autocannon",false) }),
        new("type96","25mm Type96","25mm","25mm_type96",820,new[]{0,1,2,3},new[]{
            new SupportRound("AP-T",ShellType.AP,true,104f,new float[]{42f,32f,24f,16f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEI",ShellType.HE,false,104f,new float[]{6f},0.7f,6,75f,true,false,"impactFX_autocannon",false),
            new SupportRound("HEF-T",ShellType.HE,true,104f,new float[]{6f},0.8f,4,64f,true,false,"impactFX_autocannon",false),
            new SupportRound("HEF",ShellType.HE,false,100f,new float[]{6f},0.7f,6,64f,true,false,"impactFX_autocannon",false) }),
        new("solothurn20","20mm Fucile Controcarri S Mod.39","20mm","20mm_type97",853,new[]{0},new[]{
            new SupportRound("API-T",ShellType.AP,true,110f,new float[]{38f},0f,0,0f,false,false,"impactFX_autocannon",false,NativeFalloff:true) }),
        new("besa15","15mm BESA","15mm","15mm_besa",883,new[]{0,1},new[]{
            new SupportRound("AP",ShellType.AP,false,24f,new float[]{33f,27f,19f,10f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("AP-T",ShellType.AP,true,24f,new float[]{31f,23f,15f,7f},0f,0,0f,false,false,"impactFX_autocannon",false) })
    };
    internal static bool Potential(string weapon) => weapon is "TWD_mg17_multi" or "TWD_mg34_belt" or "TWD_MG131_13_mag250_multi"
        or AircraftCannonData.MgffWeapon or AircraftCannonData.MgffMWeapon or "TWD_MG151_20_mag40_multi" or "TWD_30mm_mk108" or AircraftCannonData.Mk103Weapon
        or "TWD_37mm_bk37" or AircraftCannonData.BredaWeapon or AircraftCannonData.MacWeapon
        or "TWD_type92_belt" or "TWD_type97_belt" or "TWD_type97_belt_multi" or "TWD_type92_mag_multi" or JapaneseAircraftPolicy.Ki30FrontWeapon or JapaneseAircraftPolicy.Ki30RearWeapon
        or AircraftCannonData.Type99FixedWeapon or AircraftCannonData.Type99RearWeapon
        or "TWD_Flak38AA_mag20" or "TWD_Flak38AA_mag20_multi" or "TWD_ammo_20mm_flak" or "TWD_ammo_20mm_fc_smod39"
        or "TWD_20mm_36m_belt" or "TWD_type99_20mm_mag20" or "TWD_Type96AA_mag15_x3" or "TWD_Besa15mm";
    internal static SupportFamily? Find(string unit, string weapon, bool aircraft, int barrels)
    {
        string? id = null;
        if (aircraft)
        {
            var spec = AircraftVolleyPolicy.Find(unit, weapon, barrels);
            if (spec == null) return null;
            id = weapon switch {
                "TWD_mg17_multi" or "TWD_mg34_belt" when spec.SoundFamily == "MG81" => spec.Barrels > 1 ? "mg81z" : "mg81",
                "TWD_mg17_multi" when spec.SoundFamily == "MG42" => "mg17",
                "TWD_mg34_belt" when spec.SoundFamily == "MG34" => "mg15",
                "TWD_MG131_13_mag250_multi" => "mg131",
                AircraftCannonData.MgffWeapon => "mgff", AircraftCannonData.MgffMWeapon => "mgffm",
                "TWD_MG151_20_mag40_multi" => "mg151", "TWD_30mm_mk108" => "mk108", AircraftCannonData.Mk103Weapon => "mk103",
                "TWD_37mm_bk37" => "bk37", AircraftCannonData.BredaWeapon => "safat", AircraftCannonData.MacWeapon => "mac1934",
                "TWD_type97_belt" when spec.SoundFamily == "JapanLewis" => "type92",
                "TWD_type97_belt" or "TWD_type97_belt_multi" or JapaneseAircraftPolicy.Ki30FrontWeapon or JapaneseAircraftPolicy.Ki30RearWeapon when AircraftVolleyPolicy.CanonicalPlane(unit) is "Ki27" or "Ki43" or "Ki30" => "type89",
                "TWD_type97_belt_multi" or "TWD_type92_mag_multi" => "type97",
                AircraftCannonData.Type99FixedWeapon or AircraftCannonData.Type99RearWeapon => "type99m1", _ => null
            };
        }
        else
        {
            string name = GroundWeaponPolicy.Normalize(unit);
            id = weapon switch {
                "TWD_Besa15mm" => "besa15",
                "TWD_type92_belt" when JapaneseGroundPolicy.IsType97(name, weapon) => "type97_ground",
                "TWD_type92_belt" when JapaneseGroundPolicy.IsType92(name, weapon) => "type92_ground",
                "TWD_ammo_20mm_flak" => name == "PANZERIIF" ? "kwk38" : "kwk30",
                "TWD_Flak38AA_mag20" when name == "SDKFZ222CHN" => "kwk30",
                "TWD_Flak38AA_mag20" when name is "SDKFZ222" or "SDKFZ250" => "kwk38",
                "TWD_Flak38AA_mag20" or "TWD_Flak38AA_mag20_multi" => "flak38",
                "TWD_ammo_20mm_fc_smod39" when name == "AB41" => "breda20",
                "TWD_ammo_20mm_fc_smod39" when name == "CV3520MM" => "solothurn20",
                "TWD_type99_20mm_mag20" => "type98", "TWD_Type96AA_mag15_x3" => "type96", _ => null
            };
        }
        return Array.Find(Families, f => f.Id == id);
    }
}
