namespace ERRFO;

// Unresolved capacities retain native magazines. Independent MGFF/M and
// MK103 definitions now use the user's selected ballistic parameters.
internal static class SovietGermanAircraftPolicy
{
    private static AircraftVolleySpec Gun(string w, string a, int rpm, string sound, params int[] pools)
        => new(w, a, rpm, pools, true, sound is not ("" or "HeavySingle"), sound);
    private static AircraftVolleySpec Native(string w, string a, int rpm, string sound, params int[] layout)
        => Gun(w, a, rpm, sound, layout) with { Integral = false };
    private static readonly AircraftVolleySpec Rifle = Gun("TWD_dp28_mag49_multi", "dp28_mag49", 1800, "IL2Rifle", 750, 750);
    private static readonly AircraftVolleySpec Vya = Gun("TWD_VYa-23_mag40_x2", "VYa-23_mag40", 600, "Cannon20", 150, 150);
    private static readonly AircraftVolleySpec Ubt = Native("TWD_dshk_mag300", RearSupplyItems.Ub150, 1000, "Fifty", 150)
        with { ReserveRounds = 300, MagazineCapacity = 150 };
    private static readonly AircraftVolleySpec Mg17 = Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 500, 500);
    private static readonly AircraftVolleySpec Mg131 = Gun("TWD_MG131_13_mag250_multi", "MG131_13_mag250", 900, "Fifty", 300, 300);
    private static readonly AircraftVolleySpec Mg151 = Gun("TWD_MG151_20_mag40_multi", "MG151_20_mag40", 700, "Cannon20", 200);
    private static readonly AircraftVolleySpec Mg151Pods = Gun("TWD_MG151_20_mag40_multi", "MG151_20_mag40", 700, "Cannon20", 200, 135, 135);
    private static readonly AircraftVolleySpec FwMg131 = Gun("TWD_MG131_13_mag250_multi", "MG131_13_mag250", 900, "Fifty", 475, 475);
    private static readonly AircraftVolleySpec FwMg17 = Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 900, 900);
    private static readonly AircraftVolleySpec FwCannon = Gun("TWD_MG151_20_mag40_multi", "MG151_20_mag40", 700, "Cannon20", 250, 250);
    private static readonly AircraftVolleySpec Mk103 = Gun("ER2_TWD_MK103_multi", "30mm_mk108_aphe", 450, "HeavySingle", 35, 35);
    internal static readonly (string Plane, AircraftVolleySpec Spec)[] Profiles = Build();
    private static (string, AircraftVolleySpec)[] Build()
    {
        var p = new List<(string, AircraftVolleySpec)>();
        void Add(string plane, params AircraftVolleySpec[] specs) { foreach (var s in specs) p.Add((plane, s)); }
        // Preserve the stock weapon's start_ammo_count1600, split equally.
        Add("I16", Gun("TWD_dp28_mag49_multi", "dp28_mag49", 1650, "IL2Rifle", 800, 800));
        // Four PV-1s, including rocket variants; 750 rounds per gun.
        foreach (string plane in new[] { "I15", "I15 RBS-82" })
            Add(plane, Gun("TWD_dp28_mag49_multi", "dp28_mag49", 750, "PV1", 750, 750, 750, 750));
        // I-153: upper right/left, lower right/left. Lower muzzle anchors are
        // restored on spawned instances by CannonWeaponExtension.
        foreach (string plane in new[] { "I153", "I153 RBS-82" })
            Add(plane, Gun("TWD_dp28_mag49_multi", "dp28_mag49", 1650, "IL2Rifle", 750, 700, 520, 500));
        Add("IL-2", Rifle, Gun("TWD_ShVAK_20mm_belt", "ShVAK_20mm_belt", 800, "Cannon20", 210, 210));
        Add("IL-2 1942", Rifle, Vya);
        Add("IL-2 1942 Converted", Rifle, Vya, Ubt);
        Add("IL-2 1943", Rifle, Vya, Ubt);
        Add("IL-2 1943 NS37", Rifle, Ubt, Gun("TWD_37mm_ns37_mag10", "37mm_ns37_mag10", 250, "HeavySingle", 50, 50) with { AlternatingSingle = true, AudioEnabled = true });
        Add("YAK-9", Gun("TWD_dshk_mag300", "berezin_mag300", 800, "Fifty", 200), Gun("TWD_ShVAK_20mm_belt", "ShVAK_20mm_belt", 800, "Cannon20", 120));
        Add("YAK-9T", Gun("TWD_dshk_mag300", "berezin_mag300", 800, "Fifty", 200), Gun("TWD_37mm_ns37", "37mm_ns37", 250, "HeavySingle", 30));
        Add("YAK-9K", Gun("TWD_dshk_mag300", "berezin_mag300", 800, "Fifty", 200), Gun("TWD_45mm_ns45", "45mm_ns45", 260, "HeavySingle", 29));
        // Retain the native 1600-round allocation, split equally until an
        // asymmetric allocation is selected. No spare belts or in-flight reload.
        Add("BF-109E1", Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 400, 400, 400, 400));
        foreach (string plane in new[] { "BF-109E3", "BF-109E4" })
            Add(plane, Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 1000, 1000),
                Gun(plane=="BF-109E3"?AircraftCannonData.MgffWeapon:AircraftCannonData.MgffMWeapon, "MG151_20_mag40", plane=="BF-109E3"?520:540, "Cannon20", 60, 60));
        foreach (string plane in new[] { "BF-109F4", "BF-109G2" }) Add(plane, Mg17, Mg151);
        Add("BF-109G2-R2", Mg17, Mg151Pods);
        foreach (string plane in new[] { "BF-109", "BF-109G14" }) Add(plane, Mg131, Mg151);
        foreach (string plane in new[] { "BF-109G6-R6", "BF-109G14-R6" }) Add(plane, Mg131, Mg151Pods);
        // User-selected MK108 cyclic rate600rpm.
        Add("BF-109G14-U4", Mg131, Gun("TWD_30mm_mk108", "30mm_mk108_aphe", 600, "HeavySingle", 65));
        Add("FW190A5", FwMg17, FwCannon, Gun(AircraftCannonData.MgffMWeapon, "MG151_20_mag40", 540, "Cannon20", 90, 90));
        foreach (string plane in new[] { "FW190A8", "FW190A8-R6" })
            Add(plane, FwMg131, Gun("TWD_MG151_20_mag40_multi", "MG151_20_mag40", 700, "Cannon20", 250, 250, 140, 140));
        Add("FW190F3", FwMg17, FwCannon);
        Add("FW190F8", FwMg131, FwCannon);
        Add("FW190F8-R3", FwMg131, FwCannon, Mk103);
        Add("ME110", Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 1000, 1000, 1000, 1000),
            Gun("TWD_MG151_20_mag40_multi", "MG151_20_mag40", 700, "Cannon20", 400, 350),
            Gun("TWD_mg17_multi", "mg42_belt", 1600, "MG81", 750, 750));
        Add("DFS 230", Native("TWD_mg34_belt", RearSupplyItems.Mg15, 800, "MG34", 75) with { ReserveRounds = 900, MagazineCapacity = 75 });
        Add("Stuka", Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 800, 800),
            Native("TWD_mg34_belt", RearSupplyItems.Mg15, 1000, "MG34", 75) with { ReserveRounds = 900, MagazineCapacity = 75 });
        // G1 retains the existing two wingMG17, twoBK3.7, ONE rear barrel;
        // Front MG17 also uses direct pools so its native shared belt cannot
        // leave a reserve item behind after the rear MG81 conversion.
        Add("StukaG2", Gun("TWD_mg17_multi", "mg42_belt", 1200, "MG42", 250, 250),
            Gun("TWD_mg34_belt", "mg42_belt", 1600, "MG81", 700),
            Gun("TWD_37mm_bk37", "37mm_bk37_aphe", 160, "HeavySingle", 12, 12) with { AlternatingSingle = true });
        return p.ToArray();
    }
}
