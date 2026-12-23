using HarmonyLib;

namespace ERRFO;

internal static class VehicleCrewMembership
{
    // Used only at boarding/forced-return events. A crew label alone cannot
    // establish which vehicle a soldier belongs to.
    internal static bool Belongs(Vehicle vehicle,Soldier unit)
    {
        var squad=unit.joinedSquad;
        if(squad?.IsVehicleCrew!=true||vehicle.seats==null)return false;
        var external=RearDeckGun.For(vehicle)?.Seat;
        foreach(var seat in vehicle.seats)
        {
            if(seat==null||seat.Pointer==external?.Pointer)continue;
            var other=seat.unitSet;
            if(other!=null&&other.IsAlive&&other.Pointer!=unit.Pointer&&other.joinedSquad?.Pointer==squad.Pointer)
                return true;
        }
        return false;
    }
    internal static bool OutsiderBoarding(Vehicle vehicle,Soldier unit)
    {
        if(unit==null||PlayerController.currentController?.ControlledCharacter?.Pointer!=unit.Pointer||
            unit.GetCurrentVehicle()?.Pointer==vehicle.Pointer)return false;
        // Fixed guns also have Vehicle seats. Tanks and half-tracks use the
        // wheeled chassis hierarchy; LVT transports use LandingCraft instead.
        if(GroundMotion.Wheels(vehicle)==null &&
            !(vehicle.TryCast<LandingCraft>()!=null && GroundCrewBlastPolicy.AmphibiousGround(vehicle.name_id)))return false;
        if(vehicle.IsEmpty()||
            !ResourcesManager.IsSameFactionOrCivilian(unit.faction,vehicle.GetVehicleFaction()))return false;
        return !HasSquadmate(vehicle,unit);
    }
    // Boarding convenience only: infantry and exterior gunners also qualify.
    // Do not use this broader exception to assign vehicle-crew return seats.
    internal static bool HasSquadmate(Vehicle vehicle,Soldier unit)
    {
        var squad=unit.joinedSquad;
        if(squad==null||vehicle.seats==null)return false;
        foreach(var seat in vehicle.seats)
        {
            var other=seat?.unitSet;
            if(other!=null&&other.IsAlive&&other.Pointer!=unit.Pointer&&
                other.joinedSquad?.Pointer==squad.Pointer)return true;
        }
        return false;
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetOnVehicle))]
internal static class OutsiderCommanderControl
{
    private static void Prefix(Vehicle __instance,Soldier __1,out bool __state)
    {
        __state=false;
        try{__state=VehicleCrewMembership.OutsiderBoarding(__instance,__1);}
        catch(Exception e){Compatibility.Error("Outsider commander control","boarding",e);}
    }
    private static void Postfix(Vehicle __instance,Soldier __1,bool __state)
    {if(__state&&__1?.GetCurrentVehicle()?.Pointer==__instance.Pointer)__instance.playerCanDriveFromAnySeat=false;}
}
