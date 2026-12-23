namespace ERRFO;

internal static class AircraftVariantPolicy
{
    internal const string I16WingWeapon = "ER2_TWD_I16_wing_ShKAS";
    internal static string Select(string plane, int year) => plane switch {
        "ZeroDrivable" when year is >=1940 and <=1945 => "A6M2",
        "I16" when year is >0 and <=1937 => "I16 1937",
        "I16" when year is >=1938 and <=1940 => "I16 1939",
        "I16" when year is >=1941 and <=1945 => "I16 1942",
        _ => plane
    };
    internal static readonly (string Plane, AircraftVolleySpec Spec)[] Profiles = {
        ("A6M2", new("TWD_type92_mag_multi","type92_belt",900,new[]{500,500},SoundFamily:"JapanMulti")),
        ("A6M2", new(AircraftCannonData.Type99FixedWeapon,"type97_at_mag7",535,new[]{60,60},SoundFamily:"Cannon20")),
        ("I16 1937", new(I16WingWeapon,"dp28_mag49",1800,new[]{900,900},SoundFamily:"IL2Rifle")),
        ("I16 1939", new("TWD_dp28_mag49_multi","dp28_mag49",1650,new[]{800,800},SoundFamily:"IL2Rifle")),
        ("I16 1939", new(I16WingWeapon,"dp28_mag49",1800,new[]{900,900},SoundFamily:"IL2Rifle")),
        ("I16 1942", new("TWD_dp28_mag49_multi","dp28_mag49",1650,new[]{800,800},SoundFamily:"IL2Rifle")),
        ("I16 1942", new(I16WingWeapon,"dp28_mag49",1800,new[]{900,900},SoundFamily:"IL2Rifle")),
        ("I16 1939", AircraftRocketPolicy.Profiles.Single(p=>p.Plane=="I16").Spec),
        ("I16 1942", AircraftRocketPolicy.Profiles.Single(p=>p.Plane=="I16").Spec)
    };
}
