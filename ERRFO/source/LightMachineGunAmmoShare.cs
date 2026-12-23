using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using InteractionList = Il2CppSystem.Collections.Generic.List<Interaction>;

namespace ERRFO;

internal static class LightMachineGunAmmoShare
{
    private const string Action = nameof(Creature.BorrowAmmos);
    private static Il2CppSystem.Reflection.MethodInfo? borrowMethod;

    internal static void Initialize()
    {
        if (!Compatibility.HasHook(nameof(LightMachineGunAmmoPrompt))
            || !Compatibility.HasHook(nameof(LightMachineGunAmmoTransfer)))
            throw new MissingMethodException("Light machine gun ammo request and transfer hooks");
        borrowMethod = Il2CppType.Of<Creature>().GetMethod(Action)
            ?? throw new MissingMethodException(nameof(Creature), Action);
    }

    internal static void Clear() => borrowMethod = null;

    // These magazines and pans have dedicated sockets. Belt feeds, loose
    // rounds and chargers stay with the game's ordinary resupply behavior.
    private static (string Socket, string Magazine) Feed(string weapon) => weapon switch
    {
        "bar" or "bar_1918" or "bar_converted" => ("bar", "bar_mag20"),
        "bren" or "bren_mk2" => ("bren", "bren_mag30"),
        "fm_24_29" => ("fm_24_29", "fm_24_29_mag25"),
        "johnson_lmg" => ("JLMG", "johnson_lmg_mag25"),
        "dp28" => ("dp28", "dp28_mag49"),
        "dt" => ("dt", "dt_mag63"),
        "type92_lmg" => ("lewis_gun", "lewis_gun_mag47"),
        "type96" => ("type96", "type96_mag30"),
        "type99" => ("type99", "type99_mag30"),
        "zb26" or "zb30" => ("zb26", "zb26_mag20"),
        "fn_mod30" => ("fn_mod30", "fn_mod30_mag20"),
        "mg30_31m" => ("MG30_31M", "mg30_31m_mag25"),
        "mg30_43m" => ("MG30_43M", "mg30_43m_mag30"),
        "madsen24h" => ("madsen24h", "madsen24h_mag32"),
        "fg42" or "fg42_ew" => ("FG42", "fg42_mag20"),
        _ => default
    };

    private static string? MagazineFor(GenericGun? gun)
    {
        if (gun == null) return null;
        var feed = Feed(gun.item_id);
        return feed.Magazine != null && gun.magazineSocket == feed.Socket && gun.UseMagazines() ? feed.Magazine : null;
    }

    private static (string? Active, string? Other) CompatibleMagazines(Soldier player)
    {
        string? active = MagazineFor(player.inventoryItemInHands?.TryCast<GenericGun>());
        string? primary = MagazineFor(player.GetHeldGun(0));
        string? secondary = MagazineFor(player.GetHeldGun(1));
        return active == secondary && active != null ? (active, primary) : (active ?? primary, secondary);
    }

    private static bool NearbyTeammate(Soldier giver, Soldier player, InventoryManager source, InventoryManager target)
        => giver.Pointer != player.Pointer && giver.IsAlive && player.IsAlive
            && !giver.HasSurrended() && !player.HasSurrended()
            && ResourcesManager.IsSameFaction(player.faction, giver.faction) && target.IsInventoryNear(source);

    private static bool HasLocalStock(InventoryManager source) => MatchData.data?.isMultiplayer != true || source.IsLocalInventory();

    private static VirtualMagazineItem? FindMagazine(InventoryManager source, InventoryManager target, string? active, string? spare)
    {
        var items = source.inventory?.items;
        if (items == null || target.inventory?.items == null) return null;
        VirtualMagazineItem? best = null;
        int bestCount = 0;
        bool bestForActive = false;
        foreach (var item in items)
        {
            if (item == null) continue;
            string id = item.item_id;
            bool forActive = id == active;
            if (string.IsNullOrEmpty(id) || (!forActive && id != spare) || item.TryCast<VirtualMagazineItem>() is not { } magazine
                || item.IsWearedItem()) continue;
            int count = magazine.GetAmmoCount();
            if (count <= 0 || best != null && (bestForActive && !forActive || bestForActive == forActive && count <= bestCount)
                || !target.HasSpaceFor(magazine)) continue;
            best = magazine;
            bestCount = count;
            bestForActive = forActive;
        }
        return best;
    }

