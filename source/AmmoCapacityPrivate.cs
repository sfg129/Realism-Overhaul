using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace ERRFO;

internal readonly record struct SupplySlot(long Entry,string Id,long Cache,AmmoCapacityRule? Rule);
internal static class SupplyReusePolicy
{
    internal static bool Matches(long owner,long data,long array,SupplySlot[] before,
        long currentOwner,long currentData,long currentArray,SupplySlot[] current)
        =>Mismatch(owner,data,array,before,currentOwner,currentData,currentArray,current,out _)==null;
    internal static string? Mismatch(long owner,long data,long array,SupplySlot[] before,
        long currentOwner,long currentData,long currentArray,SupplySlot[] current,out int slot)
    {
        slot=-1;
        if(owner!=currentOwner)return "owner";
        if(data!=currentData)return "weapon-data";
        if(array!=currentArray)return "ammo-array";
        if(before.Length!=current.Length)return "slot-count";
        for(int i=0;i<before.Length;i++)
        {
            if(before[i]==current[i])continue;slot=i;
            if(before[i].Entry!=current[i].Entry)return "entry";
            if(before[i].Id!=current[i].Id)return "ammo-id";
            if(before[i].Cache!=current[i].Cache)return "bullet-cache";
            return "capacity-rule";
        }
        return null;
    }

}
internal static partial class AmmoCapacity
{
    private sealed record SupplySnapshot(TurretWeapon Weapon,IntPtr Data,string DataName,int Barrels,int Loaded,int Selected,
        Il2CppReferenceArray<TurretWeaponBullet>? Source,TurretWeaponBullet?[] Entries,string[] Ids);
    private sealed record PrivateSupply(IntPtr Owner,IntPtr Data,Il2CppReferenceArray<TurretWeaponBullet> Array,
        SupplySlot[] Slots);
    // Generated IL2CPP structs are CLR classes. Array getters box a COPY,
    // so neither Type.IsValueType nor the temporary box pointer identifies a slot.
    private static readonly bool valueSlots=typeof(Il2CppSystem.ValueType).IsAssignableFrom(typeof(TurretWeaponBullet));
    internal static bool NativeValueSlots=>valueSlots;
    private static readonly Dictionary<IntPtr,PrivateSupply> privateSupplies=new();
    private const int MaxPrivateSupplies=4096,MaxPrivateEntries=32768,MaxEntriesPerSupply=256;
    private static int privateEntries;
    internal static int PrivateSupplyEntries=>privateEntries;
    private static void RemovePrivate(IntPtr key)
    {if(privateSupplies.Remove(key,out var old))privateEntries-=old.Slots.Length;}
    private static SupplySnapshot Snapshot(TurretWeapon weapon)
    {
        var source=weapon.ammos;var data=weapon.data;
        var entries=new TurretWeaponBullet?[source?.Length??0];var ids=new string[entries.Length];
        for(int i=0;i<entries.Length;i++){var entry=entries[i]=source![i];ids[i]=entry?.bullet_id??"";}
        return new(weapon,data?.Pointer??IntPtr.Zero,data?.name??"",weapon.firePosMulti?.Length??0,
            weapon.loadedAmmoCount,weapon.loadedAmmo_id,source,entries,ids);
    }
    private static bool PreparePrivate(string vehicleName,TurretWeapon weapon,IReadOnlyDictionary<string,int> loaded,
        IReadOnlyDictionary<string,int>? unloaded,int leeGrantBarrels,int dtGuns,int mg34Guns,IntPtr owner,SupplySnapshot snapshot)
    {
        var source=snapshot.Source;if(source==null)return false;
        var slots=new SupplySlot[snapshot.Entries.Length];bool any=false;
        for(int i=0;i<slots.Length;i++)
        {
            var entry=snapshot.Entries[i];AmmoCapacityRule? rule=null;
            if(entry!=null&&TryRule(vehicleName,snapshot.Ids[i],dtGuns,mg34Guns,out var r))
            {rule=AmmoCapacityPolicy.LeeGrantRule(r,leeGrantBarrels);any=true;}
            slots[i]=new(entry==null?0:valueSlots?i+1:entry.Pointer.ToInt64(),snapshot.Ids[i],entry?.usedBulletData_cache?.Pointer.ToInt64()??0,rule);
        }
        if(!any){RemovePrivate(weapon.Pointer);return false;}
        // Compute all checked target values before changing even an already
        // private entry. An overflow must leave the published structure intact.
        Span<int> targets=slots.Length<=64?stackalloc int[slots.Length]:new int[slots.Length];
        for(int i=0;i<slots.Length;i++)
        {
            if(slots[i].Rule is not {} rule)continue;
            loaded.TryGetValue(slots[i].Id,out int loadedRounds);int emptyWeapons=0;unloaded?.TryGetValue(slots[i].Id,out emptyWeapons);
            targets[i]=AmmoCapacityPolicy.StoredTarget(rule,loadedRounds,emptyWeapons);
        }
        privateSupplies.TryGetValue(weapon.Pointer,out var plan);
        int mismatchSlot=-1;
        string? mismatch=plan==null?"not-prepared":SupplyReusePolicy.Mismatch(plan.Owner.ToInt64(),plan.Data.ToInt64(),plan.Array.Pointer.ToInt64(),plan.Slots,
            owner.ToInt64(),snapshot.Data.ToInt64(),source.Pointer.ToInt64(),slots,out mismatchSlot);
        bool reusable=mismatch==null;
        Il2CppReferenceArray<TurretWeaponBullet> target;
        if(reusable)
        {target=plan!.Array;}
        else
        {
            target=new(slots.Length);
        }
        for(int i=0;i<slots.Length;i++)
        {
            // Fresh snapshot only: native reloads may have changed the stock
            // since the previous acquisition. Never keep boxed slots in a plan.
            var entry=snapshot.Entries[i];
            if(slots[i].Rule==null){if(!reusable)target[i]=entry!;continue;}
            if(!reusable&&!valueSlots)
            {
                var old=entry!;
                entry=new TurretWeaponBullet{bullet_id=snapshot.Ids[i],start_ammo_count=old.start_ammo_count,
                    totalStoredAmmo=old.totalStoredAmmo,usedBulletData_cache=old.usedBulletData_cache};
                slots[i]=slots[i] with{Entry=entry.Pointer.ToInt64()};
            }
            if(reusable&&entry!.start_ammo_count==targets[i])continue;
            int stock=entry!.totalStoredAmmo;
            entry.start_ammo_count=targets[i];
            target[i]=entry; // value-type writeback must follow all edits
            var written=target[i];
            if(written.start_ammo_count!=targets[i]||written.totalStoredAmmo!=stock)
            {
                throw new InvalidDataException("Native ammunition slot writeback failed: "+vehicleName+"/"+snapshot.Ids[i]);
            }
        }
        if(!reusable)
        {
            weapon.ammos=target; // publish only a complete, private structure
            RemovePrivate(weapon.Pointer);
            if(privateSupplies.Count<MaxPrivateSupplies&&slots.Length<=MaxEntriesPerSupply&&slots.Length<=MaxPrivateEntries-privateEntries)
            {privateSupplies[weapon.Pointer]=new(owner,snapshot.Data,target,slots);privateEntries+=slots.Length;}
        }
        return true;
    }
    private static void ValidateResource(string vehicle,AmmoCapacityRule rule)
    {
        if(GroundCannonSupplyPolicy.IsShellRule(rule))
        {
            if(!MappedResources.bullets.ContainsKey(rule.Ammo))
                throw new InvalidOperationException($"Shell capacity asset mismatch: {vehicle}/{rule.Ammo}");
            return;
        }
        var prefab=ItemsDatabase.GetPropPrefabCached(rule.Ammo);
        if(rule.Ammo==JapaneseGroundPolicy.Loose65)
        {
            var loose=prefab==null?null:prefab.GetComponent<AmmoItem>();
            if(loose==null||loose.maxStack!=rule.Capacity||loose.caliber_type!="65x50mm_jap")
                throw new InvalidOperationException("Early6.5 loose-ammunition asset mismatch: "+vehicle);
        }
        else if(rule.Ammo=="ammo_20mm_fc_smod39")
        {
            var loose=prefab==null?null:prefab.GetComponent<AmmoItem>();
            if(loose==null||loose.maxStack!=rule.Capacity)
                throw new InvalidOperationException($"Ammo item capacity mismatch: {vehicle}/{rule.Ammo}");
        }
        else
        {
            var magazine=prefab==null?null:prefab.GetComponent<Magazine>();
            if(magazine==null||magazine.capacity!=rule.Capacity)
                throw new InvalidOperationException($"Ammo capacity asset mismatch: {vehicle}/{rule.Ammo}");
        }
    }
    internal static void WarmResources(string root)
    {
        if(!ItemsDatabase.Loaded)return;
        string normalized=GroundWeaponPolicy.Normalize(root);
        var seen=new HashSet<(string,int)>();
        void Warm(AmmoCapacityRule rule)
        {
            if(!seen.Add((rule.Ammo,rule.Capacity)))return;
            try{ValidateResource(root,rule);}
            catch(Exception e){Plugin.Logger.LogWarning("AMMO RESOURCE deferred: "+e.Message);}
        }
        foreach(var rule in AmmoCapacityPolicy.Entries)
        {
            if(GroundWeaponPolicy.Normalize(rule.Vehicle)!=normalized)continue;
            Warm(rule);
        }
        // These dynamic reserve rules are not rows in Entries. Resource
        // capacities do not depend on the runtime barrel/loaded counts.
        if(MappedResources.prefs.ContainsKey(AmmoCapacityPolicy.DtItem)&&AmmoCapacityPolicy.TryDtRule(root,AmmoCapacityPolicy.DtItem,1,out var dt))Warm(dt);
        if(MappedResources.prefs.ContainsKey(Mg34SupplyPolicy.Item)&&Mg34SupplyPolicy.TryRule(root,Mg34SupplyPolicy.Item,1,out var mg))Warm(mg);
        if(MixedAAPolicy.Matches(root)&&AmmoCapacityPolicy.TryGet(root,MixedAAPolicy.Clip,out var aa))Warm(aa);
    }
    internal static void Forget(IntPtr owner)
    {foreach(var key in privateSupplies.Where(p=>p.Value.Owner==owner).Select(p=>p.Key).ToArray())RemovePrivate(key);}
    internal static void Clear(){privateSupplies.Clear();privateEntries=0;}
}
