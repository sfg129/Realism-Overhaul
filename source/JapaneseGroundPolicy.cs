namespace ERRFO;

internal static class JapaneseGroundPolicy
{
    internal const string Type97Magazine = "errfo_ground_type97_mag20";
    internal const string Loose65 = "ammo_65x50jap";
    // Retain the old private ID so saved Ka-Mi shell inventories still resolve.
    internal const string KamiAphe = "errfo_kami37_aphe";
    internal static void ApplyKamiSolidAp(BulletData round)
    {
        round.shellType = ShellType.AP;
        round.behaviour = (BulletBehaviour)0;
        round.explosionDamage = 0; round.explosion_radius = 0; round.explosion_penetration = 0;
        round.explosion_particle_prefab = "";
    }
    internal const int EarlyLoaded = 30,EarlyReserve = 40 * 30;
    // Stock TWD_cal303_belt used by both fixed Vickers variants is450rpm.
    internal const int Capacity = 20,Rpm = 500,VickersRpm = 450,Spares = 40;
    internal static readonly GroundWeaponRule[] Rules = {
        new("errfo_ground_type92", "770x58mm_jap", 732),
        new("errfo_ground_type97", "770x58mm_jap", 724),
        new("errfo_ground_jap65", "65x50mm_jap", 744),
        // Actual serialized infantry Type97 AT rifle muzzleVelocity is866.
        new("errfo_ground_type97_at", "20mm_type97", 866),
        new("errfo_ground_type98_aa", "20mm_type99", 792),
        new("errfo_jp94_37_aphe", "37mm_type1_aphe", 580),
        new("errfo_jp94_37_he", "37mm_type1_he", 580),
        new(KamiAphe, "37mm_type1_aphe", 760, Penetration: 54),
        new("errfo_jptank47_ap", "47mm_type1_ap", 808),
        new("errfo_jptank47_he", "47mm_type1_he", 808)
    };
    internal static bool Tank97(string vehicle) => vehicle is "TYPE2BOATTANK" or "TYPE2TANK" or "TYPE4KENU"
        or "TYPE95TANK" or "TYPE97TEKEMG" or "TYPE97TANK" or "TYPE97TANK47MM";
    internal static bool Early65(string vehicle) => vehicle is "TYPE89YIGO" or "TYPE94TANKETTE" or "TYPE93ARMOUREDCAR";
    internal static bool Kami(string vehicle) => vehicle is "TYPE2BOATTANK" or "TYPE2TANK";
    internal static bool Type94Cannon(string vehicle) => vehicle is "TYPE95TANK" or "TYPE97TEKE";
    internal static bool IsType97(string vehicle, string weapon) => Tank97(vehicle) && weapon == "TWD_type92_belt";
    internal static bool IsType92(string vehicle, string weapon) => weapon == "TWD_type92_belt"
        && vehicle.StartsWith("TYPE92STATIONARY", StringComparison.Ordinal);
    internal static bool Potential(string weapon) => weapon is "TWD_type92_belt" or "TWD_type97_at_mag7"
        or "TWD_type99_20mm_mag20" or "TWD_37mm_type1" or "TWD_47mm_type1" or "TWD_75mm_l24" or "TWD_57mm_type90" or "TWD_57mm_type97";
    internal static string? Target(string vehicle, string weapon, string ammo)
    {
        if (weapon == "TWD_type92_belt" && (ammo is "type92_belt" or Type97Magazine or Loose65))
        {
            if (Tank97(vehicle)) return "errfo_ground_type97";
            if (Early65(vehicle)) return "errfo_ground_jap65";
            if (IsType92(vehicle, weapon))
                return "errfo_ground_type92";
        }
        if (weapon == "TWD_type97_at_mag7" && vehicle == "TYPE97STATIONARY" && ammo == "type97_at_mag7") return "errfo_ground_type97_at";
        if (weapon == "TWD_type99_20mm_mag20" && vehicle == "TYPE98AA" && ammo == "type99_20mm_mag20") return "errfo_ground_type98_aa";
        if (weapon == GenericWeapon(vehicle))
        {
            string prefix = Kami(vehicle) ? "errfo_kami37_" : Type94Cannon(vehicle) ? "errfo_jp94_37_" : vehicle == "TYPE97TANK" ? "errfo_jptank47_" : "errfo_jp38_75_";
            foreach (var rule in Rules)
                if (rule.Id.StartsWith(prefix, StringComparison.Ordinal) && (ammo == rule.Donor || ammo == rule.Id)) return rule.Id;
        }
        return null;
    }
    internal static string? GenericWeapon(string vehicle) => Type94Cannon(vehicle) || Kami(vehicle) ? "TWD_37mm_type1"
        : vehicle == "TYPE97TANK" ? "TWD_47mm_type1" : null;
    internal static bool Generic(string id) => id.StartsWith("errfo_jp94_37_", StringComparison.Ordinal)
        || id.StartsWith("errfo_jptank47_", StringComparison.Ordinal) || id.StartsWith("errfo_jp38_75_", StringComparison.Ordinal)
        || id == KamiAphe;
}
