namespace ERRFO;

// Reuse the infantry Type11's complete native near/far family, without
// modifying its prefab or any shared turret definition.
internal static class JapaneseMachineGunAudio
{
    internal const int Rpm = 500;
    private static GenericGun? donor;
    private static GenericGun Donor()
    {
        if (donor != null) return donor;
        var gun = ItemsDatabase.GetPropPrefabCached("type11_lmg")?.GetComponent<GenericGun>();
        if (gun == null || gun.roundPerMinute != Rpm || gun.fireSound_loop == null)
            throw new InvalidOperationException("Infantry Type11 audio/500rpm donor unavailable");
        donor = gun; return gun;
    }
    internal static void Apply(TurretWeaponData data)
    {
        var gun = Donor();
        data.fireSound = gun.fireSound;
        data.fireSound_start = gun.fireSound_start;
        data.fireSound_loop = gun.fireSound_loop;
        data.fireSound_tail = gun.fireSound_tail;
        data.fireSound_distance = gun.fireSound_distance;
        data.fireSound_distance_loop = gun.fireSound_distance_loop;
        data.fireSound_distance_tail = gun.fireSound_distance_tail;
    }
    internal static void Apply(TurretWeapon weapon)
    {
        var gun = Donor();
        // Called on initial setup or native data resets, not every cached shot.
        weapon.fireSound = gun.fireSound;
        weapon.fireSound_start = gun.fireSound_start;
        weapon.fireSound_loop = gun.fireSound_loop;
        weapon.fireSound_tail = gun.fireSound_tail;
        weapon.fireSound_distance = gun.fireSound_distance;
        weapon.fireSound_distance_loop = gun.fireSound_distance_loop;
        weapon.fireSound_distance_tail = gun.fireSound_distance_tail;
    }
    internal static void Clear() { donor = null; }
}
