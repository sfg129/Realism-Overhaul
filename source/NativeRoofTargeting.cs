namespace ERRFO;

// Audited exceptions share the .50 station with a 37 mm cannon. Targeting is
// station-wide; the user explicitly included these and both M45 installations.
internal static class NativeRoofTargeting
{
    internal static bool MixedStation(string unit,string mount)=>mount=="AATURRET"
        && unit is "M3HALFTRACKAA" or "M15A1CGMC" or "MK28E1CGMC";
    internal static bool FixedQuad(string unit,string mount)=>unit=="M45QUADMOUNT"&&mount=="M45QUADMOUNT";
    internal static bool Eligible(bool groundVehicle,bool fixedQuad,float elevation,bool heavy,bool otherWeapons,bool mixed)
        =>(groundVehicle||fixedQuad)&&float.IsFinite(elevation)&&elevation>=60&&heavy&&(!otherWeapons||mixed);
    internal static bool Supports(Vehicle vehicle,Seats seat)
    {
        var gun=seat.connectedTurret?.TryCast<TurretGun>();
        if(gun==null||gun.xAxis==null||gun.yAxis==null||gun.weapons==null||vehicle.TryCast<VehiclePlane>()!=null)return false;
        string unit=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id)?vehicle.gameObject.name:vehicle.name_id);
        string mount=GroundWeaponPolicy.Normalize(gun.name);
        bool heavy=false,other=false;
        foreach(var weapon in gun.weapons)
        {
            var ammo=weapon?.ammos??weapon?.data?.ammos;
            if(ammo==null||ammo.Length==0){other=true;continue;}
            foreach(var slot in ammo)
            {
                var bullet=slot?.GetBulletData();
                if(bullet!=null&&RoofAiPolicy.HeavyCalibre(bullet.caliber))heavy=true;
                else other=true;
            }
        }
        // LVT2/4 use LandingCraft and the mortar M4 uses plain Vehicle.
        bool ground=vehicle.TryCast<VehicleWithWheels>()!=null||unit is "LVT2MGS" or "LVT4MGS" or "M4A1HALFTRACK";
        return Eligible(ground,FixedQuad(unit,mount),gun.xAxisBond,heavy,other,MixedStation(unit,mount));
    }
}
