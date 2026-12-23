using HarmonyLib;

namespace ERRFO;

internal static class RoofAmmo
{
    internal static string Key(VirtualItem item)=>item.TryCast<VirtualShellAmmo>() is {} shell?"shell:"+shell.bullet_data_id:"item:"+item.item_id;
    internal static string Key(TurretWeaponBullet ammo)=>(ammo.UseGenericShells()?"shell:":"item:")+ammo.bullet_id;
    internal static int Count(VirtualItem item)=>item.TryCast<VirtualMagazineItem>()?.GetAmmoCount()??item.TryCast<VirtualShellAmmo>()?.GetAmmoCount()??item.TryCast<VirtualAmmo>()?.GetAmmoCount()??0;
    internal static void Set(VirtualItem item,int count)
    {
        if(item.TryCast<VirtualMagazineItem>() is {} mag)mag.SetAmmoCount(count);
        else if(item.TryCast<VirtualShellAmmo>() is {} shell)shell.SetAmmoCount(count);
        else if(item.TryCast<VirtualAmmo>() is {} ammo)ammo.SetAmmoCount(count);
    }
    internal static bool Available(TurretGun gun,Vehicle vehicle)
    {
        if(gun.weapons==null)return false;
        foreach(var weapon in gun.weapons)if(weapon!=null&&weapon.loadedAmmoCount>0)return true;
        var items=vehicle.GetInventory()?.inventory?.items;if(items==null)return false;
        foreach(var weapon in gun.weapons)
        {
            if(weapon?.ammos==null)continue;
            foreach(var ammo in weapon.ammos)
            {
                if(ammo==null)continue;string key=Key(ammo);
                foreach(var item in items)if(item!=null&&Key(item)==key&&Count(item)>0)return true;
            }
        }
        return false;
    }
}

// Fuel loss consumes ammunition. Ordinary hull destruction, turret emptying
// and resupply are left entirely to the game.
[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.OnFuelTankDestroyed))]
internal static class WreckFuelAmmo
{
    private static void Prefix(MovableVehicle __instance) => Clear(__instance);

    internal static void Clear(MovableVehicle vehicle)
    {
        try
        {
            if (GroundMotion.Wheels(vehicle) is not {} v) return;
            var inventory = v.GetInventory()?.inventory;
            if (inventory?.items != null)
            {
                foreach (var item in inventory.items.ToArray())
                {
                    if (item == null || RoofAmmo.Count(item) <= 0) continue;
                    RoofAmmo.Set(item, 0);
                    inventory.RemoveVirtualItem(item);
                }
            }

            // Include inactive mounts, but never empty a separate attached vehicle.
            foreach (var gun in v.GetComponentsInChildren<TurretGun>(true))
            {
                if (gun == null || gun.GetRootVehicle()?.Pointer != v.Pointer || gun.weapons == null) continue;
                foreach (var weapon in gun.weapons)
                {
                    if (weapon == null) continue;
                    if (weapon.loadedAmmoCount > 0) weapon.SetAmmoCount(0, weapon.maxAmmoCount);
                    if (inventory != null) weapon.RefresStoredAmmoCount(inventory);
                }
            }
        }
        catch (Exception error) { Compatibility.Error("WreckFuelAmmo", vehicle.name_id, error); }
    }
}

// State replication with playDestructionFx=false skips OnFuelTankDestroyed.
// Only act on a real transition to a destroyed tank, not repeated updates.
[HarmonyPatch(typeof(MovableVehicle), nameof(MovableVehicle.SetDamageFor))]
internal static class SilentFuelAmmo
{
    private static void Prefix(MovableVehicle __instance, VehicleInternalPart __0, short __1, bool __2, out bool __state)
        => __state = !__2 && __0 == VehicleInternalPart.fuelTank && __1 <= 0 && (short)__instance.fueltankLife > 0;

    private static void Postfix(MovableVehicle __instance, bool __state)
    {
        if (__state && (short)__instance.fueltankLife <= 0) WreckFuelAmmo.Clear(__instance);
    }
}
