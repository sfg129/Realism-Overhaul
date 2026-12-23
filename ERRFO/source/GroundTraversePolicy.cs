namespace ERRFO;

// Exact prefab and controller pairs. Empty node denotes a root-mounted gun.
internal static class GroundTraversePolicy
{
    internal const float RingSpeed = 90f, StandSpeed = 120f;
    internal const int LvtElevation = 75;

    // A rotating carriage travels along the rim. Full yaw alone is not enough:
    // a pedestal can turn through 360 degrees without having a rail.
    private static TraverseRate RoofRate(string unit,string node)
    {
        bool ring = node switch
        {
            "ERRFOM4COMMANDERM2HB" or "DSHK" or "AATURRET" => true,
            "ERRFOGERMANROOFMG34" => GermanRoofVariants.Layouts.Any(l=>l.Ring && GroundWeaponPolicy.Normalize(l.root)==unit),
            "BROWNING30CALSTATIONARYBUNKER" or "BROWNING30CALSTATIONARYBUNKER1" => unit=="LVTA1",
            "M2BROWNINGPREFAB" => unit=="LVTA4",
            "TOPMG" => unit is "M7PRIEST" or "M8SCOTT" or "DUKWMG" or "GMCCCKWCAGEMG" or "GMCCCKWOPENMG"
                or "M3HALFTRACK" or "M3HALFTRACKCOVERMG" or "M3HALFTRACKSOVIET" or "M3A1HALFTRACKM1917"
                or "M3HALFTRACKAA" or "M3HALFTRACKM45QUADMOUNT" or "M15A1CGMC" or "MK28E1CGMC",
            _ => false
        };
        float speed=ring?RingSpeed:StandSpeed;
        return new(speed,speed);
    }

    // Independent deck guns only. The A1 coaxial gun shares MainTurret.
    internal static bool IsRoofGun(string unit, string node) => GroundRoofGunnerPose.IsOpenMount(unit,node) || IsLvtGun(unit,node) || (node, unit) switch
    {
        ("TOPMG" or "ERRFOM4COMMANDERM2HB" or "ERRFOGERMANROOFMG34" or "ERRFOREARPEDESTALM2HB" or "ERRFOSTUARTM1919A4", _) => true,
        ("DSHK", "IS21944DSHK" or "ISU122DSHK" or "ISU122SDSHK" or "ISU152DSHK") => true,
        ("FRONTMG", "HETZER" or "FLAMMPANZER38T") => true,
        ("AATURRET", "M3LEE" or "M3LEEA5" or "M3LEEM2") => true,
        ("BROWNINGM1917TRIPOD0","M3HALFTRACKM2M1917") => true,
        _ => false
    };

    internal static bool IsLvtGun(string unit,string node) => (node,unit) switch
    {
        ("MG1" or "MG2", "LVT2MGS" or "LVT4MGS" or "LVT2MGSDRIVABLE" or "LVT4MGSDRIVABLE") => true,
        ("BROWNING30CALSTATIONARY" or "BROWNING30CALSTATIONARY1", "LVT4MGSDRIVABLE") => true,
        ("BROWNING30CALSTATIONARYBUNKER" or "BROWNING30CALSTATIONARYBUNKER1", "LVTA1") => true,
        ("M2BROWNINGPREFAB", "LVTA4") => true,
        _ => false
    };

