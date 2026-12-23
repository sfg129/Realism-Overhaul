namespace ERRFO;

internal static class NativeAALoopPolicy
{
    // Audio scopes only: these weapons must never enter the volley dispatcher.
    internal static bool Matches(string vehicle, string weapon)
    {
        string name = AircraftVolleyPolicy.CanonicalPlane(vehicle);
        return name is "M45Quadmount" or "M3 Half-Track M45 Quadmount" ? weapon == "TWD_Browning50Cal_multi"
            : AircraftVolleyPolicy.MixedAA(name) && weapon == "TWD_Browning50Cal";
    }
    internal static int Rate(string vehicle, string weapon)
        => AircraftVolleyPolicy.MixedAA(vehicle) && weapon == MixedAAPolicy.Weapon ? MixedAAPolicy.Rpm : 0;
    internal static int Capacity(string vehicle, string weapon, int barrels)
        => Matches(vehicle,weapon)&&barrels==PhysicalBarrels(vehicle)?barrels*2*100:0;
    internal static int SupplyUnits(string vehicle,string weapon,int barrels)=>Capacity(vehicle,weapon,barrels)/100;
    internal static int ReloadBarrel(int supplySlot)=>supplySlot/2;
    internal static int PhysicalBarrels(string vehicle) => AircraftVolleyPolicy.CanonicalPlane(vehicle) is
        "M45Quadmount" or "M3 Half-Track M45 Quadmount" ? 4 : AircraftVolleyPolicy.MixedAA(vehicle) ? 2 : 0;
    internal static readonly AircraftAudioSpec Sound = new("TWD_Browning50Cal_multi", 1, 9, 14, 800, true);
    internal static AircraftAudioSpec ForWeapon(string weapon) => Sound with { Weapon = weapon, SoundFamily = "M45Loop" };
}