    internal static void UpdatePrompt(BodyPart part, InventoryManager target, ref InteractionList? actions)
    {
        if (borrowMethod == null || target == null
            || PlayerController.currentController?.ControlledCharacter is not { } player
            || player.inventory?.Pointer != target.Pointer || part.unit?.TryCast<Soldier>() is not { } giver
            || giver.inventory is not { } source || !NearbyTeammate(giver, player, source, target)) return;

        var (active, other) = CompatibleMagazines(player);
        if (active == null && other == null) return;
        if (!HasLocalStock(source)) return;
        var magazine = FindMagazine(source, target, active, other);

        int index = -1;
        if (actions != null)
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (action?.method?.Name != Action) continue;
                index = i;
                break;
            }
        if (magazine == null)
        {
            if (index >= 0) actions!.RemoveAt(index);
            return;
        }
        if (index >= 0) return;

        actions ??= new InteractionList();
        var parameters = new Il2CppReferenceArray<Il2CppSystem.Object>(new Il2CppSystem.Object[] { player });
        actions.Add(new Interaction(borrowMethod, giver, parameters, Language.GetText("refill"),
            magazine.GetItemPrefab()?.icon));
    }

    // Returns true only when the LMG path owns the interaction. A stale
    // prompt must never fall through to the native ammo-creation routine.
    internal static bool Handle(Creature unit, Soldier player)
    {
        if (borrowMethod == null || unit == null || player == null
            || PlayerController.currentController?.ControlledCharacter?.Pointer != player.Pointer) return false;
        var (active, other) = CompatibleMagazines(player);
        if (active == null && other == null) return false;
        if (unit.TryCast<Soldier>() is not { } giver || giver.inventory is not { } source
            || player.inventory is not { } target || !NearbyTeammate(giver, player, source, target)) return true;
        // Native synchronization sends an entire inventory snapshot for
        // remote soldiers. Avoid racing the peer that owns the live stock.
        if (!HasLocalStock(source)) return false;

        var magazine = FindMagazine(source, target, active, other);
        if (magazine == null || target.Contains(magazine)) return true;
        var from = source.inventory;
        var to = target.inventory;
        if (!from.RemoveVirtualItem(magazine)) return true;
        bool moved = false;
        try { moved = to.AddVirtualItem(magazine); }
        finally { if (!moved && !target.Contains(magazine)) from.AddVirtualItem(magazine); }
        if (moved)
        {
            try { source.OnItemRemoved(magazine); }
            finally
            {
                source.OnNetInventoryEdited();
                target.OnNetInventoryEdited();
            }
        }
        return true;
    }
}

[HarmonyPatch(typeof(BodyPart), nameof(BodyPart.GetInteractions))]
internal static class LightMachineGunAmmoPrompt
{
    private static void Postfix(BodyPart __instance, InventoryManager __0, ref InteractionList? __result)
    {
        try { LightMachineGunAmmoShare.UpdatePrompt(__instance, __0, ref __result); }
        catch (Exception e) { Compatibility.Error("LightMachineGunAmmoShare", "prompt", e); }
    }
}

[HarmonyPatch(typeof(Creature), nameof(Creature.BorrowAmmos))]
internal static class LightMachineGunAmmoTransfer
{
    private static bool Prefix(Creature __instance, Soldier __0)
    {
        try { return !LightMachineGunAmmoShare.Handle(__instance, __0); }
        catch (Exception e)
        {
            Compatibility.Error("LightMachineGunAmmoShare", "transfer", e);
            return false;
        }
    }
}
