using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

// Native AcquireAmmo/Reload and actual stations retain responsibility for
// magazine stock. The integral aircraft refill patch explicitly excludes these.
internal static class ScopedMagazineSupply
{
    internal static void Prepare(P51VolleyState state)
    {
        if (state.Spec == AircraftVolleyPolicy.MaximQuad)
        {
            string name = state.Vehicle == null ? "MaximMG_AA" : string.IsNullOrEmpty(state.Vehicle.name_id)
                ? state.Vehicle.gameObject.name : state.Vehicle.name_id;
            MaximQuadSupply.Prepare(state.Weapon, name, state.Vehicle); return;
        }
        if (state.Spec.ReserveRounds > 0)
        {
            PrepareRear(state); return;
        }
        if (state.Spec != AircraftVolleyPolicy.CrusaderK && state.Spec != AircraftVolleyPolicy.BeauK) return;
        var w = state.Weapon;
        var source = w.ammos;
        if (source == null || source.Length == 0) source = w.data?.ammos;
        if (source == null || source.Length != 1) throw new InvalidOperationException("VickersK ammunition baseline differs");
        var old = source[0];
        bool conversion = old.bullet_id != state.Spec.Ammo;
        bool firstConversion = conversion && !state.MagazineConverted;
        if (conversion && old.bullet_id != "cal303_belt") throw new InvalidOperationException("Unexpected VickersK donor magazine");
        var ammo = new TurretWeaponBullet();
        ammo.bullet_id = state.Spec.Ammo;
        int reserve = state.Spec == AircraftVolleyPolicy.BeauK ? 600 : 500;
        // Immediate original Reload consumes one additional full pan if empty.
        ammo.start_ammo_count = reserve + (firstConversion || w.loadedAmmoCount <= 0 ? 100 : 0);
        ammo.totalStoredAmmo = conversion ? 0 : old.totalStoredAmmo;
        ammo.usedBulletData_cache = conversion ? null : old.usedBulletData_cache;
        w.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { ammo });
        w.maxAmmoCount = 100;
        if (firstConversion)
        {
            w.loadedAmmoCount = 0; w.loadedAmmo_id = 0;
            var inventory = state.Vehicle?.GetInventory()?.inventory;
            if (inventory != null)
                foreach (var item in inventory.items.ToArray())
                    if (item.item_id == "cal303_belt") inventory.RemoveVirtualItem(item);
        }
        state.MagazineConverted = true;
    }
    private static void PrepareRear(P51VolleyState state)
    {
        int capacity = state.Spec.MagazineCapacity,reserve = state.Spec.ReserveRounds;
        if (capacity <= 0 || reserve % capacity != 0 || state.Spec.Integral)
            throw new InvalidOperationException("Rear gun reserve cannot be represented by whole magazines");
        var w = state.Weapon;
        var source = w.ammos;
        if (source == null || source.Length == 0) source = w.data?.ammos;
        if (source == null || source.Length != 1 || source[0].bullet_id != state.Spec.Ammo)
            throw new InvalidOperationException("Rear gun donor magazine differs from scoped baseline");
        var old = source[0];
        var ammo = new TurretWeaponBullet();
        ammo.bullet_id = old.bullet_id;
        // AcquireAmmo replenishes inventory, then native Reload consumes one
        // magazine when the weapon is initially empty. Loaded rounds are extra.
        ammo.start_ammo_count = reserve + (w.loadedAmmoCount <= 0 ? capacity : 0);
        ammo.totalStoredAmmo = old.totalStoredAmmo;
        ammo.usedBulletData_cache = old.usedBulletData_cache;
        w.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { ammo });
        w.maxAmmoCount = checked((short)capacity);
    }
}
