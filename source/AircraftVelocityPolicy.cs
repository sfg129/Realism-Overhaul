namespace ERRFO;

internal readonly record struct AircraftVelocityRule(string Family, string Donor, int Speed)
{
    internal string Id => "er2_air_velocity_" + Family;
}
internal static class AircraftVelocityPolicy
{
    // Order deliberately matches the user's sixteen-value instruction.
    internal static readonly AircraftVelocityRule[] Rules = {
        new("anm2_50", "cal50_us",866), new("anm2_30","cal30_06_us",855),
        new("browning303","708cal",744), new("vickers_k","708cal",740),
        new("shkas","762x54mm_rus",838), new("berezin","12mm_berezin",853),
        new("mg17","792mm",760), new("mg131","13mm_mg131",750),
        new("mg15","792mm",760), new("mg81","792mm",760),
        new("type89_fixed","770x58mm_jap",800), new("type97_fixed","770x58mm_jap",744),
        new("type92_lewis","770x58mm_jap",744), new("ns37","37mm_ns37",880),
        new("ns45","45mm_ns45",850), new("bk37","37mm_bk37_aphe",900)
    };
    internal static AircraftVelocityRule? Find(string vehicle, AircraftVolleySpec spec)
    {
        string plane = AircraftVolleyPolicy.ResolvePlane(AircraftVolleyPolicy.CanonicalPlane(vehicle));
        if (plane.Length == 0 || plane is "Crusader MK2 AA" or "IS-2 1944 DSHK" or "ISU-122S DSHK"
            or "ISU-152 DSHK" or "MaximMG_AA" or "ZisTruck AA") return null;
        if (!AircraftVolleyPolicy.Profiles.Any(p => p.Plane == plane && p.Spec == spec)) return null;
        int index = spec.Weapon switch {
            "TWD_Browning50Cal_multi" or "TWD_Browning50Cal" => 0,
            "TWD_Browning30Cal_multi" => 1,
            "TWD_cal303_belt_x8" => 2,
            "TWD_bren_mag100" when plane == "Bristol Beufighter" => 3,
            "TWD_dp28_mag49_multi" or AircraftVariantPolicy.I16WingWeapon when spec.SoundFamily is "IL2Rifle" or "PV1" => 4,
            "TWD_dshk_mag300" => 5,
            "TWD_MG131_13_mag250_multi" => 7,
            "TWD_mg17_multi" or "TWD_mg34_belt" when spec.SoundFamily == "MG81" => 9,
            "TWD_mg17_multi" when spec.SoundFamily == "MG42" => 6,
            "TWD_mg34_belt" when spec.SoundFamily == "MG34" => 8,
            "TWD_type97_belt" when plane == "G3M" && spec.SoundFamily == "JapanLewis" => 12,
            "TWD_type97_belt" or "TWD_type97_belt_multi" or JapaneseAircraftPolicy.Ki30FrontWeapon or JapaneseAircraftPolicy.Ki30RearWeapon when plane is "Ki27" or "Ki43" or "Ki30" => 10,
            "TWD_type97_belt_multi" or "TWD_type92_mag_multi" when plane is "A4N" or "A5M_2" or "ZeroDrivable" or "ZeroDrivableCannons" or "A6M2" => 11,
            "TWD_37mm_ns37_mag10" or "TWD_37mm_ns37" => 13,
            "TWD_45mm_ns45" => 14,
            "TWD_37mm_bk37" => 15,
            _ => -1
        };
        return index < 0 ? null : Rules[index];
    }
}
