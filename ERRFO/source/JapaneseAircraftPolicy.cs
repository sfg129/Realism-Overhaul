namespace ERRFO;

// Preserve every stock weapon slot and muzzle. Ammo/rate choices explicitly
// accepted by the user; A6M3 rate/capacity are Model32 simulation references.
internal static class JapaneseAircraftPolicy
{
    // Ki-30 front and rear share a native data asset AND one-muzzle layout.
    // Scoped station identities keep their different supplies unambiguous.
    internal const string Ki30FrontWeapon = "ERRFO_TWD_Ki30_Type89_front";
    internal const string Ki30RearWeapon = "ERRFO_TWD_Ki30_Type89_rear";
    private static AircraftVolleySpec Rifle(string weapon, string ammo, int guns, int each, string sound = "JapanMulti")
        => new(weapon, ammo, 900, Enumerable.Repeat(each, guns).ToArray(), SoundFamily: sound);
    internal static readonly (string Plane, AircraftVolleySpec Spec)[] Profiles = {
        ("A4N", Rifle("TWD_type97_belt_multi", "type97_belt", 2, 500)),
        ("A5M_2", Rifle("TWD_type92_mag_multi", "type92_belt", 2, 400)),
        ("Ki27", Rifle("TWD_type97_belt_multi", "type97_belt", 2, 500)),
        ("Ki43", Rifle("TWD_type97_belt", "type97_belt", 2, 500, "JapanSingle")),
        ("Ki30", Rifle(Ki30FrontWeapon, "type97_belt", 1, 200, "JapanSingle")),
        ("Ki30", new(Ki30RearWeapon, RearSupplyItems.Type89Drum, 900, new[] {90}, false, SoundFamily:"JapanSingle", ReserveRounds:450, MagazineCapacity:90)),
        ("ZeroDrivable", Rifle("TWD_type92_mag_multi", "type92_belt", 4, 500)),
        ("ZeroDrivableCannons", Rifle("TWD_type92_mag_multi", "type92_belt", 2, 700)),
        ("ZeroDrivableCannons", new("ER2_TWD_Type99_fixed", "type97_at_mag7", 535, new[] {100,100}, SoundFamily:"Cannon20")),
        ("G3M", new("TWD_type97_belt", "er2_rear_type92_pan97", 600, new[] {97}, false, SoundFamily:"JapanLewis", ReserveRounds:679, MagazineCapacity:97)),
        ("G3M", new("ER2_TWD_Type99_rear", "type99_20mm_mag20", 450, new[] {15}, false, SoundFamily:"Cannon20", ReserveRounds:600, MagazineCapacity:15))
    };
}
