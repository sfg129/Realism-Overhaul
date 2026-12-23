namespace ERRFO;

internal static class ItalianFrenchAircraftPolicy
{
    internal static readonly (string Plane, AircraftVolleySpec Spec)[] Profiles = {
        ("Macchi_MC200", new("ER2_TWD_BredaSAFAT_multi", "breda_SAFATs_belt", 700, new[] {370,370}, SoundFamily:"Fifty")),
        ("Macchi_MC202", new("ER2_TWD_BredaSAFAT_multi", "breda_SAFATs_belt", 700, new[] {400,400}, SoundFamily:"Fifty")),
        ("Macchi_MC202", new("TWD_MG151_20_mag40_multi", "MG151_20_mag40", 700, new[] {250,250}, SoundFamily:"Cannon20")),
        ("MB-152", new("ER2_TWD_MAC1934_multi", "browning_30cal_belt", 1350, new[] {500,500}, SoundFamily:"MAC1934")),
        ("MB-152", new("TWD_Hispano20mm", "Hispano20mm_mag_400", 750, new[] {60,60}, SoundFamily:"Cannon20"))
    };
}
