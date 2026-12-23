using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static partial class AmmoCapacity
{
    internal static int CountDtGuns(IEnumerable<TurretWeapon> weapons)
    {
        int count = 0;
        foreach (var weapon in weapons)
        {
            if (weapon?.data?.name != AmmoCapacityPolicy.DtWeapon) continue;
            var ammo = weapon.ammos;
            if (ammo == null || ammo.Length == 0) ammo = weapon.data.ammos;
            if (ammo?.Length != 1 || ammo[0]?.bullet_id is not AmmoCapacityPolicy.DtItem) continue;
            count = checked(count + Math.Max(1, weapon.firePosMulti?.Length ?? 0));
        }
        return count;
    }
    private static bool TryRule(string vehicle, string ammo, int dtGuns, int mg34Guns, out AmmoCapacityRule rule)
        => Mg34SupplyPolicy.TryRule(vehicle, ammo, mg34Guns, out rule)
        || AmmoCapacityPolicy.TryDtRule(vehicle, ammo, dtGuns, out rule)
        || AmmoCapacityPolicy.TryGet(vehicle, ammo, out rule)
        || GroundCannonSupplyPolicy.TryRule(vehicle, ammo, out rule);
    internal static Dictionary<string, int> CountLoaded(IEnumerable<TurretWeapon> weapons)
    {
        var loaded = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var weapon in weapons)
        {
            if (weapon == null || weapon.ammos == null || weapon.loadedAmmoCount <= 0
                || weapon.loadedAmmo_id < 0 || weapon.loadedAmmo_id >= weapon.ammos.Length) continue;
            var ammo = weapon.ammos[weapon.loadedAmmo_id];
            if (ammo == null || string.IsNullOrEmpty(ammo.bullet_id)) continue;
            loaded.TryGetValue(ammo.bullet_id, out int count);
            loaded[ammo.bullet_id] = checked(count + weapon.loadedAmmoCount);
        }
        return loaded;
    }

    // The fixed Flakvierling consumes one magazine per barrel on its first reload.
    private static int InitialUnits(TurretWeapon weapon, string vehicle, string? dataName, string id, int barrels) =>
        id == "Flak38AA_mag20" && dataName == "TWD_Flak38AA_mag20_multi" && barrels == 4
            && vehicle is "Flak38 AA" or "Flak38 AAW" ? 4 : NativeAACapacity.InitialUnits(weapon);

    internal static Dictionary<string, int> CountUnloaded(IEnumerable<TurretWeapon> weapons, string vehicleName = "")
    {
        var unloaded = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var weapon in weapons)
        {
            if (weapon == null || weapon.ammos == null || weapon.loadedAmmoCount > 0) continue;
            foreach (string id in weapon.ammos.Where(a => a != null && !string.IsNullOrEmpty(a.bullet_id))
                .Select(a => a.bullet_id).Distinct(StringComparer.Ordinal))
            {
                unloaded.TryGetValue(id, out int count);
                int units = id == GermanGroundPolicy.Mg13Magazine ? 2 : id == "maxim_belt" && weapon.data?.name == MaximQuadSupply.Weapon ? 8 : AmmoCapacityPolicy.IsLeeGrant(vehicleName) ? AmmoCapacityPolicy.LeeGrantLoadingUnits(vehicleName, weapon.data?.name, id, weapon.firePosMulti?.Length ?? 0) : InitialUnits(weapon, vehicleName, weapon.data?.name, id, weapon.firePosMulti?.Length ?? 0);
                if (id is AmmoCapacityPolicy.DtItem && weapon.data?.name == AmmoCapacityPolicy.DtWeapon) units = Math.Max(1, weapon.firePosMulti?.Length ?? 0);
                unloaded[id] = checked(count + units);
            }
        }
        return unloaded;
    }

    internal static List<TurretWeapon> CollectWeapons(Vehicle vehicle)
    {
        var result = new List<TurretWeapon>();
        var seen = new HashSet<IntPtr>();
        // The game's enumerator walks connected turret seats, excluding inaccessible leftovers.
        var iterator = vehicle.AllTurretGuns().GetEnumerator();
        var nativeIterator = iterator.Cast<Il2CppSystem.Collections.IEnumerator>();
        try
        {
            while (nativeIterator.MoveNext())
            {
                var gun = iterator.Current;
                if (gun == null || gun.weapons == null) continue;
                foreach (var weapon in gun.weapons)
                    if (weapon != null && seen.Add(weapon.Pointer)) result.Add(weapon);
            }
        }
        finally { iterator.Cast<Il2CppSystem.IDisposable>().Dispose(); }
        return result;
    }

    internal static bool Prepare(string vehicleName, TurretWeapon weapon, IReadOnlyDictionary<string, int> loaded,
        IReadOnlyDictionary<string, int>? unloaded = null, int leeGrantBarrels = 0, int dtGuns = 0, int mg34Guns = 0)
    {
        return PreparePrivate(vehicleName,weapon,loaded,unloaded,leeGrantBarrels,dtGuns,mg34Guns,IntPtr.Zero,Snapshot(weapon));
    }

    internal static void Apply(TurretGun gun)
    {
        if (!ItemsDatabase.Loaded) return;
        GroundWeaponData.PrepareGun(gun);
        var vehicle = gun.GetRootVehicle();
        if (vehicle == null || gun.weapons == null) return;
        string name = vehicle.name_id;
        if (string.IsNullOrEmpty(name))
        {
            name = vehicle.gameObject.name;
            if (name.EndsWith("(Clone)", StringComparison.Ordinal)) name = name[..^7].TrimEnd();
        }
        var allWeapons = CollectWeapons(vehicle);
        // Do not apply the capacity plan to unconnected, inaccessible turret components.
        if (!gun.weapons.Any(w => w != null && allWeapons.Any(actual => actual.Pointer == w.Pointer))) return;
        Mg34Supply.PrepareAll(vehicle, name, allWeapons);
        // Read live arrays/identities once after all conversions. These
        // snapshots expire at the end of this synchronous supply operation.
        var snapshots=new Dictionary<IntPtr,SupplySnapshot>(allWeapons.Count);
        foreach(var w in allWeapons)snapshots.Add(w.Pointer,Snapshot(w));
        int mg34Guns=0,dtGuns=0;bool ground=vehicle.TryCast<VehiclePlane>()==null;
        HashSet<string>? dtIds=null;
        foreach(var row in snapshots.Values)
        {
            if(row.Ids.Length==1&&row.Ids[0]==Mg34SupplyPolicy.Item&&!M4RoofGun.NoExtraReserves(row.Weapon))
                mg34Guns=checked(mg34Guns+Math.Max(1,row.Barrels));
            if(!ground||row.DataName!=AmmoCapacityPolicy.DtWeapon)continue;
            var ids=row.Ids;
            string[]? fallback=null;
            if(ids.Length==0)
            {
                var dataAmmo=row.Weapon.data.ammos;
                if(dataAmmo!=null){fallback=new string[dataAmmo.Length];for(int i=0;i<fallback.Length;i++)fallback[i]=dataAmmo[i]?.bullet_id??"";}
            }
            var countIds=ids.Length==0?fallback??ids:ids;
            if(countIds.Length==1&&countIds[0]==AmmoCapacityPolicy.DtItem)dtGuns=checked(dtGuns+Math.Max(1,row.Barrels));
            // The old validation used null coalescing, not empty-array
            // coalescing. Preserve that distinction for native leftovers.
            var validateIds=row.Source==null?fallback??ids:ids;
            foreach(string id in validateIds)(dtIds??=new(StringComparer.Ordinal)).Add(id);
        }
        if(dtGuns>0&&dtIds!=null)foreach(string id in dtIds)
        {
            var pan=MappedResources.prefs.ContainsKey(id)?ItemsDatabase.GetPropPrefabCached(id)?.GetComponent<Magazine>():null;
            if(pan==null||pan.capacity!=AmmoCapacityPolicy.DtPanCapacity)
            {
                Compatibility.Report("DTReserve", name, "CHANGED_BLOCKED", "item="+id+";observed.capacity="+(pan?.capacity.ToString()??"missing")+";expected=63;native stock retained;unrelated rules continue");
                dtGuns=0;break;
            }
        }
        var loaded=new Dictionary<string,int>(StringComparer.Ordinal);
        var unloaded=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var row in snapshots.Values)
        {
            if(row.Source==null)continue;
            if(row.Loaded>0)
            {
                if((uint)row.Selected>=(uint)row.Ids.Length)continue;
                string id=row.Ids[row.Selected];if(string.IsNullOrEmpty(id))continue;
                loaded.TryGetValue(id,out int count);loaded[id]=checked(count+row.Loaded);continue;
            }
            for(int i=0;i<row.Ids.Length;i++)
            {
                string id=row.Ids[i];if(string.IsNullOrEmpty(id))continue;
                bool seen=false;for(int j=0;j<i;j++)if(row.Ids[j]==id){seen=true;break;}if(seen)continue;
                int units=id==GermanGroundPolicy.Mg13Magazine?2:id=="maxim_belt"&&row.DataName==MaximQuadSupply.Weapon?8
                    :AmmoCapacityPolicy.IsLeeGrant(name)?AmmoCapacityPolicy.LeeGrantLoadingUnits(name,row.DataName,id,row.Barrels):InitialUnits(row.Weapon,name,row.DataName,id,row.Barrels);
                if(id==AmmoCapacityPolicy.DtItem&&row.DataName==AmmoCapacityPolicy.DtWeapon)units=Math.Max(1,row.Barrels);
                unloaded.TryGetValue(id,out int count);unloaded[id]=checked(count+units);
            }
        }
        int leeGrantBarrels=0;
        if(AmmoCapacityPolicy.IsLeeGrant(name))foreach(var row in snapshots.Values)
            if(row.DataName is "TWD_Browning30Cal" or "TWD_Browning30Cal_multi")leeGrantBarrels=checked(leeGrantBarrels+Math.Max(1,row.Barrels));
        foreach(var weapon in gun.weapons)
        {
            if(weapon==null)continue;
            // Preserve old handling of the target gun after the accessibility
            // guard; inaccessible leftovers do not enter connected counts.
            var row=snapshots.TryGetValue(weapon.Pointer,out var observed)?observed:Snapshot(weapon);
            if(row.Source==null)continue;
            foreach(string id in row.Ids)
                if(!string.IsNullOrEmpty(id)&&TryRule(name,id,dtGuns,mg34Guns,out var rule))ValidateResource(name,rule);
            PreparePrivate(name,weapon,loaded,unloaded,leeGrantBarrels,dtGuns,mg34Guns,vehicle.Pointer,row);
        }
    }
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.AcquireAmmo))]
internal static class AmmoAcquirePatch
{
    private static bool Prefix(TurretGun __instance, bool __0, short __1, out int __state)
    {
        __state = -1;
        try
        {
            AmmoCapacity.Apply(__instance);
            if (Type3Supply.SupplyLoose(__instance, __0, __1)) return false;
            __state = JapaneseEarlyMachineGuns.BeforeSupply(__instance);
        }
        catch (Exception e) { State.Error(e); }
        return true;
    }
    private static void Postfix(TurretGun __instance, int __state)
    {
        try { JapaneseEarlyMachineGuns.AfterSupply(__instance, __state); }
        catch (Exception e) { Plugin.Logger.LogWarning("Early6.5 reserve normalization: " + e); }
    }
}


