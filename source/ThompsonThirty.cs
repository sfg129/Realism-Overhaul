using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class ThompsonThirty
{
    // Match the existing M192x twenty-round feed opening, without changing
    // the native moving magazine root or shortening the thirty-round model.
    internal static readonly Vector3 Offset = new(0f, -.004030757f, -.0001f);
    private static readonly Dictionary<IntPtr, (Magazine Magazine, (Transform Transform, Vector3 Original)[] Models)> models = new();
    internal static void Apply(GenericGun? gun, Magazine? magazine = null)
    {
        if (gun == null) return;
        magazine ??= gun.currentMagazine;
        if (magazine == null) return;
        if (!ThompsonMagazines.Family(gun.item_id) || !ThompsonMagazines.Thirty(magazine.item_id))
        { Restore(magazine.Pointer); return; }
        // Asset donors must keep their original M1/M1A1 geometry.
        if (!magazine.gameObject.scene.IsValid()) return;
        if (!models.TryGetValue(magazine.Pointer, out var snapshot))
        {
            var found = magazine.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name is "thompson_mag_30" or "thompson_mag_30_lod")
                .Select(t => (Transform: t, Original: t.localPosition)).ToArray();
            if (found.Length != 2) throw new InvalidOperationException("Thompson30 model/LOD baseline differs");
            snapshot = (magazine, found); models.Add(magazine.Pointer, snapshot);
        }
        foreach (var model in snapshot.Models)
            if (model.Transform != null) model.Transform.localPosition = model.Original + Offset;
    }
    internal static void Restore(IntPtr pointer)
    {
        if (!models.Remove(pointer, out var snapshot)) return;
        foreach (var model in snapshot.Models)
            if (model.Transform != null) model.Transform.localPosition = model.Original;
    }
    internal static MagazineOverrideAnimation? Animation(Magazine magazine, string gun)
    {
        if (!ThompsonMagazines.Thirty(magazine.item_id) || !ThompsonMagazines.Family(gun)) return null;
        var donor = ItemsDatabase.GetItemObject("thompson_eng_mag20")?.TryCast<Magazine>();
        if (donor == null) throw new InvalidOperationException("M192x straight magazine animation donor missing");
        // Copy this gun's original box-mag timing/sounds. Empty overrides keep
        // its own M1928 or M1928A1 arm animation, rather than forcing M1A1.
        var original = donor.GetMagazineOverrideAnimation(gun);
        return new MagazineOverrideAnimation {
            gun_id = gun, swap_mag_time_perc_half = original.swap_mag_time_perc_half,
            swap_mag_time_perc_full = original.swap_mag_time_perc_full,
            override_anim_reload_half = original.override_anim_reload_half,
            override_anim_reload_full = original.override_anim_reload_full,
            reload_half_sound = original.reload_half_sound, reload_full_sound = original.reload_full_sound
        };
    }
}

[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.InstallMagazine))]
internal static class ThompsonThirtyInstall
{
    private static void Postfix(GenericGun __instance, GameObject __0)
    { try { ThompsonThirty.Apply(__instance, __0?.GetComponent<Magazine>()); } catch (Exception e) { State.Error(e); } }
}
[HarmonyPatch(typeof(GenericGun), nameof(GenericGun.PrepareFPSReloadVisuals))]
internal static class ThompsonThirtyFps
{
    private static void Postfix(GenericGun __instance)
    { try { ThompsonThirty.Apply(__instance); } catch (Exception e) { State.Error(e); } }
}
[HarmonyPatch(typeof(Soldier), nameof(Soldier.AttachMagazineToLeftHand))]
[HarmonyPatch(typeof(Soldier), nameof(Soldier.AttachMagazineToRightHand))]
[HarmonyPatch(typeof(Soldier), nameof(Soldier.AttachMagazineToWeapon))]
internal static class ThompsonThirtyHand
{
    private static void Postfix(Soldier __instance)
    { try { ThompsonThirty.Apply(__instance.GetHeldGun(0)); } catch (Exception e) { State.Error(e); } }
}
[HarmonyPatch(typeof(Magazine), nameof(Magazine.GetMagazineOverrideAnimation))]
internal static class ThompsonThirtyAnimation
{
    private static void Postfix(Magazine __instance, string __0, ref MagazineOverrideAnimation __result)
    {
        try { var replacement = ThompsonThirty.Animation(__instance, __0); if (replacement != null) __result = replacement; }
        catch (Exception e) { State.Error(e); }
    }
}
[HarmonyPatch(typeof(ItemObject), nameof(ItemObject.EnablePhysic))]
[HarmonyPatch(typeof(ItemObject), nameof(ItemObject.OnDestroy))]
internal static class ThompsonThirtyLifetime
{
    private static void Prefix(ItemObject __instance) => ThompsonThirty.Restore(__instance.Pointer);
}
