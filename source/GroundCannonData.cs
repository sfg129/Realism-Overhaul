using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class GroundCannonData
{
    private sealed class Snapshot
    {
        internal readonly BulletData Data;
        internal readonly int Speed,Pen,Mass,Shells;
        internal readonly ShellType Type;
        internal readonly float PartDamage,BlastDamage,Radius,BlastPen;
        internal readonly BulletBehaviour Behaviour;
        internal readonly string Tracer,Effect;
        internal readonly bool AlwaysTracer;
        internal Snapshot(BulletData data)
        {
            Data=data; Speed=data.speed; Type=data.shellType; Pen=data.mmPenetration; Mass=data.mass_grains;
            PartDamage=data.penetrationDamage; BlastDamage=data.explosionDamage; Radius=data.explosion_radius;
            BlastPen=data.explosion_penetration; Behaviour=data.behaviour; Shells=data.firedShells;
            Tracer=data.tracer_prefab; Effect=data.explosion_particle_prefab; AlwaysTracer=data.always_tracer;
        }
        internal bool OtherFieldsUnchanged(string? expectedEffect = null, BulletData? impact = null, float? expectedRadius = null) => Data.mass_grains==Mass
            && Data.penetrationDamage==(impact?.penetrationDamage ?? PartDamage) && Data.explosionDamage==(impact?.explosionDamage ?? BlastDamage)
            && Data.explosion_radius==(expectedRadius ?? impact?.explosion_radius ?? Radius) && Data.explosion_penetration==(impact?.explosion_penetration ?? BlastPen)
            && Data.behaviour==(impact?.behaviour ?? Behaviour) && Data.firedShells==Shells
            && Data.tracer_prefab==Tracer && Data.explosion_particle_prefab==(expectedEffect ?? Effect) && Data.always_tracer==AlwaysTracer;
    }
    private static readonly Dictionary<string, Snapshot> originals = new(StringComparer.Ordinal);
    internal static bool Ready { get; private set; }
    private static readonly HashSet<string> converted=new(StringComparer.Ordinal);
    internal static void Apply()
    {
        if(Ready)return;
        foreach(string id in GroundCannonPolicy.Speeds.Keys.Concat(GroundCannonPolicy.HeRadii.Keys).Distinct(StringComparer.Ordinal))
        {
            if(!AmmoCompatibility.Donor("GroundCannonData",id,out var data))continue;
            var before=new Snapshot(data);
            Compatibility.Ledger.Attempt("GroundCannonData",id,()=>{
                AmmoCompatibility.Observe("GroundCannonData",id,data,"speed/radius and scoped shell conversion");
                originals.Add(id,before);
                if(GroundCannonPolicy.Speeds.TryGetValue(id,out int speed))data.speed=speed;
                if(GroundCannonPolicy.HeRadii.TryGetValue(id,out float radius))data.explosion_radius=radius;
                if(GroundCannonPolicy.MediumHeatEffect(id))
                {
                    data.shellType=ShellType.HEAT;data.explosion_particle_prefab=GroundCannonPolicy.Heat105Effect;
                    if(id==GroundCannonPolicy.Converted105Heat)data.mmPenetration=GroundCannonPolicy.Heat105Penetration;
                    converted.Add(id);
                }
                if(id==FrenchGroundPolicy.Converted47&&AmmoCompatibility.Donor("French47AP",FrenchGroundPolicy.Native47Ap,out var ap))
                {FrenchGroundPolicy.ApplyApImpact(data,ap);converted.Add(id);}
                VerifyOne(id,before);
            },()=>{RestoreOne(before);originals.Remove(id);converted.Remove(id);},true);
        }
        // Its independent copies can still be built if a shared shell is absent.
        Compatibility.Run("GroundWeaponData",GroundWeaponData.Apply,GroundWeaponData.Restore);
        Ready=originals.Count!=0||GroundWeaponData.Ready;
    }
    private static void RestoreOne(Snapshot row)
    {
        row.Data.speed=row.Speed;row.Data.shellType=row.Type;row.Data.mmPenetration=row.Pen;row.Data.explosion_particle_prefab=row.Effect;
        row.Data.penetrationDamage=row.PartDamage;row.Data.explosionDamage=row.BlastDamage;row.Data.explosion_radius=row.Radius;row.Data.explosion_penetration=row.BlastPen;row.Data.behaviour=row.Behaviour;
    }
    private static void VerifyOne(string id,Snapshot original)
    {
        bool heat=converted.Contains(id)&&GroundCannonPolicy.MediumHeatEffect(id);
        bool french=converted.Contains(id)&&id==FrenchGroundPolicy.Converted47;
        var expected=heat?ShellType.HEAT:french?ShellType.AP:original.Type;
        int pen=id==GroundCannonPolicy.Converted105Heat&&heat?GroundCannonPolicy.Heat105Penetration:original.Pen;
        string? effect=heat?GroundCannonPolicy.Heat105Effect:null;
        var impact=french?MappedResources.bullets[FrenchGroundPolicy.Native47Ap]:null;
        if(impact!=null)effect=impact.explosion_particle_prefab;
        float? radius=GroundCannonPolicy.HeRadii.TryGetValue(id,out float r)?r:null;
        int speed=GroundCannonPolicy.Speeds.TryGetValue(id,out int v)?v:original.Speed;
        if(original.Data.speed!=speed||original.Data.shellType!=expected||original.Data.mmPenetration!=pen||!original.OtherFieldsUnchanged(effect,impact,radius))throw new InvalidOperationException("Ground cannon data mismatch: "+id);
    }
    internal static void Verify()
    {
        GroundWeaponData.Verify();
        foreach(var row in originals)VerifyOne(row.Key,row.Value);
    }
    internal static void Restore()
    {
        Ready=false;
        Compatibility.Cleanup("GroundWeaponData",GroundWeaponData.Restore);
        foreach(var row in originals.Values)Compatibility.Cleanup("GroundCannonData",()=>RestoreOne(row));
        originals.Clear();converted.Clear();
    }

    // Work on the weapon's private ammunition array. The shared data asset
    // remains a baseline for subsequent supply calls and ApplyData resets.
    internal static bool Prepare(TurretWeapon weapon, string? vehicle = null)
    {
        if (!Ready) return false;
        var current=weapon.ammos;
        if (current==null || current.Length==0) current=weapon.data?.ammos;
        if (current==null || current.Length==0) return false;
        var baseline=weapon.data?.ammos ?? current;
        string removed,ap,he;
        if (baseline.Any(a=>a.bullet_id==GroundCannonPolicy.Removed75Heat))
        { removed=GroundCannonPolicy.Removed75Heat; ap=GroundCannonPolicy.Ap75; he=GroundCannonPolicy.He75; }
        else if (baseline.Any(a=>a.bullet_id==GroundCannonPolicy.RemovedVickersHeat))
        { removed=GroundCannonPolicy.RemovedVickersHeat; ap=GroundCannonPolicy.VickersAp; he=GroundCannonPolicy.VickersHe; }
        else return false;
        if (!current.Any(a=>a.bullet_id==ap) || !current.Any(a=>a.bullet_id==he)) return false;
        int total=checked(baseline.Where(a=>a.bullet_id==ap || a.bullet_id==he || a.bullet_id==removed).Sum(a=>a.start_ammo_count));
        var target=GroundCannonPolicy.Split75(total);
        string loaded=weapon.loadedAmmo_id>=0 && weapon.loadedAmmo_id<current.Length
            ? current[weapon.loadedAmmo_id].bullet_id : "";
        if (loaded==removed) loaded=ap;
        int loadedCount=Math.Max(0,(int)weapon.loadedAmmoCount);
        var kept=current.Where(a=>a.bullet_id!=removed).ToArray();
        bool changed=kept.Length!=current.Length;
        for (int i=0;i<kept.Length;i++)
        {
            var a=kept[i];
            int? desired=a.bullet_id==ap ? (vehicle!=null && GroundCannonSupplyPolicy.TryGet(vehicle,ap,out int plannedAp) ? plannedAp : target.Ap)
                : a.bullet_id==he ? (vehicle!=null && GroundCannonSupplyPolicy.TryGet(vehicle,he,out int plannedHe) ? plannedHe : target.He) : null;
            if (desired==null) continue;
            int stock=Math.Max(0,desired.Value-(loaded==a.bullet_id ? loadedCount : 0));
            changed|=stock!=a.start_ammo_count;
            // TurretWeaponBullet is an IL2CPP value-type wrapper: copy fields
            // into a fresh value, then write it back into the new native array.
            kept[i]=new TurretWeaponBullet {
                bullet_id=a.bullet_id, start_ammo_count=stock,
                totalStoredAmmo=a.totalStoredAmmo, usedBulletData_cache=a.usedBulletData_cache
            };
        }
        if (!changed) return false;
        int index=Array.FindIndex(kept,a=>a.bullet_id==loaded);
        weapon.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(kept);
        weapon.loadedAmmo_id=checked((short)(index>=0 ? index : 0));
        return true;
    }
    internal static void PrepareGun(TurretGun gun)
    {
        if (!Ready || gun.weapons==null) return;
        GroundWeaponData.PrepareGun(gun);
        bool targeted=false;
        var owner = gun.rootVehicle ?? gun.GetRootVehicle();
        string? ownerName = owner == null ? null : string.IsNullOrEmpty(owner.name_id) ? owner.gameObject.name : owner.name_id;
        foreach (var weapon in gun.weapons)
        {
            if (weapon==null) continue;
            var baseline=weapon.data?.ammos;
            if ((weapon.ammos?.Any(a=>a.bullet_id is GroundCannonPolicy.Removed75Heat or GroundCannonPolicy.RemovedVickersHeat)??false)
                || (baseline?.Any(a=>a.bullet_id is GroundCannonPolicy.Removed75Heat or GroundCannonPolicy.RemovedVickersHeat)??false)) targeted=true;
            Prepare(weapon, ownerName);
        }
        if (!targeted) return;
        GroundWeaponData.RefreshAmmoSlots(gun);
        var selected=gun.selectedWeapon;
        if (selected?.ammos!=null && (gun.selectedAmmo_id<0 || gun.selectedAmmo_id>=selected.ammos.Length))
            gun.selectedAmmo_id=selected.loadedAmmo_id;
        var inventory=(gun.rootVehicle??gun.GetRootVehicle())?.GetInventory()?.inventory;
        if (inventory!=null) MigrateInventory(inventory);
    }
    internal static void MigrateInventory(Inventory inventory)
    {
        // Old saves/network inventory may still contain generic shells tagged
        // with the retired ID. Preserve their actual remaining round count.
        foreach (var item in inventory.items.ToArray())
        {
            var shell=item.TryCast<VirtualShellAmmo>();
            if (shell==null || (shell.bullet_data_id is not GroundCannonPolicy.Removed75Heat and not GroundCannonPolicy.RemovedVickersHeat)) continue;
            bool vickers=shell.bullet_data_id==GroundCannonPolicy.RemovedVickersHeat;
            string ap=vickers?GroundCannonPolicy.VickersAp:GroundCannonPolicy.Ap75,he=vickers?GroundCannonPolicy.VickersHe:GroundCannonPolicy.He75;
            int count=shell.GetAmmoCount();
            if (count>0)
            {
                var split=GroundCannonPolicy.Split75(count);
                if (split.Ap>0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell",ap,split.Ap));
                if (split.He>0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell",he,split.He));
            }
            inventory.RemoveVirtualItem(item);
        }
    }
}

[HarmonyPatch(typeof(TurretWeapon),nameof(TurretWeapon.ApplyData))]
internal static class GroundCannonApplyDataPatch
{
    private static void Postfix(TurretWeapon __instance)
    {
        try { GroundCannonData.Prepare(__instance); GroundWeaponData.AfterApply(__instance); }
        catch (Exception e) { Compatibility.Error("GroundCannon","ammo-layout",e); }
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.AcquireAmmo))]
internal static class GroundCannonSupplyPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(TurretGun __instance)
    {
        try { GroundCannonData.PrepareGun(__instance); }
        catch (Exception e) { Compatibility.Error("GroundCannon","supply",e); }
    }
}
