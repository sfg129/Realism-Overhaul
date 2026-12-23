namespace ERRFO;

// Only turret weapons: infantry guns and aircraft which share a TWD remain
// separate. Scoped velocity donors also retain e.g. BESA's private red tracer.
internal static class GroundMachineGunBeltPolicy
{
    private static int Damage(string id,string round)=>(id,round) switch {
        ("ground_besa","AP-I") => 12,
        ("ground_vickers","AP-I") => 12,
        ("ground_bren","AP-I") => 12,
        ("ground_type24","AP-I") => 12,
        ("ground_madsen","AP-I") => 12,
        ("ground_dt","API") => 12,
        ("ground_dt","API-T") => 12,
        ("ground_maxim","API") => 12,
        ("ground_maxim","API-T") => 12,
        ("ground_maxim_quad","API-T") => 12,
        ("ground_maxim_quad","AI") => 9,
        ("ground_breda38","API-T") => 12,
        ("ground_breda38","I") => 12,
        _=>10
    };
    private static SupportFamily Make(string id, string name, string caliber, string donor, params string[] pattern)
    {
        var names = pattern.Distinct(StringComparer.Ordinal).ToArray();
        var rounds = names.Select(n => new SupportRound(n, ShellType.AP, n.Contains('T'), Damage(id,n),
            n is "AP" or "AP-I" or "API" ? new float[]{7,4,2,0}
                : n is "AP-T" or "API-T" ? new float[]{7,3,1,0} : n is "AI" or "IAI" ? new float[]{2,0,0,0} : new float[]{5,3,0,0},
            Visual: id == "ground_maxim_quad" && n == "AI", Effect: IncendiaryImpactFx.Id)).ToArray();
        return new(id, caliber+" "+name, caliber, donor, 0,
            pattern.Select(n => Array.IndexOf(names, n)).ToArray(), rounds);
    }
    internal const string LewisWeapon = "TWD_lewis_gun_mag47";
    internal static bool LewisTripod(string normalized) => normalized is "LEWISGUNTRIPOD" or "TYPE92LMGTRIPOD";
    private static readonly SupportFamily Bren = Make("ground_bren","Bren","7.7mm","errfo_ground_303","AP-I","AP-I","AP-T");
    internal static readonly SupportFamily[] Families = {
        Make("ground_m1919","M1919","7.62mm","errfo_ground_m1919","AP","T"),
        Make("ground_m1917","M1917","7.62mm","errfo_ground_m1919","AP","T"),
        Make("ground_mg34","MG 34","7.92mm","errfo_ground_mg34_42","AP","AP","AP-T"),
        Make("ground_mg42","MG 42","7.92mm","errfo_ground_mg34_42","AP","AP","AP-T"),
        Make("ground_zb53","ZB vz. 37","7.92mm","errfo_ground_zb53","AP","AP","AP-T"),
        Make("ground_mg13","MG 13","7.92mm","errfo_ground_mg13","AP","AP","AP-T"),
        Make("ground_besa","BESA","7.92mm","errfo_ground_besa","AP-I","AP-I","AP-T"),
        Make("ground_vickers","Vickers","7.7mm","errfo_ground_303","AP-I","AP-I","AP-T"),
        Bren, Bren with { Id = "ground_lewis", Name = "7.7mm Lewis" },
        Make("ground_type24","Type 24","7.92mm","errfo_ground_type24","AP-I","AP-I","AP-T"),
        Make("ground_madsen","Madsen","7.92mm","errfo_ground_madsen24","AP-I","AP-I","AP-T"),
        Make("ground_dt","DT","7.62mm",GroundWeaponPolicy.DtProjectile,"API","API-T"),
        Make("ground_maxim","Maxim","7.62mm","errfo_ground_maxim","API","API-T"),
        Make("ground_maxim_quad","Maxim","7.62mm","errfo_ground_maxim","API-T","API-T","API-T","T","AI"),
        Make("ground_breda37","Breda Mod.37","8mm","errfo_ground_breda37","API-T","AP","I"),
        Make("ground_breda38","Breda Mod.38","8mm","errfo_ground_breda38","API-T","AP","I"),
        Make("ground_hotchkiss","Hotchkiss","8mm","errfo_ground_hotchkiss","AP","AP","T"),
        Make("ground_mac31","MAC31","7.5mm","errfo_ground_mac31","AP","AP","T"),
        Make("ground_gebauer","Gebauer 34/40M","8mm","errfo_ground_hungarian8","AP","AP","T"),
        Make("ground_schwarzlose","Schwarzlose 31M","8mm","errfo_ground_hungarian8","AP","AP","T"),
        Make("ground_solothurn","Solothurn 31M","8mm","errfo_ground_hungarian8","AP","AP","T"),
        Make("ground_type91","Type 91","6.5mm","errfo_ground_jap65","AP","AP","T")
    };
    internal static bool Potential(string weapon) => weapon is "TWD_Browning30Cal" or "TWD_Browning30Cal_multi"
        or "TWD_mg34_belt" or "TWD_mg34_mag" or "TWD_mg42_belt" or "TWD_mg42_mag" or "TWD_mg17_multi"
        or "TWD_ZB57_Besa" or "TWD_cal303_belt" or "TWD_cal303_belt_multi" or "TWD_bren_mag30" or "TWD_bren_mag100" or LewisWeapon
        or AmmoCapacityPolicy.DtWeapon or "TWD_type24_hmg" or "TWD_madsen24h_mag32" or "TWD_maxim_belt" or "TWD_maxim_belt_multi"
        or "TWD_breda37_belt" or "TWD_breda38_belt" or "TWD_breda38_belt_multi" or "TWD_ammo_strip_8x50_lebel"
        or "TWD_mac31_belt" or "TWD_Gebauer_34_40m" or "TWD_shwarzlose_31m" or "TWD_MG30" or "TWD_type92_belt";
    internal static SupportFamily? Find(string unit, string weapon, bool aircraft)
    {
        if (aircraft || !Potential(weapon)) return null;
        string name = GroundWeaponPolicy.Normalize(unit);
        string? id = weapon switch {
            "TWD_Browning30Cal" or "TWD_Browning30Cal_multi" => name.Contains("M1917", StringComparison.Ordinal) ? "ground_m1917" : "ground_m1919",
            "TWD_mg34_belt" or "TWD_mg34_mag" => "ground_mg34",
            "TWD_mg17_multi" when name.StartsWith("PANZERIII", StringComparison.Ordinal) => "ground_mg34",
            "TWD_mg42_belt" => "ground_mg42",
            "TWD_mg42_mag" => name == "PANZERIA" ? "ground_mg13" : "ground_mg42",
            "TWD_ZB57_Besa" => GroundWeaponPolicy.IsBesaVehicle(unit) ? "ground_besa" : "ground_zb53",
            "TWD_cal303_belt" or "TWD_cal303_belt_multi" when name != "CRUSADERMK2AA" => "ground_vickers",
            "TWD_bren_mag30" or "TWD_bren_mag100" => "ground_bren",
            LewisWeapon when LewisTripod(name) => "ground_lewis",
            "TWD_type24_hmg" => "ground_type24", "TWD_madsen24h_mag32" => "ground_madsen",
            "TWD_maxim_belt_multi" => "ground_maxim_quad",
            "TWD_maxim_belt" => "ground_maxim",
            AmmoCapacityPolicy.DtWeapon => "ground_dt",
            "TWD_breda37_belt" => "ground_breda37",
            "TWD_breda38_belt" or "TWD_breda38_belt_multi" => "ground_breda38",
            "TWD_ammo_strip_8x50_lebel" => "ground_hotchkiss", "TWD_mac31_belt" => "ground_mac31",
            "TWD_Gebauer_34_40m" => "ground_gebauer", "TWD_shwarzlose_31m" => "ground_schwarzlose",
            "TWD_MG30" => "ground_solothurn",
            "TWD_type92_belt" when JapaneseGroundPolicy.Early65(name) => "ground_type91", _ => null
        };
        return Array.Find(Families, f => f.Id == id);
    }
}
