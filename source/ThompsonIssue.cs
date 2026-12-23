using HarmonyLib;
using System.Reflection;

namespace ERRFO;

[HarmonyPatch]
internal static class ThompsonIssue
{
    private static Type? Iterator;
    private static PropertyInfo Gun=null!,Specified=null!,Holder=null!,Items=null!,Owner=null!;
    private static bool Prepare()
    {
        var types=typeof(Soldier).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic).Where(t=>t.Name.Contains("RefillAmmoForWearedWeaponAsync",StringComparison.Ordinal)&&t.GetMethod("MoveNext")?.ReturnType==typeof(bool)).ToArray();
        if(types.Length==1)
        {
            Iterator=types[0];Gun=Iterator.GetProperty("gg")!;Specified=Iterator.GetProperty("specified_ammo_id")!;
            var owners=Iterator.GetProperties().Where(p=>p.PropertyType==typeof(Soldier)).ToArray();
            var holders=Iterator.GetProperties().Select(p=>(Holder:p,Items:p.PropertyType.GetProperty("item_id"))).Where(p=>p.Items?.PropertyType==typeof(Il2CppSystem.Collections.Generic.List<string>)).ToArray();
            if(Gun?.PropertyType==typeof(GenericGun)&&Specified?.PropertyType==typeof(string)&&holders.Length==1&&owners.Length==1)
            {Holder=holders[0].Holder;Items=holders[0].Items!;Owner=owners[0];return true;}
        }
        Compatibility.Report("ThompsonIssue","supply-coroutine","CHANGED_BLOCKED","expected unique iterator, GenericGun gg, string specified_ammo_id, Soldier owner and item-list holder; native random supply retained");return false;
    }
    private static MethodBase TargetMethod()=>Iterator!.GetMethod("MoveNext")!;
    internal static Il2CppSystem.Collections.Generic.List<string> Filter(string gun, string? specified,
        Il2CppSystem.Collections.Generic.List<string> original, bool allowThirty=false)
    {
        if (!ThompsonMagazines.Family(gun) || specified != null || allowThirty || !original.Contains("thompson_mag30")) return original;
        // This list is private to this supply request. Never remove an item
        // from the global socket list used by reload/inventory/long-R menus.
        var copy = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (string id in original) if (id != "thompson_mag30") copy.Add(id);
        return copy;
    }
    private static void Prefix(object __instance)
    {
        try
        {
        var gun = Gun.GetValue(__instance) as GenericGun;
        if (gun == null || !ThompsonMagazines.Family(gun.item_id) || Specified.GetValue(__instance) != null) return;
        var holder = Holder.GetValue(__instance);
        if (holder == null || Items.GetValue(holder) is not Il2CppSystem.Collections.Generic.List<string> list) return;
        if (!list.Contains("thompson_mag30")) return;
        var soldier = Owner.GetValue(__instance) as Soldier;
        var battle = MatchData.data?.loadedBattle?.GetBattleData();
        bool allow = soldier != null && ThompsonSupplyPolicy.AllowThirty(soldier.faction, battle?.year ?? 0,
            soldier.uniform_ref?.item_id);
        var filtered = Filter(gun.item_id, null, list, allow);
        if (!ReferenceEquals(filtered, list)) Items.SetValue(holder, filtered);
        }
        catch(Exception e){Compatibility.Error("ThompsonIssue","supply-coroutine",e);}

    }
}
