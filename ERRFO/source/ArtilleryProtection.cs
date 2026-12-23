using HarmonyLib;
using System.Reflection;

namespace ERRFO;

internal static class ArtilleryProtection
{
    private static readonly HashSet<IntPtr> ordinaryAmmo=new();
    internal static bool Ready {get;private set;}
    internal static void Initialize()
    {
        if(!Compatibility.HasHook(nameof(ArtillerySmallArmsPatch)))throw new MissingMethodException("Fixed artillery projectile hook");
        foreach(string id in PenetrationPolicy.SmallArms.Keys)
            if(OptionalAmmoDefinitions.TryAp(id,"fixed artillery small-arms classification",out var bullet))ordinaryAmmo.Add(bullet.Pointer);
        // Shotgun is a native shell type, not AP. Identity validation still
        // applies; classifying it must not reject a perfectly valid cartridge.
        if(OptionalAmmoDefinitions.TryGet("gauge12","fixed artillery shotgun classification",out var shotgun))ordinaryAmmo.Add(shotgun.Pointer);
        Ready=true;
        Compatibility.Report("ArtilleryProtection","startup","APPLIED",$"{ordinaryAmmo.Count} ordinary pistol/carbine/intermediate/rifle/shotgun source cartridges;fixed deployments only;private mixed-belt/velocity donors resolved;all fixed mount parts protected;AT rifles/HMG/cannon excluded");
    }
    internal static bool Block(VehicleDamagablePart part,BulletData data)
    {
        if(!Ready || part is null || data is null)return false;
        var owner=part.rootVeh;
        if(owner==null||!ArtilleryDamagePolicy.Protected(string.IsNullOrEmpty(owner.name_id)?owner.gameObject.name:owner.name_id))return false;

        // Resolve the source identity, not caliber/mass or the belt's first round.
        return ordinaryAmmo.Contains(AircraftMuzzleVelocity.SourcePointer(data.Pointer));
    }
    internal static void Clear(){Ready=false;ordinaryAmmo.Clear();FixedGunWreck.Clear();}
}

[HarmonyPatch]
internal static class ArtillerySmallArmsPatch
{
    private static IEnumerable<MethodBase> TargetMethods()=>ArmorTypePatch.TargetMethods();
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(VehicleDamagablePart __instance,BulletData __0,ref bool __result)
    {
        if(!ArtilleryProtection.Block(__instance,__0))return true;
        __result=false;return false;
    }
}
