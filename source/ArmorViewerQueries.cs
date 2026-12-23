using UnityEngine;
namespace ERRFO;

// Read-only presentation metadata. Registration/cleanup follows armor lifetime;
// the independent viewer never executes projectile or damage hooks.
internal static class ArmorViewerQueries
{
    private static readonly Dictionary<IntPtr,(IntPtr Vehicle,int Category)> categories=new();
    internal static void Register(Vehicle vehicle,VehicleDamagablePart part,bool layer,bool applique)
        =>categories[part.Pointer]=(vehicle.Pointer,layer?(applique?1:2):0);
    internal static void Remove(VehicleDamagablePart part)=>categories.Remove(part.Pointer);
    internal static void Forget(Vehicle vehicle)
    {foreach(var key in categories.Where(p=>p.Value.Vehicle==vehicle.Pointer).Select(p=>p.Key).ToArray())categories.Remove(key);}
    // Category is also used by debris landing and the existing path evaluator.
    // Display classification must not change either of those consumers.
    public static bool DisplayExterior(VehicleDamagablePart part)
    {
        if(GroundArmorOverlap.For(part)?.Role==2)return true;
        if(RoofGunArmor.Isolated(part)&&!GroundMechanismEntry.Contains(part))return true;
        // A port can lead directly into the hull for non-HE ammunition. Exposed
        // mechanisms and volume assemblies can also have their own entry path.
        if(GroundMechanismEntry.IsDeckCover(part)||GroundDamageRegion.Assembly(part))return false;
        return GroundLayeredArmor.PreviewData.Layer(part);
    }
    public static int Category(VehicleDamagablePart part)
    {
        if(categories.TryGetValue(part.Pointer,out var value))return value.Category;
        if(!GroundLayeredArmor.IsSkirt(part))return 0;
        // Legacy resources predate the explicit presentation flag. Known plate
        // names are matched once at viewer construction, never every frame.
        string n=part.gameObject.name;
        return n.Contains("skirt",StringComparison.OrdinalIgnoreCase)||n.Contains("shurtzen",StringComparison.OrdinalIgnoreCase)
            ||n.Contains("applique",StringComparison.OrdinalIgnoreCase)||n.Contains("spare",StringComparison.OrdinalIgnoreCase)
            ||n.Contains("cheek",StringComparison.OrdinalIgnoreCase)?1:2;
    }
    public static void Rule(VehicleDamagablePart part,out long assembly,out int role,out bool frontOnly,out Vector3 axis,out long conditional)
    {
        var value=GroundArmorOverlap.For(part);
        assembly=value==null?0:value.Assembly[0].Part.Pointer.ToInt64();
        role=value?.Role??-1;frontOnly=value?.FrontOnly??false;axis=value?.Axis.forward??Vector3.zero;
        conditional=GroundLayeredArmor.PreviewData.Backing(part);
    }
    public static bool OrientedRule(VehicleDamagablePart part,out long entity)
    {var s=GroundArmorOverlap.For(part);entity=s?.EntityKey??0;return s?.Entry!=null;}
    public static int EntryFacing(VehicleDamagablePart part,Vector3 point,Vector3 direction)
        =>GroundArmorOverlap.EntryFacing(part,point,direction);
    public static bool AcceptBacking(VehicleDamagablePart part,Vector3 direction)=>GroundArmorOverlap.AcceptBacking(part,direction);
    public static bool DamageEntryAllowed(VehicleDamagablePart part,Vector3 point,Vector3 direction)=>GroundDamageRegion.Allows(part,point,direction);
    public static float DamageEntryDistance(VehicleDamagablePart part,Vector3 point,Vector3 direction)
    {
        if(GroundMechanismEntry.OpenDeck(part,point,direction,out float below))return below;
        bool allowed=GroundDamageRegion.TryEntry(part,point,direction,out float entry,out var backing,preview:true);
        return allowed&&backing==null?entry:float.NaN;
    }
}
