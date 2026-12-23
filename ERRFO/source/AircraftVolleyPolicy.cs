namespace ERRFO;

internal sealed record AircraftVolleySpec(string Weapon, string Ammo, int Rpm, int[] Capacities, bool Integral = true, bool AudioEnabled = true,
    string SoundFamily = "", bool PairedPress = false, int ReserveRounds = 0, int MagazineCapacity = 0, bool AlternatingSingle = false)
{
    internal int Barrels => Capacities.Length;
    internal short Capacity => checked((short)Capacities.Sum());
    internal int ShotsPerCycle => AlternatingSingle ? 1 : Barrels;
    internal float Period => 60f / (Rpm * (AlternatingSingle && !PairedPress ? Barrels : 1));
    internal double Next(double now, double previous)
        => double.IsNaN(previous) || now - previous > Period * 3 ? now + Period : previous + Period;
}

internal static class AircraftVolleyPolicy
{
    internal static Func<string,string> ResolvePlane = p=>p;
    internal static readonly AircraftVolleySpec Mustang = new("TWD_Browning50Cal_multi", "Browning50Cal_mag100", 750, new[] { 500, 500, 270, 270, 270, 270 });
    internal static readonly AircraftVolleySpec Wildcat = Fifty(6, 240);
    internal static readonly AircraftVolleySpec Hellcat = Fifty(6, 400);
    internal static readonly AircraftVolleySpec LightningFifty = Fifty(4, 500);
    internal static readonly AircraftVolleySpec LightningCannon = new("TWD_Hispano20mm", "Hispano20mm_mag_400", 650, new[] { 150 }, SoundFamily: "SpitHispano");
    // ER2 orders paired positions inboard to outboard on all three six-gun variants.
    internal static readonly AircraftVolleySpec CorsairFifty = Hellcat with { Capacities = new[] { 400, 400, 400, 400, 375, 375 } };
    internal static readonly AircraftVolleySpec CorsairCannon = LightningCannon with { Capacities = new[] { 231, 231, 231, 231 } };
    internal static readonly AircraftVolleySpec Warhawk = Fifty(6, 235);
    internal static readonly AircraftVolleySpec TomahawkFifty = Fifty(2, 380);
    internal static readonly AircraftVolleySpec TomahawkThirty = new("TWD_Browning30Cal_multi", "browning_30cal_belt", 1200, new[] { 490, 490, 490, 490 });
    internal static readonly AircraftVolleySpec DauntlessFifty = Fifty(2, 360);
    internal static readonly AircraftVolleySpec DauntlessThirty = new("TWD_Browning30Cal_multi", "browning_30cal_belt", 1200, new[] { 1000, 1000 });
    internal static readonly AircraftVolleySpec HawkThirty = new("TWD_Browning30Cal_multi", "browning_30cal_belt", 1000, new[] { 600, 600 });
    internal static readonly AircraftVolleySpec YakBerezin = new("TWD_dshk_mag300", "berezin_mag300", 800, new[] { 150, 150 });
    internal static readonly AircraftVolleySpec YakShvak = new("TWD_ShVAK_20mm_belt", "ShVAK_20mm_belt", 800, new[] { 120 });
    internal static readonly AircraftVolleySpec SpitEarly = new("TWD_cal303_belt_x8", "cal303_belt", 1200, Enumerable.Repeat(300, 8).ToArray());
    internal static readonly AircraftVolleySpec SpitThirty = new("TWD_cal303_belt_x8", "cal303_belt", 1200, Enumerable.Repeat(350, 4).ToArray());
    internal static readonly AircraftVolleySpec SpitVbCannon = new("TWD_Hispano20mm", "Hispano20mm_mag_400", 650, new[] { 60, 60 });
    internal static readonly AircraftVolleySpec SpitCCannon = new("TWD_Hispano20mm", "Hispano20mm_mag_400", 650, new[] { 120, 120 });
    internal static readonly AircraftVolleySpec SpitECannon = new("TWD_Hispano20mm", "Hispano20mm_mag_400", 650, new[] { 135, 135 });
    internal static readonly AircraftVolleySpec SpitFifty = Fifty(2, 260);
    internal static readonly AircraftVolleySpec BeauCannon = new("TWD_Hispano20mm", "Hispano20mm_mag_400", 650, new[] { 240, 240, 240, 240 });
    internal static readonly AircraftVolleySpec BeauK = new("TWD_bren_mag100", "bren_mag100", 950, new[] { 100 }, false);
    // These scopes retain native magazines, reload and inventory; capacities
    // only describe the baseline layout, never replace their loaded supply.
    internal static readonly AircraftVolleySpec CrusaderCannon = new("TWD_Hispano20mm", "er2_hispano_mag60", 450, new[] { 60, 60 }, false, SoundFamily: CrusaderCannonSoundPolicy.Family, ReserveRounds: 1080, MagazineCapacity: 60);
    internal static readonly AircraftVolleySpec CrusaderK = new("TWD_cal303_belt", "bren_mag100", 950, new[] { 100 }, false);
    internal static readonly AircraftVolleySpec GroundDshk = new("TWD_dshk_mag300", RearSupplyItems.Dshk50, 600, new[] { 50 }, false, ReserveRounds: 250, MagazineCapacity: 50);
    // Native supply/rates on unfinished Soviet aircraft; sound stays stock.
    internal static readonly AircraftVolleySpec SovietRifle = Native("TWD_dp28_mag49_multi", "dp28_mag49", 430, 2, 47);
    internal static readonly AircraftVolleySpec SovietShvak = Native("TWD_ShVAK_20mm_belt", "ShVAK_20mm_belt", 450, 2, 300);
    internal static readonly AircraftVolleySpec SovietVya = Native("TWD_VYa-23_mag40_x2", "VYa-23_mag40", 400, 2, 40);
    internal static readonly AircraftVolleySpec SovietNs37 = Native("TWD_37mm_ns37_mag10", "37mm_ns37_mag10", 300, 2, 10);
    internal static readonly AircraftVolleySpec M45 = Native("TWD_Browning50Cal_multi", "Browning50Cal_mag100", 400, 4, 100, true);
    internal static readonly AircraftVolleySpec GrantDriver = Native("TWD_Browning30Cal", "browning_30cal_belt", 550, 2, 500);
    internal static readonly AircraftVolleySpec MaximQuad = new("TWD_maxim_belt_multi", "maxim_belt", 520, new[] { 500, 500, 500, 500 }, false, true, "MaximQuad");
    internal static readonly AircraftVolleySpec M15Fifty = Native("TWD_Browning50Cal", "Browning50Cal_mag100", 500, 2, 100, true);
    private static AircraftVolleySpec Native(string weapon, string ammo, int rpm, int barrels, int capacity, bool audio = false)
        => new(weapon, ammo, rpm, Enumerable.Range(0, barrels).Select(i => capacity / barrels + (i < capacity % barrels ? 1 : 0)).ToArray(), false, audio);
    internal static bool GermanDelayPlane(string plane) => CanonicalPlane(plane) is
        "BF-109" or "BF-109E1" or "BF-109E3" or "BF-109E4" or "BF-109F4" or "BF-109G2" or "BF-109G2-R2"
        or "BF-109G6-R6" or "BF-109G14" or "BF-109G14-R6" or "BF-109G14-U4"
        or "FW190A5" or "FW190A8" or "FW190A8-R6" or "FW190F3" or "FW190F8" or "FW190F8-R3"
        or "ME110" or "Stuka" or "StukaG2" or "DFS 230";
    internal static bool DelayPlane(string plane) => GermanDelayPlane(plane) || CanonicalPlane(plane) is
        "P51" or "P51D20" or "F4F Wildcat" or "F6F-3 Hellcat" or "F6F-5 Hellcat" or "P38 Lightning"
        or "F4U-1 Corsair" or "F4U-1A Corsair" or "F4U-1C Corsair" or "F4U-1D Corsair"
        or "P40" or "P40C" or "Hawk3" or "Douglas SBD Dauntless" or "YAK-3"
        or "Spitfire MK1 1939" or "Spitfire MK1 1940" or "Spitfire" or "Spitfire Mk2b" or "Spitfire MK9C"
        or "Spitfire MK9e" or "Spitfire MK16e" or "Bristol Beufighter"
        or "I15" or "I15 RBS-82" or "I153" or "I153 RBS-82" or "I16" or "I16 1937" or "I16 1939" or "I16 1942" or "A6M2" or "IL-2" or "IL-2 1942"
        or "IL-2 1942 Converted" or "IL-2 1943" or "IL-2 1943 NS37" or "YAK-9" or "YAK-9T" or "YAK-9K"
        // Japanese profiles inherit this rule when their data/audio work is added.
        or "A4N" or "A5M_2" or "Ki27" or "Ki43" or "ZeroDrivable" or "ZeroDrivableCannons" or "G3M" or "Macchi_MC200" or "Macchi_MC202" or "MB-152";
    internal static bool MixedAA(string plane) => CanonicalPlane(plane) is "M3 Half-Track AA" or "M15A1 CGMC" or "Mk28E1 CGMC";
    internal static readonly (string Plane, AircraftVolleySpec Spec)[] Profiles = new[] {
        ("P51", Mustang), ("P51D20", Mustang), ("F4F Wildcat", Wildcat),
        ("F6F-3 Hellcat", Hellcat), ("F6F-5 Hellcat", Hellcat),
        ("F4U-1 Corsair", CorsairFifty), ("F4U-1A Corsair", CorsairFifty),
        ("F4U-1C Corsair", CorsairCannon), ("F4U-1D Corsair", CorsairFifty),
        ("P38 Lightning", LightningFifty), ("P38 Lightning", LightningCannon),
        ("P40", Warhawk), ("P40C", TomahawkFifty), ("P40C", TomahawkThirty),
        ("YAK-3", YakBerezin), ("YAK-3", YakShvak), ("Hawk3", HawkThirty),
        ("Douglas SBD Dauntless", DauntlessFifty), ("Douglas SBD Dauntless", DauntlessThirty),
        ("Spitfire MK1 1939", SpitEarly), ("Spitfire MK1 1940", SpitEarly),
        ("Spitfire", SpitThirty), ("Spitfire", SpitVbCannon),
        ("Spitfire Mk2b", SpitThirty), ("Spitfire Mk2b", SpitCCannon),
        ("Spitfire MK9C", SpitThirty), ("Spitfire MK9C", SpitCCannon),
        ("Spitfire MK9e", SpitFifty), ("Spitfire MK9e", SpitECannon),
        ("Spitfire MK16e", SpitFifty), ("Spitfire MK16e", SpitECannon),
        ("Bristol Beufighter", BeauCannon), ("Bristol Beufighter", BeauK),
        ("Crusader MK2 AA", CrusaderCannon), ("Crusader MK2 AA", CrusaderK),
        ("IS-2 1944 DSHK", GroundDshk), ("ISU-122S DSHK", GroundDshk), ("ISU-152 DSHK", GroundDshk),
        ("MaximMG_AA", MaximQuad), ("ZisTruck AA", MaximQuad), ("M3 Grant", GrantDriver)
    }.Concat(ItalianFrenchAircraftPolicy.Profiles).Concat(JapaneseAircraftPolicy.Profiles).Concat(SovietGermanAircraftPolicy.Profiles).Concat(AircraftRocketPolicy.Profiles).Concat(AircraftVariantPolicy.Profiles).ToArray();
    private static AircraftVolleySpec Fifty(int barrels, int each)
        => new("TWD_Browning50Cal_multi", "Browning50Cal_mag100", 750, Enumerable.Repeat(each, barrels).ToArray());
    internal static string CanonicalPlane(string plane) => AircraftAudioPolicy.Normalize(plane) switch {
        "P51" or "P51D5" or "P51D" => "P51",
        "P51D20" or "P51D20M8" => "P51D20",
        "F4U1" or "F4U1CORSAIR" => "F4U-1 Corsair",
        "F4U1A" or "F4U1ACORSAIR" => "F4U-1A Corsair",
        "F4U1C" or "F4U1CCORSAIR" => "F4U-1C Corsair",
        "F4U1D" or "F4U1DCORSAIR" => "F4U-1D Corsair",
        "F4F" or "F4FWILDCAT" => "F4F Wildcat",
        "F6F3" or "F6F3HELLCAT" => "F6F-3 Hellcat",
        "F6F5" or "F6F5HELLCAT" => "F6F-5 Hellcat",
        "P38" or "P38LIGHTNING" => "P38 Lightning",
        "P40" => "P40", "P40C" => "P40C", "YAK3" => "YAK-3",
        "HAWK3" or "HAWKIII" => "Hawk3",
        "SBD" or "SBDDAUNTLESS" or "DOUGLASSBDDAUNTLESS" => "Douglas SBD Dauntless",
        "SPITFIREMK11939" => "Spitfire MK1 1939", "SPITFIREMK11940" => "Spitfire MK1 1940",
        "SPITFIRE" => "Spitfire", "SPITFIREMK2B" => "Spitfire Mk2b",
        "SPITFIREMK9C" => "Spitfire MK9C", "SPITFIREMK9E" => "Spitfire MK9e", "SPITFIREMK16E" => "Spitfire MK16e",
        "BRISTOLBEUFIGHTER" or "BRISTOLBEAUFIGHTER" => "Bristol Beufighter",
        "CRUSADERMK2AA" => "Crusader MK2 AA", "IS21944DSHK" => "IS-2 1944 DSHK",
        "ISU122SDSHK" => "ISU-122S DSHK", "ISU152DSHK" => "ISU-152 DSHK",
        "I15" => "I15", "I15RBS82" or "I15RS82" => "I15 RBS-82", "I153" => "I153", "I153RBS82" or "I153RS82" => "I153 RBS-82", "I16" => "I16",
        "ZERODRIVABLEORIGINAL"=>"ZeroDrivableOriginal", "A6M2"=>"A6M2", "I161937"=>"I16 1937", "I161939"=>"I16 1939", "I161942"=>"I16 1942",
        "IL2" => "IL-2", "IL21942" => "IL-2 1942", "IL21942CONVERTED" => "IL-2 1942 Converted",
        "IL21943" => "IL-2 1943", "IL21943NS37" => "IL-2 1943 NS37", "YAK9" => "YAK-9", "YAK9T" => "YAK-9T", "YAK9K" => "YAK-9K",
        "BF109" or "BF109G6" => "BF-109", "BF109E1" => "BF-109E1", "BF109E3" => "BF-109E3", "BF109E4" => "BF-109E4",
        "BF109F4" => "BF-109F4", "BF109G2" => "BF-109G2", "BF109G2R2" => "BF-109G2-R2", "BF109G6R6" => "BF-109G6-R6",
        "BF109G14" => "BF-109G14", "BF109G14R6" => "BF-109G14-R6", "BF109G14U4" => "BF-109G14-U4",
        "FW190A5" => "FW190A5", "FW190A8" => "FW190A8", "FW190A8R6" => "FW190A8-R6", "FW190F3" => "FW190F3",
        "FW190F8" => "FW190F8", "FW190F8R3" => "FW190F8-R3", "ME110" or "BF110" => "ME110",
        "STUKA" => "Stuka", "STUKAG2" or "STUKAG1" => "StukaG2", "DFS230" => "DFS 230",
        "M45QUADMOUNT" => "M45Quadmount", "M3HALFTRACKM45QUADMOUNT" => "M3 Half-Track M45 Quadmount", "MAXIMMGAA" => "MaximMG_AA",
        "M3HALFTRACKAA" or "M15" => "M3 Half-Track AA", "M15A1CGMC" or "M15A1" => "M15A1 CGMC", "MK28E1CGMC" or "MK28E1" => "Mk28E1 CGMC", "ZISTRUCKAA" => "ZisTruck AA", "CV33" => "CV33", "CV35" => "CV35",
        "M3GRANT" => "M3 Grant",
        "MACCHIMC200" or "MC200" => "Macchi_MC200", "MACCHIMC202" or "MC202" => "Macchi_MC202", "MB152" => "MB-152",
        "A4N" => "A4N", "A5M2" => "A5M_2", "KI27" => "Ki27", "KI43" => "Ki43", "KI30" => "Ki30",
        "ZERODRIVABLE" => "ZeroDrivable", "ZERODRIVABLECANNONS" => "ZeroDrivableCannons", "G3M" => "G3M", _ => ""
    };
    internal static AircraftVolleySpec? Find(string plane, string weapon, int barrels = 0)
    {
        string name = ResolvePlane(CanonicalPlane(plane));
        foreach (var entry in Profiles)
            if (entry.Plane == name && entry.Spec.Weapon == weapon && (barrels == 0 || entry.Spec.Barrels == barrels)) return entry.Spec;
        return null;
    }
    internal static bool TryGet(string plane, string weapon, int barrels, out AircraftVolleySpec spec)
    {
        spec = Find(plane, weapon, barrels)!;
        return spec != null && barrels == spec.Barrels;
    }
}
