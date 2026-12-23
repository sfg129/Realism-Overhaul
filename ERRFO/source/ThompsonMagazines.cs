using HarmonyLib;
using System.Reflection;

namespace ERRFO;

internal static class ThompsonMagazines
{
    internal static readonly string[] Guns = { "thompson_usa", "thompson_m1", "thompson_eng", "thompson_eng_a1", "thompson_eng_a1_ew", "thompson_1921", "thompson_1928_a1", "thompson_1928_a1_ew" };
    internal static bool Socket(string s) => s is "Thompson" or "thompson1928";
    internal static bool Twenty(string id) => id is "thompson_mag20" or "thompson_eng_mag20";
    internal static bool Thirty(string id) => id == "thompson_mag30";
    internal static bool Family(string id) => id is "thompson_eng" or "thompson_eng_a1" or "thompson_eng_a1_ew"
        or "thompson_1921" or "thompson_1928_a1" or "thompson_1928_a1_ew";
    internal static bool Supported(string socket, string magazine) => Socket(socket)
        && (Twenty(magazine) || Thirty(magazine) && socket == "thompson1928");
    internal static string MagazineSocket(string id) => id is "thompson_mag20" or "thompson_mag30" ? "Thompson" : "thompson1928";
    internal static VirtualMagazineItem? Best(InventoryManager inventory, string socket, bool empty, VirtualMagazineItem? best)
    {
        if (!Socket(socket) || inventory.inventory == null) return best;
        foreach (var item in inventory.inventory.items)
        {
            if (!Supported(socket, item.item_id)) continue;
            var mag = item.TryCast<VirtualMagazineItem>();
            if (mag == null || (!empty && mag.GetAmmoCount() <= 0)) continue;
            if (best == null || mag.GetAmmoCount() > best.GetAmmoCount()) best = mag;
        }
        return best;
    }
}

[HarmonyPatch(typeof(WeaponSocketCompatibilityChecker), nameof(WeaponSocketCompatibilityChecker.GetCompatibeMagazineIdsForSocket))]
internal static class ThompsonSocketPatch
{
    private static void Postfix(string __0, ref Il2CppSystem.Collections.Generic.List<string> __result)
    {
        if (!ThompsonMagazines.Socket(__0)) return;
        var copy = new Il2CppSystem.Collections.Generic.List<string>();
        if (__result != null) foreach (string id in __result) copy.Add(id);
        foreach (string id in new[] { "thompson_mag20", "thompson_eng_mag20" }) if (!copy.Contains(id)) copy.Add(id);
        if (__0 == "thompson1928" && !copy.Contains("thompson_mag30")) copy.Add("thompson_mag30");
        __result = copy;
    }
}
[HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.FindBestMagazine))]
internal static class ThompsonBestPatch
{
    private static void Postfix(InventoryManager __instance, string __0, bool __1, ref VirtualMagazineItem __result)
        => __result = ThompsonMagazines.Best(__instance, __0, __1, __result)!;
}
[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.AcquireBestMagazineOrAmmosFromInventory))]
internal static class ThompsonAcquirePatch
{
    private static void Prefix(GenericGun __instance, VirtualItem __1, out string? __state)
    {
        __state = null;
        if (__1 == null || !ThompsonMagazines.Supported(__instance.magazineSocket, __1.item_id)) return;
        __state = __instance.magazineSocket;
        __instance.magazineSocket = ThompsonMagazines.MagazineSocket(__1.item_id);
    }
    private static void Finalizer(GenericGun __instance, string? __state)
    { if (__state != null) __instance.magazineSocket = __state; }
}
[HarmonyPatch(typeof(VirtualMagazineItem), nameof(VirtualMagazineItem.GetInventoryInteractions))]
internal static class ThompsonMenuPatch
{
    // Native menu construction compares prefab sockets directly. Restrict the
    // synchronous substitution to a clicked compatible box magazine; restore before
    // any interaction executes, including on exceptions. Drums stay M1928-only.
    private static void Prefix(VirtualMagazineItem __instance, out System.Collections.Generic.List<(GenericGun Gun, string Socket)> __state)
    {
        __state = new();
        if (!ThompsonMagazines.Twenty(__instance.item_id) && !ThompsonMagazines.Thirty(__instance.item_id)) return;
        foreach (string id in ThompsonMagazines.Guns)
        {
            if (ThompsonMagazines.Thirty(__instance.item_id) && !ThompsonMagazines.Family(id)) continue;
            var gun = ItemsDatabase.GetItemObject(id)?.TryCast<GenericGun>();
            if (gun == null || !ThompsonMagazines.Socket(gun.magazineSocket)) continue;
            __state.Add((gun, gun.magazineSocket));
            gun.magazineSocket = ThompsonMagazines.MagazineSocket(__instance.item_id);
        }
    }
    private static void Finalizer(System.Collections.Generic.List<(GenericGun Gun, string Socket)> __state)
    { if (__state != null) foreach (var entry in __state) entry.Gun.magazineSocket = entry.Socket; }
}

[HarmonyPatch]
internal static class ThompsonRadialMenuPatch
{
    // Long-R checks the loaded magazine socket directly inside MoveNext,
    // after an asynchronous prefab load. Patch each resume, never the entire
    // enumerator lifetime: its saved item identifies exactly which magazine
    // native code is about to compare with the held gun.
    private static Type? Iterator;
    private static PropertyInfo Owner=null!,Candidate=null!;
    private static bool Prepare()
    {
        var types=typeof(PlayerController).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic).Where(t=>t.Name.Contains("OpenMagazineSelectionMenu",StringComparison.Ordinal)&&t.GetMethod("MoveNext")?.ReturnType==typeof(bool)).ToArray();
        if(types.Length==1)
        {
            Iterator=types[0];var owners=Iterator.GetProperties().Where(p=>p.PropertyType==typeof(PlayerController)).ToArray();
            var candidates=Iterator.GetProperties().Where(p=>p.Name.Contains("v_item",StringComparison.Ordinal)&&typeof(VirtualItem).IsAssignableFrom(p.PropertyType)).ToArray();
            if(owners.Length==1&&candidates.Length==1){Owner=owners[0];Candidate=candidates[0];return true;}
        }
        Compatibility.Report("ThompsonLongR","selection-coroutine","CHANGED_BLOCKED","unique iterator/owner/candidate contract unavailable; other Thompson compatibility retained");return false;
    }
    private static MethodBase TargetMethod()=>Iterator!.GetMethod("MoveNext")!;
    internal sealed record SocketState(GenericGun Gun, string Original);
    internal static SocketState? Enter(GenericGun? gun, VirtualItem? candidate)
    {
        if (gun == null || candidate == null || !ThompsonMagazines.Supported(gun.magazineSocket, candidate.item_id)) return null;
        var state = new SocketState(gun, gun.magazineSocket);
        gun.magazineSocket = ThompsonMagazines.MagazineSocket(candidate.item_id);
        return state;
    }
    private static void Prefix(object __instance, out SocketState? __state)
    {
        __state = null;
        var candidate = Candidate.GetValue(__instance) as VirtualItem;
        if (candidate == null || !ThompsonMagazines.Twenty(candidate.item_id) && !ThompsonMagazines.Thirty(candidate.item_id)) return;
        var owner = Owner.GetValue(__instance) as PlayerController;
        __state = Enter(owner?.ControlledCharacter?.GetHeldGun(0), candidate);
    }
    private static void Finalizer(SocketState? __state)
    { if (__state != null) __state.Gun.magazineSocket = __state.Original; }
}