    internal static TraverseRate Lookup(string unit, string node) => IsRoofGun(unit,node)
        ? RoofRate(unit,node) : (node, unit) switch
    {
        ("", "GERFLAK88" or "GERFLAK88SHIELD") => new(10f, 4f),
        ("", "TYPE1012CM" or "TYPE1012CMSHIELD") => new(10f, 6f),
        ("", "37MMM3" or "GER105GUN" or "GERPAK36" or "GERPAK38") => new(12f, 4f),
        ("", "GERPAK40" or "JAP47MM" or "M101A1105MM" or "M193719K") => new(12f, 4f),
        ("", "M19371K" or "M193753K" or "M1A175MM" or "M1GUN57MM") => new(12f, 4f),
        ("", "QF25POUNDER" or "QF25POUNDERLW" or "QF6POUNDER" or "QF6POUNDERMKV") => new(12f, 4f),
        ("", "TYPE3875MM" or "TYPE9210CM" or "TYPE92BG" or "ZIS2") => new(12f, 4f),
        ("", "ZIS3") => new(12f, 4f),
        ("", "TYPE96AA") => new(16f, 8f),
        ("", "FLAK38AA" or "FLAK38AAW" or "TYPE98AA" or "TYPE98AAWHEELED") => new(30f, 20f),
        ("", "BOFORS40MM") => new(40f, 24f),
        ("", "M45QUADMOUNT" or "MAXIMMGAA") => new(60f, 60f),
        ("", "15MMGPF" or "44MBUZOGANYVETO" or "I5CMSIG33" or "M13LAUNCHER") => new(8f, 4f),
        ("", "NEBELWERFER") => new(8f, 4f),
        ("AATURRET", "M15A1CGMC" or "M3HALFTRACKAA" or "MK28E1CGMC") => new(30f, 20f),
        ("BOFORS40MM", "CRUSADERMK1AA") => new(40f, 24f),
        ("DRIVERTURRET", "M3GRANT" or "M3LEE" or "M3LEEM2") => new(36f, 36f),
        ("FLAK38AAWWTURRET", "PANZERIVWIRBELWIND") => new(30f, 20f),
        ("GERPAK401", "MARDERII" or "MARDERIINV") => new(16f, 4f),
        ("HULLGUN", "CHARB1") => new(4f, 4f),
        ("M101A1105MM", "M7PRIEST") => new(12f, 4f),
        ("M13LAUNCHER", "BM13" or "BM13N" or "WC51DODGECARGOROCKETS") => new(8f, 4f),
        ("M45QUADMOUNT", "M3HALFTRACKM45QUADMOUNT") => new(60f, 60f),
        ("MAINGUN", "M3GRANT" or "M3LEE" or "M3LEEA5" or "M3LEEM2") => new(12f, 4f),
        ("MAINTANK", "TURANI" or "TURANII" or "TURANIII" or "TURANIIISKIRTS") => new(16f, 4f),
        ("MAINTANK", "TURANIISKIRTS" or "TURANISKIRTS") => new(16f, 4f),
        ("MAINTURRET", "HUMBERMKII" or "HUMBERMKIV") => new(12f, 12f),
        ("MAINTURRET", "KV1" or "M12GMC") => new(12f, 4f),
        ("MAINTURRET", "BT5" or "BT7" or "BT7OBR1937" or "IS2") => new(16f, 4f),
        ("MAINTURRET", "IS21944" or "IS21944DSHK" or "M1441" or "SEMOVENTEM40") => new(16f, 4f),
        ("MAINTURRET", "SEMOVENTEM41" or "SEMOVENTEM42" or "SEMOVENTEM4234" or "STUGIII") => new(16f, 4f),
        ("MAINTURRET", "STUGIIIF" or "STUGIIIF8" or "STUGIIIGLW" or "STUH42") => new(16f, 4f),
        ("MAINTURRET", "ZRINYII" or "ZRINYIII" or "ZRINYIIISKIRTS" or "ZRINYIISKIRTS") => new(16f, 4f),
        ("MAINTURRET", "M1340" or "PANZERTIGER" or "PANZERTIGERE" or "PANZERTIGEREZM") => new(16f, 4f, true),
        ("MAINTURRET", "PANZERTIGERH1ZM" or "TIGERII") => new(16f, 4f, true),
        ("MAINTURRET", "CV33" or "CV33FLAMETHROWER" or "CV35" or "CV3520MM") => new(20f, 16f),
        ("MAINTURRET", "COMET" or "PANZERVPANTHERA" or "PANZERVPANTHERAZM" or "PANZERVPANTHERG") => new(20f, 4f, true),
        ("MAINTURRET", "PANZERVPANTHERGNV") => new(20f, 4f, true),
        ("MAINTURRET", "LVTA1") => new(24f, 4f),
        ("MAINTURRET", "CENTAURMK4" or "CROMWELL") => new(24f, 4f, true),
        ("MAINTURRET", "CRUSADERMK3") => new(36f, 12f, true),
        ("MAINTURRET", "CRUSADERMK1" or "CRUSADERMK2") => new(36f, 16f, true),
        ("MAINTURRET", "LVTA4") => new(6f, 4f),
        ("MAINTURRET", "PANZERVPANTHER" or "PANZERVPANTHERWINTER") => new(6f, 4f, true),
        ("MAINTURRET", "CRUSADERMK2AA") => new(60f, 25f, true),
        ("MAINTURRET", "KV2") => new(8f, 3f),
        ("MAINTURRET", "ERRFOISU122DSHK" or "ISU122" or "ISU122DSHK" or "ISU122S") => new(8f, 4f),
        ("MAINTURRET", "ISU122SDSHK" or "ISU152" or "ISU152DSHK" or "JAGDPANTHERG1") => new(8f, 4f),
        ("MAINTURRET", "JAGDPANTHERG1WINTER" or "STUGIIIB" or "STUGIIIC" or "STUGIIID") => new(8f, 4f),
        ("MAINTURRET", "STUGIIIE" or "SU76") => new(8f, 4f),
        ("MAINTURRETDATA", "DAIMLERMKII") => new(12f, 12f),
        ("MAINTURRETDATA", "SDKFZ2343") => new(12f, 4f),
        ("MAINTURRETDATA", "TYPE93ARMOUREDCAR" or "VICKERSCROSSLEY") => new(16f, 12f),
        ("MAINTURRETDATA", "BA11" or "BA20") => new(16f, 4f),
        ("MAINTURRETDATA", "M8GRAYHOUND") => new(20f, 4f),
        ("MAINTURRETDATA", "AB41" or "CSABA") => new(24f, 16f),
        ("MAINTURRETDATA", "SDKFZ2342") => new(24f, 4f),
        ("MAINTURRETDATA", "SDKFZ222" or "SDKFZ222CHN") => new(30f, 30f),
        ("MAXIMMGAA", "ZISTRUCKAA") => new(60f, 60f),
        ("PANZERIVG", "STURMPANZER43") => new(16f, 4f),
        ("PANZERIVG", "JAGDPANZERIV162" or "JAGDPANZERIV1621") => new(8f, 4f),
        ("TURRET", "SOMUAS35" or "SOMUAS739F") => new(12f, 10f),
        ("TURRET", "RENAULTR35" or "RENAULTR35GERMAN" or "RENAULTR35SA38" or "RENAULTR35VDC") => new(12f, 12f),
        ("TURRET", "PANZERIVJ" or "PANZERIVJLW" or "PANZERJAGER35R") => new(12f, 4f),
        ("TURRET", "PANZERIII" or "PANZERIIIF" or "PANZERIIIG" or "PANZERIIIH") => new(16f, 4f),
        ("TURRET", "PANZERIIIJ" or "PANZERIIIJ1" or "PANZERIIIL" or "PANZERIIIM") => new(16f, 4f),
        ("TURRET", "PANZERIIIMFLEMMEN" or "PANZERIIIN" or "PANZERIV" or "PANZERIVC") => new(16f, 4f),
        ("TURRET", "PANZERIVD" or "PANZERIVE" or "PANZERIVF1" or "PANZERIVF2") => new(16f, 4f),
        ("TURRET", "PANZERIVH" or "PANZERIVHLW" or "PANZERIVHWINTER" or "WESPE") => new(16f, 4f),
        ("TURRET", "M3GRANT" or "M3LEE" or "M3LEEA5" or "M3LEEM2") => new(18f, 4f),
        ("TURRET", "MATILDAMK2") => new(20f, 16f, true),
        ("TURRET", "T34" or "T341940" or "T341941" or "T341942OT") => new(24f, 4f),
        ("TURRET", "T341942STZ" or "T341943" or "T341943LATE" or "T3485") => new(24f, 4f),
        ("TURRET", "T3485OT") => new(24f, 4f),
        ("TURRET", "SU100" or "SU122" or "SU85" or "SU85M") => new(8f, 4f),
        ("TURRETDATA", "M36JACKSON" or "M4A01944SHERMAN" or "M4A11942SHERMAN" or "M4A11944SHERMAN") => new(24f, 4f),
        ("TURRETDATA", "M4A176WSHERMAN" or "M4A21942SHERMAN" or "M4A21943SHERMAN" or "M4A21944SHERMAN") => new(24f, 4f),
        ("TURRETDATA", "M4A276SOVSHERMAN" or "M4A2E8SHERMAN" or "M4A2E8SHERMANWINTER" or "M4A2E8SOVSHERMAN") => new(24f, 4f),
        ("TURRETDATA", "M4A375SHERMAN" or "M4A376SHERMAN" or "M4A3E276SHERMAN" or "M4A3E2SHERMAN") => new(24f, 4f),
        ("TURRETDATA", "M4A3E2SHERMANWINTER" or "M4A3E8105SHERMAN" or "M4A3R3ZIPPOSHERMAN" or "M4A41943SHERMAN") => new(24f, 4f),
        ("TURRETDATA", "M4A41944SHERMAN" or "M4FLAMETHROWERSHERMAN" or "M4SHERMAN" or "M4SHERMANCALLIOPE") => new(24f, 4f),
        ("TURRETDATA", "M4SHERMANDD" or "M4SHERMANUK" or "M4SHERMANWINTER" or "SHERMANFIREFLY") => new(24f, 4f),
        ("TURRETDATA", "SHERMANFIREFLYUK") => new(24f, 4f),
        ("TURRETDATA", "M10ACHILLES" or "M10WOLVERINE" or "M10WOLVERINE1943" or "M10WOLVERINE1944") => new(6f, 4f),
        ("TURRETDATA", "M10WOLVERINEWINTER" or "M4A01944105SHERMAN" or "M4A3105SHERMAN") => new(6f, 4f),
        ("TURRETGUN", "CHARB1") => new(10f, 10f),
        ("TURRETGUN", "FT17" or "FT17MG" or "TYPE89YIGO" or "TYPE94TANKETTE") => new(12f, 12f),
        ("TURRETGUN", "TYPE97TEKE" or "TYPE97TEKEMG") => new(12f, 12f),
        ("TURRETGUN", "VICKERSCARDENLOYD" or "VICKERSETYPEB") => new(12f, 4f),
        ("TURRETGUN", "TOLDII" or "TOLDIII") => new(16f, 12f),
        ("TURRETGUN", "KHT26" or "T26" or "TOLDIIIA") => new(16f, 4f),
        ("TURRETGUN", "PANZER38T" or "PANZERIA" or "PANZERII" or "PANZERIIC") => new(24f, 16f),
        ("TURRETGUN", "PANZERIIF") => new(24f, 16f),
        ("TURRETGUN", "NIMROD") => new(30f, 25f),
        ("TURRETGUN", "M3HALFTRACK75CMGMC") => new(6f, 4f),
        ("TURRETPIVOT", "M3A01941STUART" or "M3STUARTV1UK") => new(20f, 4f),
        ("TURRETPIVOT", "M3A1SATAN" or "M3STUART" or "M3STUARTUK") => new(22.5f, 4f),
        ("TURRETPIVOT", "M3STUARTV1") => new(22.5f, 4f),
        ("TURRETPIVOT", "M5A01942STUART" or "M5A11943STUART" or "M5A11944STUART" or "M5E7") => new(24f, 4f),
        ("TURRETPIVOT", "M8SCOTT") => new(6f, 4f),
        ("TURRETS", "TYPE2BOATTANK" or "TYPE2TANK" or "TYPE95TANK" or "TYPE97TANK") => new(12f, 12f),
        ("TURRETS", "TYPE97TANK47MM") => new(12f, 12f),
        ("TURRETS1", "TYPE4KENU") => new(12f, 12f),
        ("TURRETSCRIPT", "VALENTINE") => new(16f, 16f, true),
        ("TURRETSCRIPT", "MARDERI" or "STURMPANZERIBISON") => new(16f, 4f),
        ("TURRETSCRIPT", "CHURCHILLAVREPETARD" or "CHURCHILLMKIII") => new(24f, 10f, true),
        ("TURRETSCRIPT", "CHURCHILLCROCODILE" or "CHURCHILLMKVII") => new(24f, 4f, true),
        ("TURRETSCRIPT", "SDKFZ250") => new(30f, 30f),
        ("TURRETSCRIPT", "FLAMMPANZER38T" or "HETZER") => new(8f, 4f),
        _ => default
    };
}
