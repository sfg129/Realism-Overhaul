namespace ERRFO;

// Explicit reference limits for the two M5A1 bow-MG castings. They limit the
// geometric path, while existing ammunition obliquity/range rules still apply.
internal static class ArmorGeometryLimits
{
    private static readonly Dictionary<IntPtr,float> limits=new();
    private static readonly Dictionary<IntPtr,List<IntPtr>> vehicles=new();
    internal static void Add(Vehicle vehicle,VehicleDamagablePart part,float maximum)
    {
        if(!float.IsFinite(maximum)||maximum<part.armorThickness)throw new InvalidDataException("Armor geometry limit");
        limits[part.Pointer]=maximum;
        if(!vehicles.TryGetValue(vehicle.Pointer,out var ids))vehicles[vehicle.Pointer]=ids=new();
        if(!ids.Contains(part.Pointer))ids.Add(part.Pointer);
    }
    internal static void Remove(VehicleDamagablePart part)=>limits.Remove(part.Pointer);
    internal static void Forget(Vehicle vehicle)
    {if(vehicles.Remove(vehicle.Pointer,out var ids))foreach(var id in ids)limits.Remove(id);}
    internal static bool Contains(VehicleDamagablePart part)=>limits.ContainsKey(part.Pointer);
    internal static bool Physical(VehicleDamagablePart part,BulletData ammo,float angle,out float mm)
    {
        mm=0;if(!limits.TryGetValue(part.Pointer,out float maximum))return false;
        float a=ArmorIncidence.Angle(ammo.caliber,part.armorThickness,angle);
        mm=ammo.IsHe()||!part.considerAngledArmor?part.armorThickness:
            Math.Min(maximum,part.armorThickness/Math.Max(.0001f,Math.Abs(MathF.Cos(a*MathF.PI/180))));
        return true;
    }
}
