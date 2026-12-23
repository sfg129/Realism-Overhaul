using HarmonyLib;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class BoforsSupply
{
    internal const string Item="Bofors_mag25",Weapon="TWD_Bofors_mag25";
    internal const int Capacity=8;
    internal const float Reload=.5f;
    private static readonly Dictionary<IntPtr,(TurretWeapon Weapon,TurretWeaponData Original,TurretWeaponData Copy,IntPtr Owner)> copies=new();
    internal static int Convert(int count,int oldCapacity=25)=>count<=0?0:Math.Clamp((int)(((long)count*Capacity+Math.Max(1,oldCapacity)-1)/Math.Max(1,oldCapacity)),0,Capacity);
    internal static int SpareMagazines(string unit)=>GroundWeaponPolicy.Normalize(unit)=="BOFORS40MM"?80:20;
    internal static bool Matches(string unit)=>GroundWeaponPolicy.Normalize(unit) is "BOFORS40MM" or "CRUSADERMK1AA" or "NIMROD";
    internal static void ApplyMagazine(ItemObject? item)
    {
        if(item==null||item.item_id!=Item)return;var mag=item.TryCast<Magazine>();if(mag==null)return;
        int old=mag.capacity;
        if(old!=Capacity) {
            // Loaded prefab runtime ProtectedInt fields may not have run Awake.
            // Real instances enter with capacity8 through the Awake prefix.
            int count=Capacity;
            mag.capacity=Capacity;mag.mag_capacity=new ProtectedInt(Capacity);mag.currentAmmo=new ProtectedInt(count);
        } else {
            if(mag.mag_capacity.Value!=Capacity)mag.mag_capacity=new ProtectedInt(Capacity);
            if(mag.currentAmmo.Value>Capacity)mag.currentAmmo=new ProtectedInt(Capacity);
        }
    }
    internal static void Prepare(TurretWeapon weapon,string unit,Vehicle? owner)
    {
        if(weapon.data?.name!=Weapon||!Matches(unit)||!ItemsDatabase.Loaded)return;
        var source=weapon.ammos;if(source==null||source.Length==0)source=weapon.data.ammos;
        if(source==null||source.Length!=1||source[0].bullet_id!=Item)throw new InvalidOperationException("Bofors original supply differs");
        bool first=!copies.TryGetValue(weapon.Pointer,out var row);if(first&&owner==null)return;
        int target=GroundWeaponPolicy.Normalize(unit)=="CRUSADERMK1AA"
            ? Math.Max(0, SpareMagazines(unit)*Capacity - Math.Max(0, (int)weapon.loadedAmmoCount))
            : SpareMagazines(unit)*Capacity+(weapon.loadedAmmoCount<=0?Capacity:0);
        if(!first&&weapon.data.Pointer==row.Copy.Pointer&&source[0].start_ammo_count==target)
        {weapon.maxAmmoCount=Capacity;weapon.reloadTime=Reload;weapon.dispersionAngle=.2f;return;}
        var prefab=ItemsDatabase.GetPropPrefabCached(Item);if(prefab==null)throw new InvalidOperationException("Bofors magazine asset unavailable");
        ApplyMagazine(prefab.GetComponent<Magazine>());
        if(first) {
            bool legacy=weapon.maxAmmoCount>Capacity||weapon.loadedAmmoCount>Capacity;
            if(legacy) {
                weapon.loadedAmmoCount=checked((short)Convert(weapon.loadedAmmoCount));
                if(owner?.GetInventory()?.inventory is Inventory inv)
                    foreach(var item in inv.items.ToArray())
                        if(item.item_id==Item&&item.TryCast<VirtualMagazineItem>() is VirtualMagazineItem mag)mag.SetAmmoCount(Convert(mag.GetAmmoCount()));
            }
            var data=UnityEngine.Object.Instantiate(weapon.data);data.name=weapon.data.name;data.dispersionAngle=.2f;
            row=(weapon,weapon.data,data,owner!.Pointer);copies.Add(weapon.Pointer,row);
        }
        var old=source[0];
        if(weapon.data.Pointer!=row.Copy.Pointer||old.start_ammo_count!=target) {
            row.Copy.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(new[]{new TurretWeaponBullet{
                bullet_id=old.bullet_id,start_ammo_count=target,totalStoredAmmo=old.totalStoredAmmo,usedBulletData_cache=old.usedBulletData_cache }});
            row.Copy.reloadTime=Reload;weapon.data=row.Copy;weapon.ammos=row.Copy.ammos;
        }
        weapon.maxAmmoCount=Capacity;weapon.reloadTime=Reload;weapon.dispersionAngle=.2f;
        if(first&&owner?.GetInventory()?.inventory is Inventory inventory)weapon.RefresStoredAmmoCount(inventory);
    }
    internal static void Forget(IntPtr owner)
    {foreach(var key in copies.Where(p=>p.Value.Owner==owner).Select(p=>p.Key).ToArray())Remove(key);}
    private static void Remove(IntPtr key)
    {if(!copies.Remove(key,out var row))return;if(row.Weapon!=null){row.Weapon.data=row.Original;row.Weapon.ammos=row.Original.ammos;}if(row.Copy!=null)UnityEngine.Object.Destroy(row.Copy);}
    internal static void Clear(){foreach(var key in copies.Keys.ToArray())Remove(key);}
}
[HarmonyPatch]
internal static class BoforsMagazineAwake
{
    private static System.Reflection.MethodBase TargetMethod()=>AccessTools.DeclaredMethod(typeof(Magazine),nameof(Magazine.Awake));
    private static void Prefix(Magazine __instance){if(__instance.item_id==BoforsSupply.Item)__instance.capacity=BoforsSupply.Capacity;}
    private static void Postfix(Magazine __instance)=>BoforsSupply.ApplyMagazine(__instance);
}
[HarmonyPatch(typeof(ItemsDatabase),nameof(ItemsDatabase.GetPropPrefabCached))]
internal static class BoforsMagazinePrefab
{
    private static void Postfix(string __0,GameObject __result){if(__0==BoforsSupply.Item&&__result!=null)BoforsSupply.ApplyMagazine(__result.GetComponent<Magazine>());}
}
[HarmonyPatch(typeof(ItemsDatabase),nameof(ItemsDatabase.GetItemObject))]
internal static class BoforsMagazineItem
{
    private static void Postfix(ItemObject __result)=>BoforsSupply.ApplyMagazine(__result);
}
[HarmonyPatch(typeof(VirtualItem),nameof(VirtualItem.GetItemPrefab))]
internal static class BoforsMagazineVirtual
{
    private static void Postfix(VirtualItem __instance,ItemObject __result)
    {
        if(__instance.item_id!=BoforsSupply.Item)return;
        BoforsSupply.ApplyMagazine(__result);
        if(__instance.item_id==BoforsSupply.Item&&__instance.TryCast<VirtualMagazineItem>() is VirtualMagazineItem mag&&mag.GetAmmoCount()>BoforsSupply.Capacity)
            mag.SetAmmoCount(BoforsSupply.Convert(mag.GetAmmoCount()));
    }
}
[HarmonyPatch(typeof(VirtualMagazineItem),nameof(VirtualMagazineItem.GetMaxAmmoStackCount))]
internal static class BoforsMagazineCapacity
{
    private static bool Prefix(VirtualMagazineItem __instance,ref int __result)
    {if(__instance.item_id!=BoforsSupply.Item)return true;__result=BoforsSupply.Capacity;return false;}
}
