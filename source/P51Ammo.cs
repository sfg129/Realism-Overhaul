using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class P51Ammo
{
    [ThreadStatic] private static int serviceDepth;
    private static bool cleanupWarned;
    internal const short Capacity = 2080;
    internal const string AmmoId = "Browning50Cal_mag100";
    internal static void Patch(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.AcquireAmmo)),
            prefix: new HarmonyMethod(typeof(P51Ammo), nameof(Before)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(P51Ammo), nameof(After)));
        harmony.Patch(AccessTools.Method(typeof(TurretWeapon), nameof(TurretWeapon.Reload)),
            prefix: new HarmonyMethod(typeof(P51Ammo), nameof(NoReload)));
        harmony.Patch(AccessTools.Method(typeof(TurretWeapon), nameof(TurretWeapon.Unload)),
            prefix: new HarmonyMethod(typeof(P51Ammo), nameof(NoReload)));
        // Native RefillAllTurrets calls AcquireAmmo(false), even at an actual
        // refill point. Hook the completed refill rather than guessing by ammo.
        harmony.Patch(AccessTools.Method(typeof(Vehicle), nameof(Vehicle.RefillAllTurrets)),
            postfix: new HarmonyMethod(typeof(P51Ammo), nameof(AfterVehicleRefill)));
        // RefillAllTurrets is ALSO used for ammo selection and network owner
        // changes. Only the game's repair/supply station callers refill pools.
        foreach (var method in new[] {
            AccessTools.Method(typeof(AircraftRepairStation), "OnTriggerEnter"),
            AccessTools.Method(typeof(RepairStation), "Update") })
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(P51Ammo), nameof(BeforeService)),
                finalizer: new HarmonyMethod(typeof(P51Ammo), nameof(EndService)));
    }
    internal static void Prepare(TurretWeapon weapon)
    {
        // AcquireAmmo can precede TurretGun.Awake/ApplyData on some spawn paths.
        var spec = P51Volley.ForWeapon(weapon)?.Spec ?? AircraftVolleyPolicy.Mustang;
        if (!spec.Integral) return;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data?.ammos;
        if (source == null || source.Length != 1 || source[0].bullet_id != spec.Ammo)
            throw new InvalidOperationException("Aircraft ammunition layout differs from asset baseline");
        var old = source[0];
        var replacement = new TurretWeaponBullet();
        replacement.bullet_id = old.bullet_id;
        replacement.start_ammo_count = 0;
        replacement.totalStoredAmmo = 0;
        replacement.usedBulletData_cache = old.usedBulletData_cache;
        weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { replacement });
    }
    internal static void Fill(P51VolleyState state, bool refill)
    {
        if (!state.Spec.Integral) return;
        var weapon = state.Weapon;
        var ammos = weapon.ammos;
        if (ammos == null || ammos.Length != 1) throw new InvalidOperationException("Aircraft integral supply was not prepared");
        weapon.maxAmmoCount = state.Spec.Capacity;
        if (!state.AmmoInitialized || refill)
        {
            weapon.loadedAmmo_id = 0;
            state.Pools.Refill();
            weapon.nextReloadEnd = 0;
            state.AmmoInitialized = true;
        }
        weapon.loadedAmmoCount = (short)state.Pools.Total;
        var ammo = ammos[0];
        ammo.totalStoredAmmo = 0;
        ammos[0] = ammo;
    }
    private static void Before(TurretGun __instance)
    {
        try
        {
            P51Volley.PrepareGun(__instance);
            foreach (var state in P51Volley.ForGun(__instance))
            {
                if (state.Spec.Integral) Prepare(state.Weapon);
                else if (RearSupplyItems.IsRear(state.Spec.Ammo)) RearSupplyItems.Prepare(state);
                else ScopedMagazineSupply.Prepare(state);
                AircraftMuzzleVelocity.Bind(state);
                AircraftRocketData.Bind(state);
            }
        }
        catch (Exception error) { Plugin.Logger.LogWarning("Aircraft ammunition preparation: " + error); }
    }
    private static void After(TurretGun __instance, bool __0)
    {
        try
        {
            var states = P51Volley.ForGun(__instance).Where(s => s.Spec.Integral).ToArray();
            if (states.Length == 0) return;
            ClearSpare(__instance.GetRootVehicle(), states);
            foreach (var state in states)
            {
                Fill(state, __0);
                if(AircraftRocketPolicy.Dispersion(state.Spec.Weapon).HasValue)AircraftRocketData.Bind(state);
            }
        }
        catch (Exception error) { Plugin.Logger.LogWarning("Aircraft ammunition initialization: " + error); }
    }
    internal static void RefillVehicle(Vehicle vehicle)
    {
        var states = P51Volley.ForVehicle(vehicle).Where(s => s.Spec.Integral).ToArray();
        if (states.Length == 0) return;
        ClearSpare(vehicle, states);
        foreach (var state in states)
        {
            int before = state.Pools.Total;
            Prepare(state.Weapon); Fill(state, true);
            if(AircraftRocketPolicy.Dispersion(state.Spec.Weapon).HasValue)AircraftRocketData.Bind(state);
        }
    }
    private static void AfterVehicleRefill(Vehicle __instance)
    {
        if (serviceDepth == 0) return;
        RearDeckGun.Refill(__instance);
        try { M4RoofGun.Refill(__instance); RefillVehicle(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning("Aircraft completed vehicle refill: " + error); }
    }
    private static void BeforeService(out int __state) { __state = serviceDepth; serviceDepth++; }
    private static void EndService(int __state) => serviceDepth = __state;
    // AcquireAmmo may have completed before this vehicle's guns registered.
    // Retry only on registration/ApplyData, never in the per-frame firing path.
    internal static void CleanupInventory(Vehicle vehicle)
    {
        try
        {
            var states = P51Volley.ForVehicle(vehicle).Where(s => s.Spec.Integral).ToArray();
            if (states.Length > 0) ClearSpare(vehicle, states);
        }
        catch (Exception error)
        {
            if (cleanupWarned) return;
            cleanupWarned = true;
            Plugin.Logger.LogWarning("Aircraft spare cleanup deferred; firing and ammunition pools retained: " + error);
        }
    }
    private static void ClearSpare(Vehicle vehicle, IEnumerable<P51VolleyState> states)
    {
        // Protect the configured rear supply even if its seat has not yet
        // registered. Registration order must not erase an actual magazine.
        string plane = AircraftVolleyPolicy.CanonicalPlane(vehicle.name_id ?? "");
        if (plane.Length == 0) plane = AircraftVolleyPolicy.CanonicalPlane(vehicle.gameObject.name);
        var nativeIds = P51Volley.ForVehicle(vehicle).Where(s => !s.Spec.Integral).Select(s => s.Spec.Ammo)
            .Concat(AircraftVolleyPolicy.Profiles.Where(p => p.Plane == plane && !p.Spec.Integral).Select(p => p.Spec.Ammo)).ToHashSet();
        var ids = states.Select(s => s.Spec.Ammo).Where(id => !nativeIds.Contains(id)).ToHashSet();
        if(CampaignAircraft.RemovedRocket(vehicle))ids.Add("RBS-82Rocket");
        if (ids.Count == 0) return;
        var inventory = vehicle.GetInventory()?.inventory;
        if (inventory == null) return;
        foreach (var item in inventory.items.ToArray())
        {
            // Generic rockets/shells use a shared container item_id (e.g. a
            // 0/18 shell box), while their actual ammo ID lives here.
            var shells=item.TryCast<VirtualShellAmmo>();
            if (ids.Contains(item.item_id) || (shells!=null && ids.Contains(shells.bullet_data_id)))
                inventory.RemoveVirtualItem(item);
        }
    }
    private static bool NoReload(TurretWeapon __instance, ref bool __result)
    {
        if (P51Volley.ForWeapon(__instance)?.Spec.Integral != true) return true;
        __result = false; return false; // Integral supply: manual reload must not replace it with six 100-round belts.
    }
}
