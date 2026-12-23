using HarmonyLib;
using Corvostudio.Weapons;
using UnityEngine;

namespace ERRFO;

// The hull impulse has its own strength, independent of camera and aim kick.
[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.GiveBackForceRecoil), new[] { typeof(TurretWeapon), typeof(float) })]
internal static class GroundBodyRecoil
{
    private const float M1A2HullStrength = .4f;
    private const float NativeHullScale = .75f;

    private static bool Prefix(TurretGun __instance, TurretWeapon __0, ref float __1)
    {
        try
        {
            if (__0 == null) return true;
            string? weapon = __0.data?.name;
            if (weapon is not (MixedAAPolicy.Weapon or "TWD_37mm_m5" or "TWD_75mm_m2" or "TWD_75mm_m3")) return true;
            var owner = __instance.rootVehicle ?? __instance.GetRootVehicle();
            if (owner == null) return true;
            // Successful projectile emission applies the independent impulse even
            // when native Shoot bypasses every recoil call at intensity zero.
            if (weapon == MixedAAPolicy.Weapon) return false;
            string unit = GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(owner.name_id) ? owner.gameObject.name : owner.name_id);
            __1 *= LeeRecoilPolicy.Scale(unit, weapon);
        }
        catch (Exception e) { Compatibility.Error("GroundBodyRecoil", "shot", e); }
        return true;
    }

    internal static void ProjectileFired()
    {
        var shot=GroundCombatAccuracy.Current;var gun=shot.Gun;
        if(gun==null)return; // Includes multiplayer FX replay, which owns no physical shot.
        var weapon=shot.Weapon??gun.selectedWeapon;
        if(weapon==null||!GroundAaRecoil.SuppressCamera(weapon))return;
        try
        {
            var owner=gun.rootVehicle??gun.GetRootVehicle();
            if(owner!=null)ApplyM1A2(owner,weapon);
        }
        catch(Exception error){Compatibility.Error("GroundBodyRecoil","successful M1A2 projectile",error);}
    }
    private static bool ApplyM1A2(Vehicle owner, TurretWeapon weapon)
    {
        if (owner.IsAirVehicle() || GroundMotion.Wheels(owner) is not { } wheels
            || weapon.firePosMulti is not { Length: > 0 } muzzles || muzzles[0] is not { } muzzle || muzzle == null)
            return false;
        var body = owner.GetRigidbody();
        if (body == null) return false;

        // Native recoil rejects shot intervals at or below 2.5 seconds. Use the
        // main-gun impulse with an explicit strength for this rapid-fire gun.
        Vector3 impulse = -muzzle.forward * (body.mass / 3f * NativeHullScale * M1A2HullStrength);
        Vector3 position = muzzle.position;
        if (wheels.drivingSimple && wheels.simpleDrive is { } simple && simple != null)
            simple.AddImpulseAtPosition(impulse, position);
        else if (!body.isKinematic)
            body.AddForceAtPosition(impulse, position, ForceMode.Impulse);
        else return false;
        return true;
    }
}

[HarmonyPatch(typeof(Projectile),nameof(Projectile.Shoot))]
internal static class M1A2ProjectileImpulse
{
    private static void Postfix(bool __runOriginal)
    {if(__runOriginal)GroundBodyRecoil.ProjectileFired();}
}
