using HarmonyLib;
using System.Reflection;
using IdList = Il2CppSystem.Collections.Generic.List<string>;

namespace ERRFO;

// The database points at a ZB mesh. Native compatibility discovery and the
// magazine wheel can load it directly, bypassing the item factory hooks.
internal static class Type97Isolation
{
    internal const string Socket = "type97_mg";
    private const string Id = JapaneseGroundPolicy.Type97Magazine;
    private static Harmony? hooks;
    internal static bool Ready { get; private set; }
    private static PropertyInfo owner=null!, callback=null!, prefabState=null!;
    private static PropertyInfo candidate=null!, result=null!, checkState=null!;
    private static bool OurItem(string? id) => id == Id && RearSupplyItems.OwnsType97Id();
    internal static bool Reject(string? gun,string? id) => id==Id && gun is "zb26" or "zb30";
    internal static void Initialize()
    {
        var checker=typeof(WeaponSocketCompatibilityChecker);
        var h=hooks=new Harmony(Plugin.Id+".type97");
        void Install(Type type,string method,string handler,Type[]? args=null,bool after=false)
        {
            var m=AccessTools.Method(type,method,args)??throw new MissingMethodException(type.Name,method);
            var hook=new HarmonyMethod(typeof(Type97Isolation),handler);
            h.Patch(m,prefix:after?null:hook,postfix:after?hook:null);
        }
        // Resolve by role rather than version-specific iterator suffix.
        static Type Iterator(Type t,string name,string field) =>
            t.GetNestedTypes(BindingFlags.NonPublic|BindingFlags.Public).Single(x=>
              x.Name.Contains(name+"_d__",StringComparison.Ordinal) && x.GetProperty(field)!=null &&
              x.GetMethod("MoveNext")?.ReturnType==typeof(bool));
        static PropertyInfo Property<T>(Type t,string name) =>
            t.GetProperty(name) is {} p && p.PropertyType==typeof(T) ? p : throw new MissingMemberException(t.Name,name);
        try
        {
            var prefab=Iterator(typeof(VirtualItem),"GetItemPrefabAsync","callback");
            owner=Property<VirtualItem>(prefab,"__4__this");
            callback=Property<Il2CppSystem.Action<ItemObject>>(prefab,"callback");
            prefabState=Property<int>(prefab,"__1__state");
            var check=Iterator(checker,"CheckWeaponSupportsMagOrAmmoAsync","weapMagazineSocket");
            candidate=Property<string>(check,"ammosToCkeck_id");
            result=Property<Il2CppSystem.Action<bool>>(check,"retVal");
            checkState=Property<int>(check,"__1__state");
            Install(checker,"RegisterCompatibleSocket",nameof(Register));
            Install(checker,"GetCompatibeMagazineIdsForSocket",nameof(Filter),after:true);
            Install(checker,"CheckWeaponSupportsMagOrAmmo",nameof(CheckId),new[]{typeof(string),typeof(string),typeof(string),typeof(string)});
            Install(checker,"CheckWeaponSupportsMagOrAmmo",nameof(CheckWeapon),new[]{typeof(GenericGun),typeof(string)});
            Install(check,"MoveNext",nameof(CheckAsync));
            Install(prefab,"MoveNext",nameof(PrefabAsync));
            Install(typeof(GenericGun),"AcquireBestMagazineOrAmmosFromInventory",nameof(Selection),after:true);
            Install(typeof(GenericGun),"ReplaceWithMagazineOrAmmo",nameof(Replace));
            Install(typeof(InventoryManager),"InstallMagazineFromInventory",nameof(InventoryInstall));
            Ready=true;
        }
        catch { Clear();throw; }
    }
    internal static void Clear(){Ready=false;hooks?.UnpatchSelf();hooks=null;}
    private static bool Register(string __0,string __1) => !OurItem(__0) || __1==Socket;
    private static void Filter(string __0,ref IdList __result)
    {
        if(__0!="zb26" || __result==null || !__result.Contains(Id) || !OurItem(Id))return;
        var copy=new IdList();
        foreach(string id in __result)if(id!=Id)copy.Add(id);
        __result=copy;
    }
    private static bool CheckId(string __3,ref bool __result)
    {
        if(!OurItem(__3))return true;
        __result=false;return false;
    }
    private static bool CheckWeapon(string __1,ref bool __result)=>CheckId(__1,ref __result);
    private static bool CheckAsync(object __instance,ref bool __result)
    {
        if(!OurItem(candidate.GetValue(__instance) as string))return true;
        if(checkState.GetValue(__instance) is not 0)return true;
        checkState.SetValue(__instance,-1);
        __result=false;
        (result.GetValue(__instance) as Il2CppSystem.Action<bool>)?.Invoke(false);
        return false;
    }
    private static bool PrefabAsync(object __instance,ref bool __result)
    {
        var item=owner.GetValue(__instance) as VirtualItem;
        if(!OurItem(item?.item_id) || prefabState.GetValue(__instance) is not 0)return true;
        prefabState.SetValue(__instance,-1);
        __result=false;
        var mag=RearSupplyItems.Type97Prefab();
        (callback.GetValue(__instance) as Il2CppSystem.Action<ItemObject>)?.Invoke(mag!);
        return false;
    }
    private static void Selection(GenericGun __instance,ref VirtualItem __result)
    {
        if(Reject(__instance.item_id,__result?.item_id) && OurItem(Id)) __result=null!;
    }
    private static bool Replace(GenericGun __instance,VirtualItem __1) =>
        !Reject(__instance.item_id,__1?.item_id) || !OurItem(Id);
    private static bool InventoryInstall(VirtualMagazineGunWeapon __0,VirtualMagazineItem __1) =>
        !Reject(__0?.item_id,__1?.item_id) || !OurItem(Id);
}
