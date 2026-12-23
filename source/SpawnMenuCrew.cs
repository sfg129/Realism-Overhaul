using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// AI can advance the alternating airborne issue while a menu is open.
// Invalidate native cached rows without advancing the counter on a read.
[HarmonyPatch(typeof(RespawnPanel),nameof(RespawnPanel.ComputeSpawnsSignature))]
internal static class MenuRosterSignature
{
    private static void Postfix(ref int __result)
    {
        // Native code inlines the full hash when storing it, so both paths
        // must see the same contribution in ComputeSpawnsSignature.
        __result^=SpawnMenuVariants.Revision;
        if(InfantryMachineGunners.NextA4Skipped)__result^=0x463a9b15;
    }
}

[HarmonyPatch(typeof(RespawnPanel),nameof(RespawnPanel.GetResizedSquad))]
internal static class MenuCrewRoster
{
    internal static bool Eligible(SquadData data)
    {
        if(data==null || data.TryCast<CustomSquad>()!=null || data.loadouts is not {} ids)return false;
        foreach(var id in ids)
            if(!string.IsNullOrEmpty(id) && LoadoutsArchive.loadouts.TryGetValue(id,out var kit)
                && (kit?.loadout_name_id is "loadout_tankcrew" or "loadout_pilot"
                    || kit?.loadout_name_id=="loadout_squadleader" && (id.Contains("tankcrew")||id.Contains("spgcrew"))))return true;
        return false;
    }
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(SpawnManager __1,Vehicle __2,ref SquadData __result)
    {
        if(__1==null||__2==null||__result==null)return;
        try
        {
            if(!SpawnMenuVariants.Active() || !Eligible(__result))return;
            var roster=RearDeckCrew.NativeSquad(__1,__2,__result);
            __result=UsVehicleCrew.Apply(roster,__2,__1.GetFaction());
        }
        catch(Exception e){Compatibility.Error("SpawnMenu","crew roster",e);}
    }
}

// The button's loadout ID belongs to the live crew array. Only translate
// reads of the stock prefab, never the ID stored on the button itself.
[HarmonyPatch(typeof(RespawnPanel.__c__DisplayClass77_0),"_AddLoadoutSelectButton_b__0")]
internal static class MenuSeatScope
{
    internal sealed record View(IntPtr Vehicle,int[] Order,string? LoaderKit);
    [ThreadStatic] internal static View? Current;
    internal static int Original(Vehicle v,int index)
        =>Current is {} c && v!=null && c.Vehicle==v.Pointer && (uint)index<(uint)c.Order.Length?c.Order[index]:index;
    internal static bool Loader(Vehicle v,int index)
        =>Current is {LoaderKit:not null} c && v!=null && c.Vehicle==v.Pointer && index==ShermanLoader.Index;
    private static void Prefix(RespawnPanel.__c__DisplayClass77_0 __instance,GameObject __0,out View? __state)
    {
        __state=Current;Current=null;
        if(__0==null)return;
        try
        {
            if(!Compatibility.HasHook(nameof(MenuCrewRoster)) || !Compatibility.HasHook(nameof(MenuCommander))
                || !Compatibility.HasHook(nameof(MenuSeatVisible)) || !Compatibility.HasHook(nameof(MenuSeatLabel))
                || !Compatibility.HasHook(nameof(MenuSeatIcon)) || !SpawnMenuVariants.Active())return;
            var v=__0.GetComponent<Vehicle>();
            if(v==null || v.gameObject.scene.IsValid() || !MenuCrewRoster.Eligible(__instance.sd))return;
            int[] order=RoofCrewOrder.PreviewOrder(v);
            var ids=__instance.sd.loadouts;
            if(order.Length==0 && ids.Length==5 && ShermanLoader.StockLayout(v))
                order=RoofCrewOrderPolicy.Order(RoofCrewOrderPolicy.Kind.Commander);
            if(order.Length==0 || ids.Length!=order.Length)return;
            int loader=Array.IndexOf(order,ShermanLoader.Index);
            Current=new(v.Pointer,order,loader>=0?ids[loader]:null);
        }
        catch(Exception e){Compatibility.Error("SpawnMenu","seat layout",e);}
    }
    private static void Finalizer(View? __state)=>Current=__state;
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetCommanderSeatID))]
internal static class MenuCommander
{
    private static void Postfix(Vehicle __instance,ref int __result)
    {
        if(MenuSeatScope.Current is not {} c || c.Vehicle!=__instance.Pointer)return;
        int index=Array.IndexOf(c.Order,__result);
        if(index>=0)__result=index;
    }
}
[HarmonyPatch(typeof(RespawnPanel),nameof(RespawnPanel.ShouldShowVehicleSeatRole))]
internal static class MenuSeatVisible
{
    private static bool Prefix(Vehicle __0,ref int __1,ref bool __result)
    {
        __1=MenuSeatScope.Original(__0,__1);
        if(!MenuSeatScope.Loader(__0,__1))return true;
        __result=true;return false;
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetSeatRoleLocalizationKey))]
internal static class MenuSeatLabel
{
    private static bool Prefix(Vehicle __instance,ref int __0,ref string __result)
    {
        __0=MenuSeatScope.Original(__instance,__0);
        if(!MenuSeatScope.Loader(__instance,__0))return true;
        __result=ShermanLoader.RoleKey();return false;
    }
}
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.GetSpawnOnVehicleSeatIcon))]
internal static class MenuSeatIcon
{
    private static bool Prefix(ref int __0,Vehicle __1,ref Sprite __result)
    {
        __0=MenuSeatScope.Original(__1,__0);
        if(!MenuSeatScope.Loader(__1,__0))return true;
        // Virtual seat 4 does not exist on the prefab. Use its actual kit icon.
        try
        {
            if(LoadoutsArchive.loadouts.TryGetValue(MenuSeatScope.Current!.LoaderKit!,out var kit) && kit!=null)
                __result=kit.GetIcon();
        }
        catch(Exception e){Compatibility.Error("SpawnMenu","loader icon",e);}
        return false;
    }
}
