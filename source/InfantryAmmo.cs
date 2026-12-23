using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class InfantryAmmo
{
    private static readonly Dictionary<string, Loadout> cache = new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr, string> identities = new();
    private static readonly HashSet<IntPtr> crewOnly = new(),owned = new();
    private static readonly HashSet<string> loggedSupply = new(StringComparer.Ordinal);
    private static int archiveCount = -1,squadCount = -1;
    private static IntPtr archiveIdentity,squadIdentity;
    
    private static bool enabled;
    internal static void Initialize()
    {
        enabled = true;
        Compatibility.Report("InfantryAmmo", "scope", "READY", "infantry and heroes; faction minimum rules plus exact Bren/BAR/JLMG/ZB26/FM24-29/MP40/FG42/SIG1920/bazooka allocations; crews excluded; spawn-time copies only");
    }
    internal static void Clear()
    { enabled = false; cache.Clear(); identities.Clear(); crewOnly.Clear(); owned.Clear(); loggedSupply.Clear(); archiveCount = squadCount = -1;
      archiveIdentity=squadIdentity=IntPtr.Zero; }

    internal static void WarmIndex(){if(enabled)IndexOriginals();}
    // Our own archive mutations have known identities and roles. Do not invalidate
    // the entire native archive for every generated gunner/vehicle crew kit.
    internal static void RegisterOriginal(string id,Loadout kit,bool crew)
    {
        var loads=LoadoutsArchive.loadouts;var squads=SquadsArchive.squads;
        bool current=archiveIdentity==loads.Pointer&&squadIdentity==squads.Pointer
            &&archiveCount==loads.Count-1&&squadCount==squads.Count;
        identities[kit.Pointer]=id;if(crew)crewOnly.Add(kit.Pointer);else crewOnly.Remove(kit.Pointer);
        if(current)archiveCount++;    }
    internal static void UnregisterOriginal(Loadout kit)
    {
        var loads=LoadoutsArchive.loadouts;var squads=SquadsArchive.squads;
        bool current=archiveIdentity==loads.Pointer&&squadIdentity==squads.Pointer
            &&archiveCount==loads.Count+1&&squadCount==squads.Count;
        identities.Remove(kit.Pointer);crewOnly.Remove(kit.Pointer);
        if(current)archiveCount--;    }
    

    internal static Loadout Apply(Loadout source, string faction)
    {
        if (!enabled || source == null || owned.Contains(source.Pointer)) return source!;
        var nation = InfantryAmmoPolicy.Country(faction);
        string label = source.loadout_name_id ?? "";
        if (InfantryAmmoPolicy.ExcludedRole(label)) return source;
        string identity = label;
        try
        {
            var original = source.inventory_items?.ToArray();
            if (original == null || original.Length > 512) return source;
            bool addAmmoBox = InfantryMachineGunnerPolicy.NeedsAmmoBox(label, original)
                && MappedResources.prefs.TryGetValue(InfantryMachineGunnerPolicy.AmmoBox, out var crate)
                && crate != null && crate.propType == PropData.PropType.items;
            if (!addAmmoBox && !original.Any(id => InfantryAmmoPolicy.Relevant(nation, id))) return source;
            IndexOriginals();
            if (crewOnly.Contains(source.Pointer)) return source;
            if (identities.TryGetValue(source.Pointer, out var id)) identity = id;
            if (identity.StartsWith("errfo_vehiclecrew_", StringComparison.Ordinal)) return source;
            bool radio = nation == InfantryAmmoPolicy.Nation.US && original.Any(x => x is "m1_carbine" or "m1a1_carbine")
                && (label == "loadout_radioman" || original.Any(IsRadio));
            bool lateSoviet = false;
            if (nation == InfantryAmmoPolicy.Nation.Soviet && original.Contains("ppsh41"))
            {
                var battle = MatchData.data?.loadedBattle?.GetBattleData();
                lateSoviet = battle != null && InfantryAmmoPolicy.LateSoviet(battle.year, battle.Map?.map_ingame.ToString() ?? "");
            }
            string key = source.Pointer + "|" + nation + "|" + radio + "|" + lateSoviet + "|" + addAmmoBox
                + "|" + label + "|" + string.Join("\u001f", original);
            if (cache.TryGetValue(key, out var cached)) return cached;
            var supply = original;
            if (addAmmoBox)
            {
                var issued = original.ToList();
                InfantryMachineGunnerPolicy.AddAmmoBox(issued, InfantryMachineGunners.IsClothing);
                supply = issued.ToArray();
            }
            var planned = InfantryAmmoPolicy.Build(nation, supply, radio, lateSoviet);
            if (planned.SequenceEqual(original))
            { if (cache.Count < 2048) cache.Add(key, source); return source; }
            foreach (string gun in original.Where(id => InfantryAmmoPolicy.Relevant(nation, id)).Distinct())
                RequireCategory(gun, PropData.PropType.weapons);
            foreach (string item in planned.Except(original).Concat(planned.GroupBy(x => x)
                .Where(g => g.Count() > original.Count(x => x == g.Key)).Select(g => g.Key)).Distinct())
            {
                if (item == InfantryMachineGunnerPolicy.AmmoBox) continue;
                RequireCategory(item, PropData.PropType.ammo);
                if (TryLoaded(item, out var prefab))
                {
                    if (item == "bazooka_rocket")
                    {
                        var loose = prefab.GetComponent<AmmoItem>();
                        if (loose == null || loose.maxStack != 1)
                            throw new InvalidOperationException("rocket allocation unit changed: " + item);
                    }
                    else
                    {
                        var magazine = prefab.GetComponent<Magazine>();
                        if (magazine == null || !InfantryAmmoDefinitions.Capacities.TryGetValue(item, out int capacity)
                            || magazine.capacity != capacity)
                            throw new InvalidOperationException("magazine definition changed: " + item);
                    }
                }
            }
            var copy = new Loadout(label, new Il2CppStringArray(planned)) {
                icon = source.icon,
                meleeWeapons = source.meleeWeapons == null ? new Il2CppStringArray(0) : new Il2CppStringArray(source.meleeWeapons.ToArray())
            };
            if (cache.Count < 2048)
            {
                cache.Add(key, copy);
                owned.Add(copy.Pointer);
            }
            string changes = string.Join(",", original.Concat(planned).Distinct().Where(id => planned.Count(x => x == id) != original.Count(x => x == id))
                .Select(id => id + ":" + original.Count(x => x == id) + "->" + planned.Count(x => x == id)));
            Compatibility.Report("InfantryAmmo", faction + ":" + identity + ":late=" + lateSoviet, "APPLIED",
                changes + ";magazine counts include loaded;rockets are total allocation;PPSh loads drum;exact standards override older minimum rules");
            if (loggedSupply.Count < 128 && loggedSupply.Add(faction + "|" + identity + "|" + changes))
                Plugin.Logger.LogInfo($"INFANTRY EQUIPMENT LOADOUT: faction={faction};kit={identity};{changes};countsIncludeLoaded=true");
            return copy;
        }
        catch (Exception e) { Compatibility.Error("InfantryAmmo", faction + ":" + identity, e); return source; }
    }

    private static void RequireCategory(string id, PropData.PropType kind)
    {
        if (!MappedResources.prefs.TryGetValue(id, out var prop) || prop == null || prop.propType != kind)
            throw new InvalidOperationException("missing/changed equipment definition: " + id);
    }
    private static bool TryLoaded(string id, out GameObject prefab)
    {
        prefab = null!;
        if (!MappedResources.prefs.TryGetValue(id, out var prop) || prop == null || string.IsNullOrEmpty(prop.prefab_name)) return false;
        if (PrefabPool.prop_prefab_cache.TryGetValue(prop.prefab_name, out var pool) && pool != null && pool.HasReference)
        { prefab = pool.prefab_reference; return prefab != null; }
        return false;
    }
    private static bool IsRadio(string id)
    {
        // Use current loaded clothing flags without forcing any synchronous asset load.
        if (TryLoaded(id, out var prefab))
        {
            var clothing = prefab.GetComponent<ItemClothing>();
            if (clothing != null) return clothing.isRadio;
        }
        return InfantryAmmoDefinitions.Radios.Contains(id);
    }
    private static void IndexOriginals()
    {
        var loads = LoadoutsArchive.loadouts;
        var squads = SquadsArchive.squads;
        if (archiveIdentity==loads.Pointer&&squadIdentity==squads.Pointer
            &&archiveCount == loads.Count && squadCount == squads.Count) return;
        var infantry = new HashSet<string>(StringComparer.Ordinal);
        var crews = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in squads)
        {
            var target = row.Value.squadTypeLabel is "tank_crew" or "pilot_crew" or "artillery_crew" or "mortar_crew" ? crews : infantry;
            if (row.Value.loadouts != null) foreach (string id in row.Value.loadouts) target.Add(id);
        }
        identities.Clear(); crewOnly.Clear();
        foreach (var row in loads)
        {
            if (row.Value == null) continue;
            identities[row.Value.Pointer] = row.Key;
            if (crews.Contains(row.Key) && !infantry.Contains(row.Key)
                || row.Key.StartsWith("errfo_vehiclecrew_", StringComparison.Ordinal)) crewOnly.Add(row.Value.Pointer);
        }
        archiveCount = loads.Count; squadCount = squads.Count;
        archiveIdentity=loads.Pointer;squadIdentity=squads.Pointer;
        
    }
}

// Apply rules at the equipment iterator shared by player, AI, and scripted
// loadouts. The soldier's faction has been set before the native spawn reaches it.
[HarmonyPatch(typeof(Loadout._ApplyLoadoutTo_d__5), "MoveNext")]
internal static class InfantryAmmoSpawnPatch
{
    private static void Prefix(Loadout._ApplyLoadoutTo_d__5 __instance)
    {
        if (__instance.__1__state != 0) return;
        try
        {
            var original = __instance.__4__this;
            if (original == null || __instance.soldier == null) return;
            var planned = InfantryAmmo.Apply(original, __instance.soldier.faction ?? "");
            if (planned.Pointer != original.Pointer) __instance.__4__this = planned;
        }
        catch (Exception e) { Compatibility.Error("InfantryAmmo", "spawn", e); }
    }

    private static void Postfix(Loadout._ApplyLoadoutTo_d__5 __instance, bool __result)
    {
        if (__result) return;
        try { InfantryMachineGunners.ObserveEquippedGunner(__instance.soldier, __instance.__4__this); }
        catch (Exception e) { Compatibility.Error("InfantryMachineGunners", "equipment readback", e); }
    }
}
