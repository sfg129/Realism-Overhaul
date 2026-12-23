using HarmonyLib;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

// Rear supply items have distinct inventory identities. The donor bullet and
// visual assets are reused; front MG17 retains the original mg42_belt item.
internal static class RearSupplyItems
{
    internal const string Mg15 = "er2_rear_mg15_drum75";
    internal const string Ub150 = "er2_rear_berezin_ub_belt150";
    internal const string Type89Drum = "errfo_rear_type89_drum90";
    internal const string Type92Pan = "er2_rear_type92_pan97";
    internal const string Hispano60 = "er2_hispano_mag60";
    internal const string Dshk50 = "errfo_dshk_belt50";
    private static string Donor(string id) => id == Type3Supply.Strip ? Type3Supply.OldStrip
        : id == MixedAAPolicy.Clip ? MixedAAPolicy.OriginalItem : id == OrdnanceSupply.Qf36Item ? "20mm_qf36m_belt" : id is OrdnanceSupply.KwkItem or OrdnanceSupply.BredaItem ? "Flak38AA_mag20" : id is Mg34SupplyPolicy.Item or BesaSupplyPolicy.Item or ZbSupplyPolicy.Item ? BesaSupplyPolicy.Donor : id == JapaneseGroundPolicy.Type97Magazine ? "zb26_mag20" : id == Hispano60 ? "Hispano20mm_mag_400" : id is Mg15 or GermanGroundPolicy.Mg13Magazine ? "mg42_mag" : id is Type92Pan or Type89Drum ? "bren_mag100" : "berezin_mag300";
    private static string WeaponDonor(string id) => id == Mg15 ? "mg42_belt" : id is Type92Pan or Type89Drum ? "type97_belt" : Donor(id);
    private static readonly Dictionary<string, GameObject> prefabs = new();
    private static readonly Dictionary<IntPtr, (TurretWeapon Weapon, TurretWeaponData Original, TurretWeaponData Copy)> copies = new();
    private static GameObject? root;
    internal static bool IsRear(string id) => id is Type3Supply.Strip or Mg34SupplyPolicy.Item or MixedAAPolicy.Clip or Dshk50 or OrdnanceSupply.KwkItem or OrdnanceSupply.BredaItem or OrdnanceSupply.Qf36Item or BesaSupplyPolicy.Item or ZbSupplyPolicy.Item or Mg15 or Ub150 or Type92Pan or Type89Drum or Hispano60 or GermanGroundPolicy.Mg13Magazine or JapaneseGroundPolicy.Type97Magazine;
    internal static int Capacity(string id) => id == Type3Supply.Strip ? 30 : id == Mg34SupplyPolicy.Item ? Mg34SupplyPolicy.Capacity : id == MixedAAPolicy.Clip ? MixedAAPolicy.Capacity : id == Dshk50 ? 50 : id == OrdnanceSupply.KwkItem ? 10 : id == OrdnanceSupply.BredaItem ? 8 : id == OrdnanceSupply.Qf36Item ? 4 : id is BesaSupplyPolicy.Item or ZbSupplyPolicy.Item ? BesaSupplyPolicy.Capacity : id is Mg15 or GermanGroundPolicy.Mg13Magazine ? 75 : id == Ub150 ? 150 : id == Type92Pan ? 97 : id == Type89Drum ? 90 : id == Hispano60 ? 60 : id == JapaneseGroundPolicy.Type97Magazine ? 20 : 0;
    internal static void ApplyCapacity(TurretWeapon weapon)
    {
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == Mg34SupplyPolicy.Item) weapon.maxAmmoCount = Mg34SupplyPolicy.Capacity;
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == MixedAAPolicy.Clip)
        { weapon.maxAmmoCount = MixedAAPolicy.Capacity; weapon.roundPerMinute = MixedAAPolicy.Rpm; weapon.reloadTime = 2; }
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == Dshk50) weapon.maxAmmoCount = 50;
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == Type89Drum) weapon.maxAmmoCount = 90;
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == JapaneseGroundPolicy.Type97Magazine)
        { weapon.maxAmmoCount = JapaneseGroundPolicy.Capacity; weapon.roundPerMinute = weapon.data.roundPerMinute; }
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id is BesaSupplyPolicy.Item or ZbSupplyPolicy.Item) weapon.maxAmmoCount = BesaSupplyPolicy.Capacity;
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == Hispano60) weapon.maxAmmoCount = 120;
        if (weapon.ammos?.Length == 1 && weapon.ammos[0].bullet_id == GermanGroundPolicy.Mg13Magazine)
        { weapon.maxAmmoCount = GermanGroundPolicy.Mg13Loaded; weapon.roundPerMinute = GermanGroundPolicy.Mg13Rpm; }
    }
    private static Harmony? supplyHarmony;
    internal static void Patch(Harmony ignored)
    {
        var harmony=supplyHarmony=new Harmony(Plugin.Id+".supplyitems");
        try{
        // Native virtual inventory calls this directly and caches the donor
        // prefab independently of ItemsDatabase.GetItemObject.
        harmony.Patch(AccessTools.Method(typeof(VirtualItem), nameof(VirtualItem.GetItemPrefab)),
            prefix: new HarmonyMethod(typeof(RearSupplyItems), nameof(GetVirtualPrefab)));
        harmony.Patch(AccessTools.Method(typeof(VirtualMagazineItem), nameof(VirtualMagazineItem.GetMaxAmmoStackCount)),
            prefix: new HarmonyMethod(typeof(RearSupplyItems), nameof(GetVirtualCapacity)));
        harmony.Patch(AccessTools.Method(typeof(ItemsDatabase), nameof(ItemsDatabase.GetPropPrefabCached)),
            prefix: new HarmonyMethod(typeof(RearSupplyItems), nameof(GetPrefab)));
        harmony.Patch(AccessTools.Method(typeof(ItemsDatabase), nameof(ItemsDatabase.GetItemObject)),
            prefix: new HarmonyMethod(typeof(RearSupplyItems), nameof(GetItem)));
        harmony.Patch(AccessTools.Method(typeof(ItemsDatabase), nameof(ItemsDatabase.LoadAndCachePropAsync)),
            prefix: new HarmonyMethod(typeof(RearSupplyItems), nameof(LoadAsync)));
        }catch{harmony.UnpatchSelf();supplyHarmony=null;throw;}
    }

    internal static IntPtr PrefabPointer(string id) => prefabs.TryGetValue(id, out var p) && p != null ? p.Pointer : IntPtr.Zero;
    private static bool Foreign(string id)=>MappedResources.prefs!=null&&MappedResources.prefs.ContainsKey(id)&&!prefabs.ContainsKey(id);
    internal static bool OwnsType97Id() => prefabs.ContainsKey(JapaneseGroundPolicy.Type97Magazine)
        || !Foreign(JapaneseGroundPolicy.Type97Magazine);
    internal static Magazine? Type97Prefab() => SafePrefab(JapaneseGroundPolicy.Type97Magazine)?.GetComponent<Magazine>();
    private static GameObject? SafePrefab(string id)
    {
        try{return Ensure(id);}
        catch(Exception e)
        {
            Compatibility.Error("SupplyItem",id,e);
            if(id==JapaneseGroundPolicy.Type97Magazine)return null;
            try{return ItemsDatabase.GetPropPrefabCached(Donor(id));}
            catch(Exception fallback){Compatibility.Error("SupplyItem.native-donor",id,fallback);return null;}
        }
    }
    private static bool GetVirtualPrefab(VirtualItem __instance,ref ItemObject __result)
    {
        if(!IsRear(__instance.item_id)||Foreign(__instance.item_id))return true;
        __result=SafePrefab(__instance.item_id)?.GetComponent<Magazine>()!;return false;
    }
    private static bool GetVirtualCapacity(VirtualMagazineItem __instance,ref int __result)
    {
        if(!IsRear(__instance.item_id)||Foreign(__instance.item_id))return true;
        __result=Capacity(__instance.item_id);return false;
    }
    private static bool GetPrefab(string __0,ref GameObject __result)
    {
        if(!IsRear(__0)||Foreign(__0))return true;
        __result=SafePrefab(__0)!;return false;
    }
    private static bool GetItem(string __0,ref ItemObject __result)
    {
        if(!IsRear(__0)||Foreign(__0))return true;
        __result=SafePrefab(__0)?.GetComponent<Magazine>()!;return false;
    }
    private static bool LoadAsync(string __0,Il2CppSystem.Action<UnityEngine.Object> __1,ref Il2CppSystem.Collections.IEnumerator __result)
    {
        if(!IsRear(__0)||Foreign(__0))return true;
        string id=__0;bool completed=false;
        void Complete(UnityEngine.Object? source)
        {
            if(completed)return;completed=true;
            try{__1?.Invoke((SafePrefab(id)??(id==JapaneseGroundPolicy.Type97Magazine?null:source))!);}
            catch(Exception e){Compatibility.Error("SupplyItem.callback",id,e);}
        }
        try{__result=ItemsDatabase.LoadAndCachePropAsync(Donor(id),DelegateSupport.ConvertDelegate<Il2CppSystem.Action<UnityEngine.Object>>((Action<UnityEngine.Object>)(source=>Complete(source))));}
        catch(Exception e){Compatibility.Error("SupplyItem.async",id,e);Complete(null);__result=Empty().WrapToIl2Cpp();}
        return false;
    }
    private static System.Collections.IEnumerator Empty(){yield break;}
    private static readonly HashSet<string> unavailable=new(StringComparer.Ordinal);
    internal static GameObject Ensure(string id)
    {
        if (!IsRear(id)) throw new ArgumentException("Unknown rear supply item");
        if(id==JapaneseGroundPolicy.Type97Magazine && !Type97Isolation.Ready)
            throw new InvalidOperationException("Type 97 magazine isolation unavailable");
        if(supplyHarmony==null)throw new MissingMethodException("Custom supply hooks unavailable; conversion declined");
        if (prefabs.TryGetValue(id, out var existing) && existing != null) return existing;
        if(!ItemsDatabase.Loaded)throw new InvalidOperationException("Supply database not ready; retry after loading");
        if(unavailable.Contains(id))throw new InvalidOperationException("Supply dependency blocked for this session: "+id);
        if(Foreign(id))throw new InvalidOperationException("Custom supply ID collision: "+id);
        if(!MappedResources.prefs.ContainsKey(Donor(id))){unavailable.Add(id);Compatibility.Report("SupplyItem",id,"MISSING","donor="+Donor(id)+";conversion not committed");throw new InvalidOperationException("Missing supply donor: "+Donor(id));}
        var donor = ItemsDatabase.GetPropPrefabCached(Donor(id));
        if (donor == null || donor.GetComponent<Magazine>() == null)
            {unavailable.Add(id);throw new InvalidOperationException("Supply donor has no Magazine: "+Donor(id));}
        if (id == Mg34SupplyPolicy.Item && donor.GetComponent<Magazine>().capacity != 250)
            throw new InvalidOperationException("MG34 donor capacity changed; expected250");
        if (root == null)
        {
            root = new GameObject("ER2_RearSupplyPrefabs"); root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(root);
        }
        var copy = UnityEngine.Object.Instantiate(donor, root.transform);
        try
        {
            // Parent remains inactive; activeSelf must be true so a native
            // inventory drop/spawn outside this parent creates a visible item.
            copy.SetActive(true); copy.name = id;
            var mag = copy.GetComponent<Magazine>();
            mag.item_id = id;
            if (id == OrdnanceSupply.BredaItem) { mag.compatibleAmmo = "ammo_20mm_fc_smod39"; mag.usedAmmoItem = null; }
            if (id is OrdnanceSupply.KwkItem or OrdnanceSupply.BredaItem or OrdnanceSupply.Qf36Item) mag.mass *= Capacity(id) / (float)donor.GetComponent<Magazine>().capacity;
            if (id == Hispano60) mag.mass *= 60f / donor.GetComponent<Magazine>().capacity;
            if (id is BesaSupplyPolicy.Item or ZbSupplyPolicy.Item)
            { mag.name = id == ZbSupplyPolicy.Item ? "ZB" : "Besa"; mag.compatibleAmmo = "ammo_792mm"; mag.usedAmmoItem = null; mag.socket = id == ZbSupplyPolicy.Item ? "errfo_zb" : "errfo_besa"; }
            if (id == MixedAAPolicy.Clip) { mag.name = "37mm M1"; mag.socket = "37MM_M1"; mag.mass *= 10f / donor.GetComponent<Magazine>().capacity; }
            if (id == Ub150) mag.name = "Berezin UB 12.7";
            if (id == Dshk50) { mag.name = "DShK"; mag.socket = "errfo_dshk"; }
            if (id == JapaneseGroundPolicy.Type97Magazine)
            { mag.name = "Type 97"; mag.compatibleAmmo = "ammo_770x58"; mag.usedAmmoItem = null; mag.socket = Type97Isolation.Socket; }
            if (id == Type3Supply.Strip)
            { mag.name = "Type 3"; mag.compatibleAmmo = JapaneseGroundPolicy.Loose65; mag.usedAmmoItem = null; mag.socket = "errfo_type3_strip"; }
            if (id == Type92Pan) { mag.name = "Type 92 7.7mm"; mag.compatibleAmmo = "ammo_770x58"; mag.usedAmmoItem = null; }
            if (id == Type89Drum) { mag.name = "Type 89 7.7mm"; mag.compatibleAmmo = "ammo_770x58"; mag.usedAmmoItem = null; mag.socket = "errfo_type89_rear"; mag.mass *= 90f / donor.GetComponent<Magazine>().capacity; }
            // capacity is the serialized/native supply divisor; mag_capacity
            // is a separate runtime ProtectedInt used by fullness/reload paths.
            // Updating either alone leaves a mismatched donor value in the other.
            mag.capacity = Capacity(id); mag.mag_capacity = new ProtectedInt(Capacity(id));
            mag.currentAmmo = new ProtectedInt(Capacity(id));
            // compatibleAmmo identifies loose cartridges for GetAmmoItem,
            // not the supply-unit ID. Keep ammo_792mm so bullet resolution
            // cannot recurse into this Magazine. Turret reload selects item_id.
            var originalProp = MappedResources.prefs[Donor(id)];
            var prop = new PropData(originalProp.prefab_name, id == Type3Supply.Strip ? "Type 3" : id == MixedAAPolicy.Clip ? "37mm M1" : id == Dshk50 ? "DShK" : id == ZbSupplyPolicy.Item ? "ZB" : id == BesaSupplyPolicy.Item ? "Besa" : id == Ub150 ? "Berezin UB 12.7" : id == Type92Pan ? "Type 92 7.7mm" : id == Type89Drum ? "Type 89 7.7mm" : id == JapaneseGroundPolicy.Type97Magazine ? "Type 97" : originalProp.name, originalProp.propType,
                originalProp.dlc, originalProp.settedAssetBundleName, originalProp.settedAssetBundleFolder, originalProp.mod_id);
            // Native PropData.A formats the proper designation using the donor's
            // localized belt/magazine template. Native GetName then adds fullness.
            prop.translation_id = originalProp.translation_id; prop.category = originalProp.category;
            if (id is MixedAAPolicy.Clip or Type3Supply.Strip) prop.translation_id = "clip_for";
            if (id is Dshk50 or BesaSupplyPolicy.Item or ZbSupplyPolicy.Item) prop.translation_id = "ammo_belt_for";
            prop.spawn_distance = originalProp.spawn_distance; prop.shiftAdjust = originalProp.shiftAdjust;
            // Publish only after the complete native Magazine exists.
            // Native item prefabs are in prefs, not the separate ScriptableObject
            // table objs. There is no mg42_mag entry in that second table.
            MappedResources.prefs[id] = prop;
            prefabs[id] = copy;
            return copy;
        }
        catch { UnityEngine.Object.Destroy(copy); throw; }
    }
    internal static void Prepare(P51VolleyState state)
    {
        string id = state.Spec.Ammo;
        if (!IsRear(id)) return;
        var w = state.Weapon;
        Ensure(id);
        var nativeData=w.data??throw new InvalidOperationException("Rear supply has no weapon data");
        var initial=w.ammos;if(initial==null||initial.Length==0)initial=nativeData.ammos;
        if(initial==null||initial.Length!=1||(initial[0].bullet_id!=WeaponDonor(id)&&initial[0].bullet_id!=id))throw new InvalidOperationException("Rear supply baseline differs: "+id);
        if (!copies.TryGetValue(w.Pointer, out var snapshot))
        {
            var data = UnityEngine.Object.Instantiate(nativeData);
            data.name = nativeData.name;
            snapshot = (w, nativeData, data); copies.Add(w.Pointer, snapshot);
            w.data = data;
        }
        var source = w.ammos;
        if (source == null || source.Length == 0) source = snapshot.Original.ammos;
        if (source == null || source.Length != 1 || (source[0].bullet_id != WeaponDonor(id) && source[0].bullet_id != id))
            throw new InvalidOperationException("Rear supply baseline differs");
        var old = source[0]; bool conversion = !state.MagazineConverted;
        var ammo = new TurretWeaponBullet { bullet_id = id,
            start_ammo_count = state.Spec.ReserveRounds + (conversion || w.loadedAmmoCount <= 0 ? Capacity(id) * (id == Hispano60 ? 2 : 1) : 0),
            totalStoredAmmo = conversion ? 0 : old.totalStoredAmmo,
            usedBulletData_cache = Ensure(id).GetComponent<Magazine>().GetBulletData() };
        snapshot.Copy.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { ammo });
        w.data = snapshot.Copy; w.ammos = snapshot.Copy.ammos;
        w.maxAmmoCount = checked((short)Capacity(id));
        ApplyCapacity(w);
        if (conversion)
        {
            // Native initial Reload loads the new unit and charges inventory.
            w.loadedAmmoCount = 0; w.loadedAmmo_id = 0;
            var inventory = state.Vehicle?.GetInventory()?.inventory;
            if (inventory != null)
                foreach (var item in inventory.items.ToArray())
                    if (item.item_id == WeaponDonor(id)) inventory.RemoveVirtualItem(item);
        }
        state.MagazineConverted = true;
        // The shared Hispano cartridge remains 840 for aircraft. Rebind the
        // Crusader's scoped 831 profile after rebuilding its 60-round magazines.
        if (id == Hispano60) GroundWeaponData.PrepareShot(state.Gun, w);
    }
    internal static void Remove(TurretWeapon weapon)
    {
        if (!copies.Remove(weapon.Pointer, out var snapshot)) return;
        if (weapon != null) { weapon.data = snapshot.Original; weapon.ammos = snapshot.Original.ammos; }
        if (snapshot.Copy != null) UnityEngine.Object.Destroy(snapshot.Copy);
    }
    internal static void Clear()
    {
        supplyHarmony?.UnpatchSelf();supplyHarmony=null;
        foreach (var snapshot in copies.Values.ToArray()) Remove(snapshot.Weapon);
        foreach (string id in prefabs.Keys)
        { MappedResources.prefs.Remove(id); }
        prefabs.Clear();unavailable.Clear();
        if (root != null) UnityEngine.Object.Destroy(root);
        root = null;
    }
}
