using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static partial class GroundWeaponData
{
    private static readonly List<string> added = new();
    private static readonly Dictionary<IntPtr, IntPtr> sources = new();
    private static readonly Dictionary<IntPtr, (IntPtr Vehicle, string Name)> owners = new();
    private static readonly HashSet<IntPtr> failedWeapons=new(),preparedWeapons=new();
    internal static bool Ready { get; private set; }
    internal static IntPtr SourcePointer(IntPtr pointer) => sources.TryGetValue(pointer, out var source) ? source : pointer;
    internal static void Apply()
    {
        if (Ready) return;
        try
        {
            foreach (var rule in GroundWeaponPolicy.Rules)
            {
                if(!AmmoCompatibility.Donor("GroundWeaponData",rule.Donor,out var donor)||!AmmoCompatibility.Vacant("GroundWeaponData",rule.Id))continue;
                if(!Compatibility.Ledger.Attempt("GroundWeaponData",rule.Id,()=>{
                AmmoCompatibility.Observe("GroundWeaponData",rule.Donor,donor,"speed="+rule.Speed);

                if (MappedResources.bullets.ContainsKey(rule.Id)) throw new InvalidOperationException("Ground projectile ID collision: " + rule.Id);
                var copy = ArmorTypePatch.CopyForArmor(donor, rule.Type ?? (rule.He ? ShellType.HE : donor.shellType));
                copy.speed = rule.Speed;
                if (rule.Penetration >= 0) copy.mmPenetration = rule.Penetration;
                if (rule.Caliber > 0) copy.caliber = rule.Caliber;
                if (rule.RedTracer) copy.tracer_prefab = MappedResources.bullets["cal30_06_us"].tracer_prefab;
                if (rule.Radius is float radius) copy.explosion_radius = radius;
                MappedResources.bullets.Add(rule.Id, copy); added.Add(rule.Id);
                sources.Add(copy.Pointer, donor.Pointer);
                VerifyOne(rule);
                },()=>{if(added.Remove(rule.Id)&&MappedResources.bullets.TryGetValue(rule.Id,out var own)){sources.Remove(own.Pointer);MappedResources.bullets.Remove(rule.Id);}},true))continue;
            }
            Ready = true;
            Verify();
        }
        catch { Restore(); throw; }
    }
    internal static void Verify()
    {
        if (!Ready) return;
        foreach(var rule in GroundWeaponPolicy.Rules)if(added.Contains(rule.Id))VerifyOne(rule);
    }
    private static void VerifyOne(GroundWeaponRule rule)
    {

            if(!added.Contains(rule.Id))return;
            var copy = MappedResources.bullets[rule.Id]; var donor = MappedResources.bullets[rule.Donor];
            if (copy.Pointer == donor.Pointer || copy.speed != rule.Speed
                || copy.shellType != (rule.Type ?? (rule.He ? ShellType.HE : donor.shellType))
                || copy.mmPenetration != (rule.Penetration >= 0 ? rule.Penetration : donor.mmPenetration) || copy.mass_grains != donor.mass_grains
                || copy.caliber != (rule.Caliber > 0 ? rule.Caliber : donor.caliber) || copy.penetrationDamage != donor.penetrationDamage
                || copy.explosion_radius != (rule.Radius ?? donor.explosion_radius) || copy.explosionDamage != donor.explosionDamage
                || copy.explosion_penetration != donor.explosion_penetration || copy.behaviour != donor.behaviour
                || copy.explosion_particle_prefab != donor.explosion_particle_prefab
                || copy.tracer_prefab != (rule.RedTracer ? MappedResources.bullets["cal30_06_us"].tracer_prefab : donor.tracer_prefab)
                || copy.always_tracer != donor.always_tracer
                || copy.firedShells != donor.firedShells || SourcePointer(copy.Pointer) != donor.Pointer)
                throw new InvalidOperationException("Scoped ground projectile mismatch: " + rule.Id);
            var ammo = new TurretWeaponBullet { bullet_id = rule.Id, usedBulletData_cache = copy };
            if (ammo.GetBulletData()?.Pointer != copy.Pointer)
                throw new InvalidOperationException("Native ground ammo cache mismatch: " + rule.Id);
            if (GroundWeaponPolicy.Generic(rule.Id))
            {
                var item = new VirtualShellAmmo("generic_shell", rule.Id, 1);
                if (!ammo.UseGenericShells() || item.GetBulletData()?.Pointer != copy.Pointer)
                    throw new InvalidOperationException("Native scoped shell supply mismatch: " + rule.Id);
            }
        
    }

    private static readonly Dictionary<IntPtr, IntPtr> boundAmmos = new();
    internal static bool Bind(TurretWeapon weapon, string vehicle, bool aircraft)
    {
        if (!Ready || aircraft || weapon.data == null) return false;
        string name = NativeNameReads.Name(weapon.data);
        if (!GroundWeaponPolicy.Potential(name)) return false;
        // Runtime rate only: the shared TWD also serves early6.5 vehicle guns.
        // Reapply even when the projectile cache already matches, or after ApplyData.
        if (JapaneseGroundPolicy.IsType97(vehicle, name)) weapon.roundPerMinute = weapon.data.roundPerMinute;
        var source = weapon.ammos;
        if (source == null || source.Length == 0) source = weapon.data.ammos;
        if (source == null || source.Length == 0) return false;
        IntPtr wid = weapon.Pointer;
        IntPtr srcPtr = source.Pointer;
        if (!aircraft && boundAmmos.TryGetValue(wid, out var prevAmmos) && prevAmmos == srcPtr) return false;
        int year=name==SixPounderPolicy.Weapon?SixPounderBattle.Year():0;
        TurretWeaponBullet[]? copies = null;
        for (int i = 0; i < source.Length; i++)
        {
            var old = source[i];
            var id = GroundWeaponPolicy.Target(vehicle, name, old.bullet_id, aircraft, year);
            if (id == null || !MappedResources.bullets.TryGetValue(id,out var expected)) continue;
            string itemId = GroundWeaponPolicy.Generic(id) ? id : old.bullet_id;
            if (SupportBelt.Owns(old.usedBulletData_cache)) continue;
            if (HowitzerCharges.Owns(id,old.usedBulletData_cache)) continue;
            if (id == "errfo_ground_m2hb" && HmgBelt.GroundData(old.usedBulletData_cache)) continue;
            if (old.bullet_id == itemId && old.usedBulletData_cache?.Pointer == expected.Pointer) continue;
            copies ??= source.ToArray();
            copies[i] = new TurretWeaponBullet {
                bullet_id = itemId, start_ammo_count = old.start_ammo_count,
                totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = expected
            };
        }
        if (copies == null)
        {
            if (!aircraft && boundAmmos.Count < 4096) boundAmmos[wid] = srcPtr;
            return false;
        }
        var nextAmmos = new Il2CppReferenceArray<TurretWeaponBullet>(copies);
        weapon.ammos = nextAmmos;
        if (!aircraft)
        {
            if (boundAmmos.Count >= 4096) boundAmmos.Clear();
            boundAmmos[wid] = nextAmmos.Pointer;
        }
        return true;
    }
    private static string VehicleName(Vehicle vehicle)
    {var id=NativeNameReads.VehicleId(vehicle);return GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(id)?NativeNameReads.Name(vehicle.gameObject):id);}
    private static string GunOwner(Vehicle vehicle, TurretGun gun)
    {
        return Isu122Dshk.IsConverted(vehicle) && NativeNameReads.Name(gun.gameObject)=="MainTurret" ? "ISU122" : VehicleName(vehicle);
    }
    private static Vehicle? RootVehicle(TurretGun gun)
    {
        if (gun == null) return null;
        if (gun.rootVehicle != null) return gun.rootVehicle;
        // Unattached native fixtures and destroyed components have no parent
        // GameObject. Calling the native GetRootVehicle on these throws.
        return gun.gameObject == null ? null : gun.GetRootVehicle();
    }
    internal static void PrepareGun(TurretGun gun)
    {
        if (!Ready || gun.weapons == null || !gun.weapons.Any(w => {
            var data=w?.data;if(data==null)return false;string id=NativeNameReads.Name(data);
            // Both ISU-152 main guns need slot sorting even without a projectile replacement.
            return id=="TWD_152mm_ml20s"||GroundWeaponPolicy.Potential(id)||HmgBeltPolicy.Weapon(id)||SupportBeltPolicy.Potential(id)||HowitzerChargePolicy.Potential(id);
        })) return;
        var vehicle = RootVehicle(gun);
        if (vehicle == null || NativeVehicleViews.Is<VehiclePlane>(vehicle)) return;
        string name = GunOwner(vehicle,gun);
        OrdnanceSupply.PrepareGun(gun, vehicle);
        foreach (var weapon in gun.weapons) if (weapon != null)
        {
            if(failedWeapons.Contains(weapon.Pointer))continue;
            Remember(weapon,vehicle.Pointer,name);
            Action? undo=null;
            try{
                if(!preparedWeapons.Contains(weapon.Pointer))undo=WeaponTransaction.Capture(weapon,vehicle.GetInventory()?.inventory);
            if (weapon.data?.name == "TWD_47mm_3pounder") GroundCannonData.Prepare(weapon);
            Remember(weapon, vehicle.Pointer, name);
            GroundAmmoOrder.Prepare(weapon,vehicle);
            GroundCannonLoadouts.Prepare(weapon, name, vehicle);
        Type92PeriodAmmo.Prepare(weapon, name, vehicle, gun);
            ShermanSmoke.Prepare(weapon, name, vehicle, gun);
            Su122Smoke.Prepare(weapon, name, vehicle, gun);
            MaximQuadSupply.Prepare(weapon, name, vehicle);
            SomuaGermanAmmo.Prepare(weapon, name, vehicle, gun);
            JapaneseEarlyMachineGuns.Prepare(weapon, name, vehicle, gun);
            Type3Supply.Prepare(weapon, name, vehicle);
            GermanMg13.Prepare(weapon, name, vehicle);
            BesaSupply.Prepare(weapon, name, vehicle);
        Mg34Supply.Prepare(weapon, name, vehicle);
            JapaneseTankMagazine.Prepare(weapon, name, vehicle);
            BoforsSupply.Prepare(weapon, name, vehicle);
            OrdnanceSupply.Prepare(weapon, name, vehicle);
            Bind(weapon, name, false);
            HmgBelt.PrepareGround(weapon, vehicle);
            SupportBelt.Prepare(weapon, vehicle);
            WeaponTableEdits.Prepare(weapon,name,vehicle);
                preparedWeapons.Add(weapon.Pointer);
            }catch(Exception e){FailWeapon(weapon,e,undo);}

        }
        GroundCannonLoadouts.MigrateInventory(vehicle);
        RefreshAmmoSlots(gun);
        if (GroundWeaponPolicy.GenericWeapon(name) != null)
        {
            var inventory = vehicle.GetInventory()?.inventory;
            if (inventory != null) MigrateInventory(inventory, name);
        }
        HowitzerCharges.PrepareGun(gun,vehicle,name);
    }
    internal static void RefreshAmmoSlots(TurretGun gun)
    {
        // Awake caches the sum BEFORE its final AcquireAmmo call. Our new
        // SA38 HE/Sherman smoke options are installed by that call's prefix.
        // SelectAmmo wraps any index >= this stale count back to slot0.
        if (gun.weapons == null) return;
        int count = 0;
        foreach (var weapon in gun.weapons)
            if (weapon?.ammos != null) count = checked(count + weapon.ammos.Length);
        // The native cache is a byte. Refuse overflow rather than corrupting
        // a custom vehicle's selector, and never include the All Weapons row:
        // native SelectAmmo accounts for that row separately.
        if (count > byte.MaxValue) throw new InvalidOperationException("Too many ground ammunition slots: " + count);
        if (gun.wpCount != count) gun.wpCount = (byte)count;
    }
    internal static void PrepareShot(TurretGun gun, TurretWeapon? weapon)
    {
        if(!Ready||weapon==null||failedWeapons.Contains(weapon.Pointer))return;
        var shotData=weapon.data;if(shotData==null)return;string shotName=NativeNameReads.Name(shotData);
        if(!GroundWeaponPolicy.Potential(shotName)&&!HmgBeltPolicy.Weapon(shotName)&&!SupportBeltPolicy.Potential(shotName))return;
        var vehicle = RootVehicle(gun);
        if (vehicle == null || NativeVehicleViews.Is<VehiclePlane>(vehicle)) return;
        if(!preparedWeapons.Contains(weapon.Pointer)){PrepareGun(gun);if(failedWeapons.Contains(weapon.Pointer)||!preparedWeapons.Contains(weapon.Pointer))return;}
        try{
        string name = GunOwner(vehicle,gun);
        Remember(weapon, vehicle.Pointer, name);
        var plan=ShotPlan(weapon.Pointer,vehicle.Pointer,weapon.data!.Pointer,name,shotName);
        if((plan&ShotWork.Loadouts)!=0)GroundCannonLoadouts.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.Type92)!=0)Type92PeriodAmmo.Prepare(weapon, name, vehicle, gun);
            if((plan&ShotWork.Smoke75)!=0)ShermanSmoke.Prepare(weapon, name, vehicle, gun);
        if((plan&ShotWork.Su122)!=0)Su122Smoke.Prepare(weapon, name, vehicle, gun);
        if((plan&ShotWork.Maxim)!=0)MaximQuadSupply.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.EarlyJapanese)!=0)JapaneseEarlyMachineGuns.Prepare(weapon, name, vehicle, gun);
        if((plan&ShotWork.Mg13)!=0)GermanMg13.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.Besa)!=0)BesaSupply.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.Mg34)!=0)Mg34Supply.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.Japanese97)!=0)JapaneseTankMagazine.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.Bofors)!=0)BoforsSupply.Prepare(weapon, name, vehicle);
        if((plan&ShotWork.Ordnance)!=0)OrdnanceSupply.Prepare(weapon, name, vehicle);
        if (Bind(weapon, name, false) && GroundWeaponPolicy.GenericWeapon(name) != null)
        {
            var inventory = vehicle.GetInventory()?.inventory;
            if (inventory != null) MigrateInventory(inventory, name);
        }
        if((plan&ShotWork.Hmg)!=0)HmgBelt.PrepareGround(weapon, vehicle);
        if((plan&ShotWork.Support)!=0)SupportBelt.Prepare(weapon, vehicle);
            WeaponTableEdits.Prepare(weapon,name,vehicle);
        }catch(Exception e){FailWeapon(weapon,e,null);}
    }
    private static void FailWeapon(TurretWeapon weapon,Exception error,Action? undo)
    {
        failedWeapons.Add(weapon.Pointer);
        if(undo!=null)Compatibility.Cleanup("GroundWeapon.transaction",undo);
        Compatibility.Report("GroundWeapon",weapon.data?.name??weapon.Pointer.ToString(),undo==null?"ERROR_DISABLED":"ERROR_ROLLED_BACK",CompatibilityLedger.Describe(error)+"; retry=disabled for this weapon; other weapons continue");
    }

    private static void Remember(TurretWeapon weapon, IntPtr vehicle, string name)
    {
        // Reapply before native ammo availability checks, including custom
        // magazine resets. The owning Vehicle removes these entries on destroy.
        owners[weapon.Pointer] = (vehicle, name);
    }
    internal static void AfterApply(TurretWeapon weapon)
    {
        if (Ready && !failedWeapons.Contains(weapon.Pointer) && owners.TryGetValue(weapon.Pointer, out var owner))
        {
            GroundCannonLoadouts.Reapply(weapon);
            Type92PeriodAmmo.Reapply(weapon);
            ShermanSmoke.Reapply(weapon);
            Su122Smoke.Reapply(weapon);
            MaximQuadSupply.Prepare(weapon, owner.Name, null);
            SomuaGermanAmmo.Reapply(weapon);
            JapaneseEarlyMachineGuns.Reapply(weapon);
            Type3Supply.Reapply(weapon);
            BesaSupply.Prepare(weapon, owner.Name, null);
            Mg34Supply.Prepare(weapon, owner.Name, null);
            GermanMg13.Prepare(weapon, owner.Name, null); JapaneseTankMagazine.Prepare(weapon, owner.Name, null);
            if (JapaneseEarlyMachineGuns.IsType91(weapon)) JapaneseMachineGunAudio.Apply(weapon);
            BoforsSupply.Prepare(weapon, owner.Name, null);
            OrdnanceSupply.Prepare(weapon, owner.Name, null);
            Bind(weapon, owner.Name, false);
            HmgBelt.RebindGround(weapon);
            SupportBelt.Rebind(weapon);
            WeaponTableEdits.Reapply(weapon);
        }
    }
    internal static void Forget(IntPtr vehicle)
    {
        HowitzerCharges.Forget(vehicle);
        AmmoCapacity.Forget(vehicle);
        Isu122Dshk.Forget(vehicle);
        WeaponTableEdits.Forget(vehicle);
        OrdnanceSupply.Forget(vehicle);
        SupportBelt.Forget(vehicle); BoforsSupply.Forget(vehicle);
        HmgBelt.Forget(vehicle);
        GermanMg13.Forget(vehicle);
        BesaSupply.Forget(vehicle); Mg34Supply.Forget(vehicle);
        JapaneseTankMagazine.Forget(vehicle);
        JapaneseEarlyMachineGuns.Forget(vehicle);
        Type3Supply.Forget(vehicle);
        GroundCannonLoadouts.Forget(vehicle);
        Type92PeriodAmmo.Forget(vehicle);
        ShermanSmoke.Forget(vehicle);
        Su122Smoke.Forget(vehicle); MaximQuadSupply.Forget(vehicle);
        SomuaGermanAmmo.Forget(vehicle);
        GroundAmmoOrder.Forget(vehicle);
        foreach (var key in owners.Where(row => row.Value.Vehicle == vehicle).Select(row => row.Key).ToArray())
        { owners.Remove(key);shotPlans.Remove(key);failedWeapons.Remove(key);preparedWeapons.Remove(key); }
    }
    internal static void MigrateInventory(Inventory inventory, string vehicle)
    {
        string? weapon = GroundWeaponPolicy.GenericWeapon(vehicle);
        if (weapon == null) return;
        int year=weapon==SixPounderPolicy.Weapon?SixPounderBattle.Year():0;
        foreach (var item in inventory.items.ToArray())
        {
            var shell = item.TryCast<VirtualShellAmmo>();
            if (shell == null) continue;
            string? id = GroundWeaponPolicy.Target(vehicle, weapon, shell.bullet_data_id, false, year);
            if (id == null || id == shell.bullet_data_id || !MappedResources.bullets.ContainsKey(id)) continue;
            int count = shell.GetAmmoCount();
            if (count > 0) inventory.AddVirtualItem(new VirtualShellAmmo("generic_shell", id, count));
            inventory.RemoveVirtualItem(item);
        }
    }
    internal static void Restore()
    {
        Ready = false;shotPlans.Clear();
        AmmoCapacity.Clear();
        WeaponTableEdits.Clear();
        OrdnanceSupply.Clear();
        BoforsSupply.Clear();
        GermanMg13.Clear();
        BesaSupply.Clear(); Mg34Supply.Clear();
        JapaneseTankMagazine.Clear();
        JapaneseEarlyMachineGuns.Clear();
        Type3Supply.Clear();
        JapaneseMachineGunAudio.Clear();
        GroundCannonLoadouts.Clear();
        Type92PeriodAmmo.Clear();
        ShermanSmoke.Clear();
        Su122Smoke.Clear(); MaximQuadSupply.Clear();
        SomuaGermanAmmo.Clear();
        GroundAmmoOrder.Clear();
        foreach (string id in added) MappedResources.bullets.Remove(id);
        added.Clear(); sources.Clear(); owners.Clear();failedWeapons.Clear();preparedWeapons.Clear();
    }
}

// Vehicle.OnDestroy has a distinct native body. Do not hook empty child
// OnDestroy methods: IL2CPP can merge them with unrelated component methods.
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class GroundWeaponDestroyPatch
{
    private static void Prefix(Vehicle __instance) => GroundWeaponData.Forget(__instance.Pointer);
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Awake))]
internal static class GroundWeaponAwakePatch
{
    private static void Postfix(TurretGun __instance)
    {
        try { GroundWeaponData.PrepareGun(__instance); }
        catch (Exception e) { Compatibility.Error("GroundWeapon","spawn",e); }
    }
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Shoot))]
internal static class GroundWeaponShotPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(TurretGun __instance, TurretWeapon __3)
    {
        try { GroundWeaponData.PrepareShot(__instance, __3 ?? __instance.selectedWeapon); }
        catch (Exception e) { Compatibility.Error("GroundWeapon","fire",e); }
    }
}

