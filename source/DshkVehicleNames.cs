using HarmonyLib;

namespace ERRFO;

internal static class DshkVehicleNames
{
    internal static string? For(Vehicle vehicle)
    {
        if (Isu122Dshk.IsConverted(vehicle) || LateSovietMounts.Marked(vehicle))
            return Isu122Dshk.Display;
        return ForId(vehicle.name_id) ?? (string.IsNullOrEmpty(vehicle.name_id) ? ForId(vehicle.gameObject.name) : null);
    }

    internal static string? ForId(string? id)
    {
        if (string.IsNullOrEmpty(id) || !id.Contains("DSHK", StringComparison.OrdinalIgnoreCase))
            return null;
        return GroundWeaponPolicy.Normalize(id) switch
        {
            "IS21944DSHK" => "IS-2 1944 DShK",
            "ISU122DSHK" or "ERRFOISU122DSHK" => Isu122Dshk.Display,
            "ISU122SDSHK" => "ISU-122S DShK",
            "ISU152DSHK" => "ISU-152 DShK",
            _ => null
        };
    }
}

[HarmonyPatch(typeof(VehicleGUI), nameof(VehicleGUI.SetVehicleGUIEnabled))]
internal static class DshkVehicleHudName
{
    private static void Prefix(Seats? __0, ref string __1)
    {
        var vehicle = __0?.seatVehicle;
        if (vehicle != null && DshkVehicleNames.For(vehicle) is { } name) __1 = name;
    }
}
