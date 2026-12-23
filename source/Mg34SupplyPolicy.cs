namespace ERRFO;

internal static class Mg34SupplyPolicy
{
    internal const string Item = "errfo_mg34_belt150",Donor = "mg42_belt";
    internal const int Capacity = 150;
    internal static bool UsesDrum50(string vehicle) => GroundWeaponPolicy.Normalize(vehicle) is "SDKFZ2511939" or "SDKFZ251" or "SDKFZ250";
    internal static string SupplyItem(string vehicle) => UsesDrum50(vehicle) ? "mg42_mag" : Item;
    internal static int SupplyCapacity(string vehicle) => UsesDrum50(vehicle) ? 50 : Capacity;
    internal static bool Weapon(string vehicle, string? weapon)
        => weapon is "TWD_mg34_belt" or "TWD_mg34_mag"
        || weapon == "TWD_mg17_multi" && GroundWeaponPolicy.Normalize(vehicle).StartsWith("PANZERIII", StringComparison.Ordinal);
    internal static int Belts(int guns) => guns <= 0 ? 0 : guns == 1 ? 8 : checked(13 + (guns - 2) * 2);
    internal static int ConvertRounds(int rounds, int originalCapacity, int capacity = Capacity)
        => originalCapacity > 0 ? Math.Clamp((int)((long)Math.Max(0, rounds) * capacity / originalCapacity), 0, capacity) : 0;
    internal static bool TryRule(string vehicle, string ammo, int guns, out AmmoCapacityRule rule)
    {
        rule = default;
        if (ammo != Item || guns <= 0) return false;
        rule = new(vehicle, Item, checked(Belts(guns) * Capacity), Capacity, true);
        return true;
    }
}
