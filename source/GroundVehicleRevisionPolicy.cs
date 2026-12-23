namespace ERRFO;

internal static class GroundVehicleRevisionPolicy
{
    // Explicit chassis/configuration decisions. Winter paint alone does not date a chassis.
    private static readonly HashSet<string> late75Shermans = new(new[] {
        "M4A1 1944 Sherman", "M4A2 1944 Sherman", "M4A0 1944 Sherman", "M4A4 1944 Sherman",
        "M4 Sherman DD", "M4A3 75 Sherman", "M4A3E2 Sherman", "M4A3E2 Sherman Winter",
        "M4 Sherman Calliope", "M4 Flamethrower Sherman"
    }.Select(GroundWeaponPolicy.Normalize), StringComparer.Ordinal);
    private static readonly HashSet<string> early75Shermans = new(new[] {
        "M4A4 1943 Sherman", "M4 Sherman", "M4A2 1942 Sherman", "M4 Sherman uk",
        "M4A1 1942 Sherman", "M4A2 1943 Sherman", "M4 Sherman Winter"
    }.Select(GroundWeaponPolicy.Normalize), StringComparer.Ordinal);

    internal static bool? KeepShermanSmoke(string name)
    {
        name = GroundWeaponPolicy.Normalize(name);
        return late75Shermans.Contains(name) ? true : early75Shermans.Contains(name) ? false : null;
    }
    // Explicit prefab keys from table 05. Unlisted vehicles retain their native value.
    // Scripted LVT transports and drivable tanks share a family, not a health pool.
    internal static short? HullLife(string name) => GroundWeaponPolicy.Normalize(name) switch
    {
        "HOTCHKISSSTATIONARYGROUND" => 100,
        "SPIGOTMORTAR" or "44MBUZOGANYVETO" or "TYPE97STATIONARY" => 120,
        "HORCH853" or "KUBELWAGEN" or "SCHWIMMWAGEN" or "SKHTZ1530" or
        "TYPE95SCOUT" or "VOLKSWAGENBEETLE" => 160,
        "JEEPWILLYS" or "JEEPWILLYSENG" or "JEEPWILLYSMG" or "OPELBLITZ" => 200,
        "TYPE94TANKETTE" or "CV33" or "CV33FLAMETHROWER" or "CV35" or
        "CV3520MM" or "AS42METROPOLITANA" or "AS42METROPOLITANABREDA37" or "AS42SAHARIANA" or
        "AS42SAHARIANABREDA37" or "BEDFORDMW" or "BEDFORDMWCOVER" or "BM13" or
        "BM13N" or "DUKW" or "DUKWMG" or "FIAT626" or
        "FIAT626NOCOVER1" or "FIAT626NOCOVER2" or "GMCCCKWCAGE" or "GMCCCKWCAGEMG" or
        "GMCCCKWCOVER" or "GMCCCKWOPEN" or "GMCCCKWOPENMG" or "OPELBLITZCAGE" or
        "OPELBLITZCOVER" or "TYPE94TRUCK" or "TYPE94TRUCKCOVER" or "WC51DODGECARGO" or
        "WC51DODGECARGOROCKETS" or "ZISTRUCK" or "ZISTRUCKAA" or "37MMM3" or
        "M19371K" or "GERPAK36" or "M193719K" or "M193753K" or
        "JAP47MM" or "GERPAK38" or "ZIS2" or "GERPAK40" or
        "TYPE3875MM" or "ZIS3" or "QF25POUNDER" or "QF25POUNDERLW" or
        "TYPE9210CM" or "15MMGPF" or "TYPE92BG" or "M1A175MM" or
        "GERFLAK88" or "GERFLAK88SHIELD" or "GER105GUN" or "M101A1105MM" or
        "TYPE1012CM" or "TYPE1012CMSHIELD" or "I5CMSIG33" or "M13LAUNCHER" or
        "NEBELWERFER" or "TYPE98AA" or "TYPE98AAWHEELED" or "FLAK38AA" or
        "FLAK38AAW" or "TYPE96AA" or "BOFORS40MM" => 240,
        "DAIHATUBOAT" or "GASITELLSTEAMBOAT" or "GENERICFISHBOAT01" or "SMALLBOAT01" => 250,
        "TYPE97TEKE" or "TYPE97TEKEMG" or "VICKERSCARDENLOYD" or "TYPE93ARMOUREDCAR" => 300,
        "FT17" or "FT17MG" => 350,
        "TYPE95TANK" or "TYPE97TANK" or "VICKERSCROSSLEY" => 360,
        "SDKFZ250" or "SDKFZ251" or "SDKFZ2511939" or "AB41" or
        "CSABA" or "DAIMLERMKII" or "HUMBERMKII" or "HUMBERMKIV" or
        "SDKFZ222" or "SDKFZ222CHN" or "SDKFZ2343" => 400,
        "MARDERI" or "PANZERIA" or "STURMPANZERIBISON" or "BT5" or
        "BT7" or "BT7OBR1937" or "SU76" or "BA11" or
        "BA20" or "SDKFZ2342" => 420,
        "PANZER38T" or "NIMROD" or "TOLDII" or "TOLDIII" or
        "TOLDIIIA" or "M3AMBULANCEHALFTRACK" or "M3HALFTRACK" or "M3HALFTRACK75CMGMC" or
        "M3HALFTRACKM2M1917" or "M3HALFTRACKAA" or "M3HALFTRACKARMED" or "M3HALFTRACKCOVER" or
        "M3HALFTRACKCOVERMG" or "M3HALFTRACKM45QUADMOUNT" or "M3HALFTRACKSOVIET" or "M3HALFTRACKTRANSPORT" or
        "M3A1HALFTRACKM1917" or "M4A1HALFTRACK" or "M15A1CGMC" or "MK28E1CGMC" => 480,
        "KHT26" or "T26" or "PANZERJAGER35R" or "RENAULTR35" or
        "RENAULTR35VDC" or "RENAULTR35GERMAN" or "RENAULTR35SA38" or "LCVP" or
        "LCVPMGSVARIANT" or "LVT2" or "LVT2MGS" or "LVT4" or
        "LVT4MGS" or "PG117" or "PG117MG" => 500,
        "M3A3RECCE" or "M5E7" or "M5A01942STUART" or "M5A11943STUART" or
        "M5A11944STUART" or "M7PRIEST" or "M8SCOTT" or "M12GMC" or
        "PANZERIII" or "PANZERIIIF" or "PANZERIIIG" or "PANZERIIIH" or
        "PANZERIIIJ" or "PANZERIIIJ1" or "PANZERIIIL" or "PANZERIIIM" or
        "PANZERIIIMFLEMMEN" or "PANZERIIIN" or "M1340" or "M1441" => 540,
        "SEMOVENTEM40" or "SEMOVENTEM41" or "SEMOVENTEM42" or "SEMOVENTEM4234" => 570,
        "ZRINYII" or "ZRINYIISKIRTS" or "ZRINYIII" or "ZRINYIIISKIRTS" => 590,
        "LVT2MGSDRIVABLE" or "LVT4MGSDRIVABLE" or "LVTA1" or "LVTA4" or
        "CRUSADERMK1AA" or "TYPE89YIGO" or "TYPE97TANK47MM" => 600,
        "STUGIII" or "STUGIIIB" or "STUGIIIC" or "STUGIIID" or
        "STUGIIIE" or "STUGIIIF" or "STUGIIIF8" or "STUGIIIGLW" or
        "STUH42" or "SU85" or "SU85M" or "SU100" or
        "SU122" or "CRUSADERMK1" or "CRUSADERMK2" or "CRUSADERMK2AA" or
        "CRUSADERMK3" or "VALENTINE" => 640,
        "SOMUAS35" or "SOMUAS739F" or "TURANI" or "TURANISKIRTS" or
        "TURANII" or "TURANIISKIRTS" or "TURANIII" or "TURANIIISKIRTS" => 650,
        "T34" or "T341940" or "T341941" or "T341942OT" or
        "T341942STZ" => 670,
        "JAGDPANTHERG1" or "JAGDPANTHERG1WINTER" or "JAGDPANZERIV162" or "JAGDPANZERIV1621" or
        "STURMPANZER43" => 675,
        "M3GRANT" or "M3LEE" or "M3LEEA5" or "M3LEEM2" or
        "CENTAURMK4" or "CROMWELL" => 685,
        "T341943" or "T341943LATE" or "MATILDAMK2" => 700,
        "M4A01944105SHERMAN" or "M4A176WSHERMAN" or "M4A276SOVSHERMAN" or "M4A21944SHERMAN" or
        "M4A2E8SOVSHERMAN" or "M4A2E8SHERMAN" or "M4A2E8SHERMANWINTER" or "M4A375SHERMAN" or
        "M4A376SHERMAN" or "M4A3105SHERMAN" or "M4A3E276SHERMAN" or "M4A3E2SHERMAN" or
        "M4A3E2SHERMANWINTER" or "M4A3E8105SHERMAN" or "M4A3R3ZIPPOSHERMAN" => 710,
        "PANZERVPANTHER" or "PANZERVPANTHERA" or "PANZERVPANTHERAZM" or "PANZERVPANTHERG" or
        "PANZERVPANTHERGNV" or "PANZERVPANTHERWINTER" or "CHARB1" => 750,
        "KV1" => 760,
        "PANZERTIGER" or "PANZERTIGERE" or "PANZERTIGEREZM" or "PANZERTIGERH1ZM" or
        "KV2" => 800,
        "IS2" or "IS21944" or "IS21944DSHK" => 820,
        "ISU122" or "ISU122S" or "ISU122SDSHK" or "ISU152" or
        "ISU152DSHK" or "CHURCHILLAVREPETARD" or "CHURCHILLMKIII" => 850,
        "TIGERII" => 875,
        _ => null
    };
    internal static (int He, int Ap) ReplaceSmoke(int count) => (Math.Min(5, Math.Max(0, count)), Math.Max(0, count - 5));
}
