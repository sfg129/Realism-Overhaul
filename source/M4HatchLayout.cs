namespace ERRFO;

internal sealed record M4HatchLayout(string Resource, string NearName, int NearVertices, int NearMaterials,
    string FarName, int FarVertices, int FarMaterials)
{
    internal bool LoaderRing => Resource=="T23Loader";
    internal UnityEngine.Vector3 Center => LoaderRing ? new(-.478f,.909f,-.3272f) : new(.466f,.862f,-.30427f);
    internal static M4HatchLayout? For(string unit) => unit switch
    {
        "M4 Flamethrower Sherman" or "M4A0 1944 Sherman" or "M4A4 1944 Sherman" =>
            new("Turret1", "m4_erla_tower", 1531, 2, "m4_erla_tower.001", 465, 2),
        "M4 Sherman DD" or "M4A1 1944 Sherman" =>
            new("Turret2", "m4_erla_tower", 1576, 2, "m4_erla_tower.001", 496, 2),
        "M4 Sherman uk" or "M4 Sherman Winter" or "M4 Sherman" or "M4A1 1942 Sherman" =>
            new("Turret3", "m4_erla_tower.002", 1649, 2, "m4_erla_tower.001", 474, 2),
        "M4A0 1944 105 Sherman" =>
            new("Turret4", "m4_high_bustle_turret", 2009, 3, "m4_high_bustle_turret.001", 540, 3),
        "M4A2 1942 Sherman" =>
            new("Turret5", "m4_erla_tower.002", 1653, 2, "m4_erla_tower.001", 474, 2),
        "M4A2 1943 Sherman" =>
            new("Turret6", "m4_erla_tower", 1535, 2, "m4_erla_tower.001", 469, 2),
        "M4A2 1944 Sherman" =>
            new("Turret7", "m4_high_bustle_turret", 1978, 3, "m4_high_bustle_turret.001", 545, 3),
        "M4A3 75 Sherman" or "M4A3R3 Zippo Sherman" =>
            new("Turret8", "m4_high_bustle_turret", 1978, 3, "m4_high_bustle_turret.001", 544, 3),
        "M4A4 1943 Sherman" =>
            new("Turret9", "m4_erla_tower.002", 1845, 3, "m4_erla_tower.001", 550, 3),
        "Sherman Firefly UK" or "Sherman Firefly" =>
            new("Turret10", "m4_erla_tower", 1629, 3, "m4_erla_tower.001", 505, 3),
        "M4A1 76w Sherman" or "M4A2 76 (Sov) Sherman" or "M4A3 76 Sherman" =>
            new("T23Loader", "mk23_turret.002", 2562, 2, "mk23_turret.001", 818, 2),
        _ => null
    };
}
