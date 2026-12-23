using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace ERRFO;

// Per-instance array order only. Keep each slot's projectile, counts and cache
// together; preserve the identity of a round which was already loaded.
internal static class GroundAmmoOrder
{
    private sealed record Entry(TurretWeapon Weapon,TurretWeaponData Original,TurretWeaponData Copy,IntPtr Owner);
    private static readonly Dictionary<IntPtr,Entry> entries=new();
    internal static int Rank(int type)=>type is 1 or 5 or 9?0:type is 0 or 2 or 3?1:2;
    internal static int[] Order(int[] types)=>Enumerable.Range(0,types.Length).OrderBy(i=>Rank(types[i])).ToArray();
    internal static void Prepare(TurretWeapon weapon,Vehicle vehicle)
    {
        if(entries.ContainsKey(weapon.Pointer)||weapon.data==null)return;
        var original=weapon.data;var data=original.ammos;var runtime=weapon.ammos;
        if(data==null||runtime==null||data.Length<2||data.Length>16||runtime.Length!=data.Length)return;
        // Both Flak 88 prefabs keep the native order, including the timed shell last.
        if(NativeNameReads.Name(original)=="TWD_88mm_AA")return;
        var types=new int[data.Length];
        for(int i=0;i<data.Length;i++)
        {
            if(data[i]==null||runtime[i]==null||data[i].bullet_id!=runtime[i].bullet_id)return;
            if(!MappedResources.bullets.TryGetValue(data[i].bullet_id,out var bullet)||bullet.caliber<20)return;
            types[i]=FinalAmmoTables.Find(bullet,out var rule)?rule.Type:(int)bullet.shellType;
        }
        var order=Order(types);bool changed=false;for(int i=0;i<order.Length;i++)changed|=order[i]!=i;
        if(!changed)return;
        var copy=UnityEngine.Object.Instantiate(original);copy.name=original.name;
        var previous=runtime;short loaded=weapon.loadedAmmo_id;
        try
        {
            copy.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(order.Select(i=>data[i]).ToArray());
            weapon.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(order.Select(i=>runtime[i]).ToArray());
            weapon.data=copy;
            if(loaded>=0&&loaded<order.Length)weapon.loadedAmmo_id=checked((short)Array.IndexOf(order,(int)loaded));
            entries.Add(weapon.Pointer,new(weapon,original,copy,vehicle.Pointer));
        }
        catch{weapon.data=original;weapon.ammos=previous;weapon.loadedAmmo_id=loaded;UnityEngine.Object.Destroy(copy);throw;}
    }
    internal static void Forget(IntPtr owner)
    {
        foreach(var key in entries.Where(p=>p.Value.Owner==owner).Select(p=>p.Key).ToArray())
        {var entry=entries[key];if(entry.Weapon!=null&&entry.Weapon.data?.Pointer==entry.Copy.Pointer)entry.Weapon.data=entry.Original;UnityEngine.Object.Destroy(entry.Copy);entries.Remove(key);}
    }
    internal static void Clear(){foreach(var owner in entries.Values.Select(e=>e.Owner).Distinct().ToArray())Forget(owner);}
}
