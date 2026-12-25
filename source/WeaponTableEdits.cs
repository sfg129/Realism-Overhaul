using HarmonyLib;
namespace ERRFO;

internal static class WeaponTableEdits
{
    private sealed record Entry(TurretWeapon Weapon,IntPtr Vehicle,WeaponTableRule Rule);
    private static readonly Dictionary<IntPtr,Entry> entries=new();
    private static readonly Dictionary<IntPtr,IntPtr> unrelated=new();
    internal static void Prepare(TurretWeapon weapon,string unit,Vehicle? vehicle)
    {
        if(weapon?.data==null||unrelated.ContainsKey(weapon.Pointer))return;
        if(!entries.TryGetValue(weapon.Pointer,out var e))
        {
            if(vehicle==null)return;
            var r=WeaponTablePolicy.Find(unit,weapon.data.name)??AmmoRule(weapon);
            if(r==null){unrelated[weapon.Pointer]=vehicle.Pointer;return;}
            entries.Add(weapon.Pointer,e=new(weapon,vehicle.Pointer,r));
            Compatibility.Report("WeaponTable",unit+"/"+weapon.data.name,"APPLIED",r.ToString());
        }
        Apply(e);
    }
    private static WeaponTableRule? AmmoRule(TurretWeapon weapon)
    {
        var source=weapon.ammos??weapon.data.ammos;if(source==null)return null;
        foreach(var slot in source)
        {
            if(WeaponTablePolicy.AmmoRule(slot.bullet_id) is {} direct)return direct;
            if(slot.usedBulletData_cache!=null&&MappedResources.bullets.TryGetValue("krupp_k5_he",out var known)&&slot.usedBulletData_cache.Pointer==known.Pointer)
                return WeaponTablePolicy.AmmoRule("krupp_k5_he");
        }
        return null;
    }
    private static void Apply(Entry e)
    {
        if(e.Rule.Rpm is float rpm)e.Weapon.roundPerMinute=checked((int)rpm);
        if(e.Rule.Spread is float spread)
            e.Weapon.dispersionAngle=P51Volley.ForWeapon(e.Weapon)?.RocketSpread ?? spread;
        if(e.Rule.Reload is float reload)e.Weapon.reloadTime=reload;
        // Every autocannon audio bank has an explicit rate rule. Spread-only
        // entries must not read the native asset name on every shot.
        if(e.Rule.Rpm.HasValue)GroundAutocannonAudio.Apply(e.Weapon);
    }
    internal static void Reapply(TurretWeapon weapon){if(entries.TryGetValue(weapon.Pointer,out var e))Apply(e);}
    internal static void PrepareGun(TurretGun gun)
    {
        var v=gun.rootVehicle;if(v==null||gun.weapons==null)return;
        var unit=v.name_id;
        if(string.IsNullOrEmpty(unit))unit=v.gameObject.name;
        foreach(var w in gun.weapons)if(w!=null)Prepare(w,unit,v);
    }
    internal static void Forget(IntPtr vehicle)
    {
        foreach(var k in entries.Where(e=>e.Value.Vehicle==vehicle).Select(e=>e.Key).ToArray())entries.Remove(k);
        foreach(var k in unrelated.Where(e=>e.Value==vehicle).Select(e=>e.Key).ToArray())unrelated.Remove(k);
    }
    internal static void Clear(){entries.Clear();unrelated.Clear();GroundAutocannonAudio.Clear();}
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Awake))]
internal static class WeaponTableAwakePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretGun __instance)
    {try{WeaponTableEdits.PrepareGun(__instance);}catch(Exception e){Compatibility.Error("WeaponTable","spawn",e);}}
}
[HarmonyPatch(typeof(TurretWeapon),nameof(TurretWeapon.ApplyData))]
internal static class WeaponTableApplyPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretWeapon __instance)=>WeaponTableEdits.Reapply(__instance);
}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class WeaponTableStartPatch
{
    private static void Postfix(TurretGun __instance)
    {try{WeaponTableEdits.PrepareGun(__instance);}catch(Exception e){Compatibility.Error("WeaponTable","start",e);}}
}
