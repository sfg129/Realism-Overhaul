using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using AirborneIssue = ERRFO.InfantryMachineGunnerPolicy.AirborneIssue;

namespace ERRFO;

internal static class InfantryMachineGunners
{
    private const string LoadoutPrefix = "errfo_infantry_gunner_";
    private static readonly Dictionary<string, (string Id, Loadout Loadout)> added = new(StringComparer.Ordinal);
    private static readonly Dictionary<(IntPtr, string, string), (Il2CppStringArray Original, SquadData Result)> rosters = new();
    private static readonly HashSet<(int Phase, string Squad, string Result)> airborneReports = new();
    private static (IntPtr Manager, IntPtr Data) battle;
    private static int airbornePhase = -1;
    private static bool loggedMemberRoster;
    // Alternate only eligible extra gunners, across spawn points and phases.
    private static bool skipNextA4;
    internal static bool NextA4Skipped => skipNextA4;
    private static int nextId;

    // Exact closed dictionary/hash-set types from Apply. Local CLR-only data:
    // no native SquadData, loadout, prefab or spawn method is executed.
    internal static void WarmManagedCollections()
    {
        var key=(IntPtr.Zero,"","");
        var dictionary=new Dictionary<(IntPtr,string,string),(Il2CppStringArray Original,SquadData Result)>(1);
        dictionary.Add(key,default);dictionary.TryGetValue(key,out _);dictionary.Remove(key);
        var set=new HashSet<(int Phase,string Squad,string Result)>();
        set.Add((0,"",""));set.Contains((0,"",""));set.Remove((0,"",""));
    }

    internal static SquadData Apply(SquadData source, Vehicle? vehicle, string faction, SpawnManager? spawner,
        bool spawning, out (int Remove, int Insert)? airborneReplacement)
        => Apply(source, vehicle, faction, spawner, spawning, out airborneReplacement, out _);

    internal static SquadData Apply(SquadData source, Vehicle? vehicle, string faction, SpawnManager? spawner,
        bool spawning, out (int Remove, int Insert)? airborneReplacement, out bool orderedPreview, bool spawnMenu = false)
    {
        airborneReplacement = null;
        orderedPreview = false;
        if (source == null) return source!;
        var nation = InfantryAmmoPolicy.Country(faction);
        if (nation is not (InfantryAmmoPolicy.Nation.US or InfantryAmmoPolicy.Nation.British)) return source;
        var manager = BattleManager.instance;
        if (manager == null || manager.isPreview || MatchData.data?.editorAction
            is MatchData.EditorAction.EditingMission or MatchData.EditorAction.EditingTerrain) return source;
        var data = manager.battleData;
        var mission = (manager.Pointer, data?.Pointer ?? IntPtr.Zero);
        if (data == null || data.year <= 0)
            data = MatchData.data?.loadedBattle?.GetBattleData() ?? data;
        if (battle != mission)
        {
            battle = mission;
            marinePreviews.Clear();
            iwoBalance = iwoBars = iwoLaunchers = 0;
            iwoBattle = data?.battle_id is "ij_intro" or "ij_quarry" or "ij_suribachi" or "ij_airfieldedge"
                or "ij_airfieldno1" or "ij_airfieldno2" or "ij_motoyama" or "ij_382" or "ij_362a"
                or "ij_362b" or "ij_362c" or "ij_meatgrinder" or "ij_turkey" or "ij_nightattack"
                or "ij_cushmans" or "ij_bloodygorge" or "ij_finalcharge";
            skipNextA4 = false;
            rosters.Clear();
            airborneReports.Clear();
            InfantrySquadSpawn.Clear();
            ResetAirbornePhase(-1);
        }
        var custom = source.TryCast<CustomSquad>();
        string squadId = spawner?.squad_id ?? "";
        string squadName = custom?.squad_name_private ?? source.squadName;
        string airborneId = string.IsNullOrEmpty(squadId) ? custom?.squad_id ?? "" : squadId;
        string squadType = source.squadCode_id;
        // Landing platoons include infantry on LVTs. Use the actual squad ID,
        // not the presence of a vehicle or an infantry label on a jeep crew.
        if (iwoBattle && nation == InfantryAmmoPolicy.Nation.US && custom == null && IsMarineTeam(squadId))
        {
            var currentSpawn = InfantrySquadSpawn.Current;
            bool player = spawning && currentSpawn?.Player != null && currentSpawn.Spawner == spawner!.Pointer;
            var team = MarineRoster(source, spawning, spawnMenu, player, spawner!, manager.currentPhaseNum);
            // An unchanged turn must also be pinned. GetSquadData runs again
            // for each member, sometimes interleaved with another squad.
            if (spawning && InfantrySquadSpawn.Current is { } current && current.Spawner == spawner?.Pointer)
                current.Roster = team;
            return team;
        }
        bool identifiedAirborne = nation == InfantryAmmoPolicy.Nation.US
            && InfantryMachineGunnerPolicy.IdentifiesAirborne(squadType, airborneId, squadName);
        if (!InfantryMachineGunnerPolicy.Eligible(nation, faction, squadType)
            && !(string.IsNullOrEmpty(squadType) && identifiedAirborne)) return source;

        // Jeep detachments use custom infantry labels for vehicle crew.
        // C-47 passengers, including the scripted Normandy squads, are infantry.
        bool airborneTransport = IsAirborneTransport(vehicle?.name_id)
            || UsesAirborneTransport(spawner) && (vehicle == null || vehicle.TryCast<VehiclePlane>() != null);
        bool customVehicleCrew = custom != null && (vehicle != null || spawner?.spawnOnVehicle?.Length > 0);
        if (!airborneTransport && (customVehicleCrew || vehicle != null && !IsTroopTransport(vehicle)))
        {
            if (spawning && identifiedAirborne)
                ReportAirborne(manager, data, airborneId, "vehicle-excluded", "vehicle=" + vehicle?.name_id);
            return source;
        }
        var ids = source.loadouts;
        if (custom == null && ids == null) return source;
        var key = (ids?.Pointer ?? IntPtr.Zero, squadId, faction);
        if (custom == null && rosters.TryGetValue(key, out var cached)) return cached.Result;

        var result = Build(source, ids, custom, squadId, nation, manager, data, spawner, spawning, out airborneReplacement);
        // Both A4 turns use the same slot order even if another squad
        // spawns between the preview and the player's actual spawn.
        // Scripted squads without a spawn-point preview still remap below.
        orderedPreview = spawner != null && airborneReplacement.HasValue;
        if (custom == null && ids != null && result != null && airborneReplacement == null && rosters.Count < 1024)
            rosters.TryAdd(key, (ids, result));
        return result ?? source;
    }

    private static bool iwoBattle;
    private static int iwoBalance, iwoBars, iwoLaunchers;
    private const string Launcher = "bazooka_m9a1", Rocket = "bazooka_rocket";

    private static bool IsMarineTeam(string id) => id is
        "usmc_1945_rifle" or "usmc_1945_rifle_landing" or "usa_marines_kwaj_rifle_landing"
        or "usmc_1945_assault" or "usmc_1945_assault_landing"
        or "usmc_1945_flamethrower" or "usmc_1945_flamethrower_landing"
        or "usmc_1945_scoutsniper" or "usmc_1945_scoutsniper_landing"
        or "usmc_1945_engineer_AT" or "usmc_1945_engineer_AT_landing"
        or "usmc_1945_HeavyMG" or "usmc_1945_HeavyMG_landing";

    // Only the newly issued Iwo launcher kit reaches this method. Both
    // preview and live squad copies use the same four grenades.
    internal static void ReplaceMarineThrowables(List<string> items)
    {
        items.RemoveAll(x => x is "grenade_usa" or "grenade_usa_y" or "smokegrenade_usa"
            or "smokegrenade_usa_m18" or "grenade_usa_mk3a1" or "tnt" or "m37_satchel_charge" or "tankmine");
        items.AddRange(new[]{"smokegrenade_usa","smokegrenade_usa","grenade_usa","grenade_usa"});
    }

    private static bool CanCarry(InfantryMachineGunnerPolicy.Member m)
    {
        if (m.Role != "loadout_rifleman" || !(m.Id.StartsWith("usmc_1945_rifleman", StringComparison.Ordinal)
            || m.Id == "usa_kwaj_marine_rifleman_landing")) return false;
        int rifles = 0, tools = 0;
        foreach (string item in m.Items)
        {
            if (item is "garand" or "m1_carbine") { rifles++; continue; }
            if (item is "bayonet_us_long" or "bayonet_us_bakelite" or "ammo_30_06" or "carbine_mag10"
                or "grenade_usa" or "bandages" or "tuna_can") continue;
            // Accept the stock outfits independently of clothing category aliases.
            if (item is "us_marine_uniform_1" or "us_marine_uniform_1_roll"
                or "usa_jfak_m23_belt_gear" or "usa_jfak_m36_crb_belt_gear" or "us_marine_gear_1a"
                or "us_marine_gear_4a" or "us_marine_gear_5a" or "usa_marine_helmet_1"
                or "usa_marine_helmet_1b_loose" or "usa_marine_helmet_1b_hbt_cap") continue;
            if (item is "tnt" or "m37_satchel_charge" or "tankmine" || item.StartsWith("toolbox_", StringComparison.Ordinal))
            { tools++; continue; }
            // Stock marine kits only. An unknown additional weapon or charge
            // must disqualify the slot, even if a mod labels it as an item.
            if (!IsClothing(item)) return false;
        }
        return rifles == 1 && tools <= 1;
    }

    // Only RespawnPanel previews can bind a choice. Background GetSquadData
    // calls and AI spawns must neither replace nor consume the displayed slot.
    private readonly record struct MarinePreview(int Phase, string Squad, int Slot, string? Rifle);
    private static readonly Dictionary<IntPtr, MarinePreview> marinePreviews = new();

    private static SquadData MarineRoster(SquadData source, bool spawning, bool spawnMenu, bool player,
        SpawnManager point, int phase)
    {
        MarinePreview shown = default;
        bool pinned = player && marinePreviews.TryGetValue(point.Pointer, out shown)
            && shown.Phase == phase && shown.Squad == point.squad_id;
        if (player) marinePreviews.Clear();
        else if (spawnMenu) marinePreviews.Remove(point.Pointer);
        var members = ReadMembers(source.loadouts, null);
        if (members == null) return source;
        int lastGunner = Array.FindLastIndex(members, m => m.Role == InfantryMachineGunnerPolicy.Gunner);
        if (lastGunner < 0) return source;
        int bars = members.Sum(m => m.Items.Count(id => id is "bar" or "bar_converted" or "bar_1918"));
        int native = members.Sum(m => m.Items.Count(id => id == Launcher));
        // One credit per BAR, two credits per launcher, including stock AT.
        // Keep surplus stock launchers in the balance across phases.
        int balance = iwoBalance + bars - 2 * native;
        var roster = source;
        int displayedSlot = -1;
        // AI can spawn between expanding the roster and clicking a button.
        // Honor the last displayed choice, charging the live balance only once.
        if ((pinned ? shown.Slot >= 0 : balance >= 2) && native == 0 && HasType(Launcher, PropData.PropType.weapons)
            && HasType(Rocket, PropData.PropType.ammo))
        {
            int slot = pinned ? shown.Slot : Array.FindIndex(members, lastGunner + 1, CanCarry);
            if (slot > lastGunner && slot < members.Length
                && (!pinned || (members[slot].Id == shown.Rifle && CanCarry(members[slot])))
                && Lookup(members[slot].Id) is { } donor)
            {
                var items = members[slot].Items.ToList();
                int at = items.FindLastIndex(x => x is "ammo_30_06" or "carbine_mag10" or "garand" or "m1_carbine") + 1;
                items.Insert(at, Launcher);
                ReplaceMarineThrowables(items);
                var issued = InfantryAmmoPolicy.Build(InfantryAmmoPolicy.Nation.US, items.ToArray(), false);
                string? id;
                if (spawnMenu)
                {
                    // The native panel localizes the loadout role and looks up the
                    // first weapon icon. Only the UI copy puts the launcher first.
                    const string atKit = "usmc_1945_at_unit";
                    var gunner = Lookup(atKit);
                    if (gunner == null || gunner.loadout_name_id != "loadout_AT") return source;
                    var display = issued.OrderBy(x => x == Launcher ? 0 : x == Rocket ? 1 : 2).ToArray();
                    id = RegisterLoadout(atKit, gunner, display, false);
                }
                else id = RegisterLoadout(members[slot].Id, donor, issued, true);
                if (id != null)
                {
                    var ids = members.Select(m => m.Id).ToArray();
                    ids[slot] = id;
                    roster = CrewSquadCopy.Create(source, ids);
                    displayedSlot = slot;
                    balance -= 2;
                }
            }
        }
        if (spawnMenu)
            marinePreviews[point.Pointer] = new(phase, point.squad_id, displayedSlot,
                displayedSlot < 0 ? null : members[displayedSlot].Id);
        if (spawning) iwoBalance = balance;
        return roster;
    }

    private static SquadData? Build(SquadData source, Il2CppStringArray? ids, CustomSquad? custom,
        string squadId, InfantryAmmoPolicy.Nation nation, BattleManager manager, BattleData? data, SpawnManager? spawner, bool spawning,
        out (int Remove, int Insert)? airborneReplacement)
    {
        airborneReplacement = null;
        string airborneId = !string.IsNullOrEmpty(squadId) ? squadId : custom?.squad_id ?? "";
        var members = ReadMembers(ids, custom);
        if (members == null) return null;
        int year = data?.year ?? 0,month = data == null ? 0 : (int)data.month,day = data?.day ?? 0;
        var issue = InfantryMachineGunnerPolicy.Airborne(nation, data?.battle_id, year, month, day, source.squadCode_id, airborneId,
            custom?.squad_name_private ?? source.squadName, members, out bool explicitAirborne);
        bool useM1919A4 = issue == AirborneIssue.M1919A4;
        bool beltGunner = issue is AirborneIssue.M1919A4 or AirborneIssue.M1919A6;
        bool airborneIssue = issue != AirborneIssue.Standard;
        if (nation == InfantryAmmoPolicy.Nation.US && (airborneIssue || explicitAirborne))
        {
            int phase = Math.Max(0, manager.currentPhaseNum);
            if (airbornePhase != phase) ResetAirbornePhase(phase);
        }
        if (useM1919A4 && spawning)
            ReportAirborne(manager, data, airborneId, "roster", $"type={source.squadCode_id};members={members.Length}");
        if (useM1919A4 && explicitAirborne && members.Any(member => member.Items.Contains(InfantryMachineGunnerPolicy.M1919A6)))
            return ConvertAirborneM1919(source, custom, members);

        // A game update can fill a roster slot before this hook runs. Read
        // the live inventory of every member, including non-gunner roles.
        var slots = FindReplacement(members, custom, nation, issue == AirborneIssue.Bar);
        if (slots == null)
        {
            if (useM1919A4 && spawning)
                ReportAirborne(manager, data, airborneId, "no-replacement-slot", "");
            return null;
        }
        var leader = members.First(member => member.Role == "loadout_squadleader");
        var rifle = members[slots.Value.Remove];
        InfantryMachineGunnerPolicy.Template template = issue switch
        {
            AirborneIssue.M1919A4 => new("usa_paratrooper_gunner", RetainRiflemanClothing: true),
            AirborneIssue.Bar => new("usa_infantry_win_gunner_c", RetainRiflemanClothing: true),
            AirborneIssue.M1919A6 => new("usa_infantry_win_gunner_heavy_c", RetainRiflemanClothing: true),
            _ => InfantryMachineGunnerPolicy.Choose(nation, squadId, leader, rifle, year)
        };
        var donor = Lookup(template.Kit);
        if (donor?.inventory_items == null || donor.loadout_name_id != InfantryMachineGunnerPolicy.Gunner)
        {
            if (useM1919A4)
                ReportAirborne(manager, data, airborneId, "missing-donor", "kit=" + template.Kit);
            return null;
        }
        var items = donor.inventory_items.ToArray().ToList();
        if (template.Bar is string bar)
        {
            // The airborne M1919 loadout supplies clothing and field gear.
            // BAR ammunition and bipod are taken from the BAR family.
            items.RemoveAll(item => InfantryMachineGunnerPolicy.IsM1919(item) || InfantryMachineGunnerPolicy.IsBarOrBren(item)
                || item is "bipod_m1919" or "browning_30cal_belt" or "bar_mag20" or "bipod_bar");
            items.InsertRange(0, new[] { bar, "bipod_bar", "bar_mag20" });
        }
        if (template.RetainRiflemanClothing)
        {
            foreach (var category in new[] { PropData.Category.Uniform, PropData.Category.Headgear })
            {
                string? original = rifle.Items.FirstOrDefault(item => IsCategory(item, category));
                int index = items.FindIndex(item => IsCategory(item, category));
                if (original != null && index >= 0) items[index] = original;
            }
        }
        string? weapon = beltGunner ? items.FirstOrDefault(item => item == (useM1919A4
                ? InfantryMachineGunnerPolicy.M1919A4 : InfantryMachineGunnerPolicy.M1919A6))
            : items.FirstOrDefault(InfantryMachineGunnerPolicy.IsBarOrBren);
        string ammo = beltGunner ? InfantryMachineGunnerPolicy.M1919Belt
            : nation == InfantryAmmoPolicy.Nation.US ? "bar_mag20" : "bren_mag30";
        if (weapon == null || !HasType(weapon, PropData.PropType.weapons) || !HasType(ammo, PropData.PropType.ammo)
            || (beltGunner ? !items.Contains(ammo) : (nation == InfantryAmmoPolicy.Nation.US
                ? weapon is not ("bar" or "bar_1918" or "bar_converted") : weapon is not ("bren" or "bren_mk2")))
            || !HasType(InfantryMachineGunnerPolicy.AmmoBox, PropData.PropType.items))
        {
            if (useM1919A4)
                ReportAirborne(manager, data, airborneId, "invalid-gunner-equipment", $"weapon={weapon};ammo={ammo}");
            return null;
        }
        if (!items.Contains(InfantryMachineGunnerPolicy.AmmoBox)) InfantryMachineGunnerPolicy.AddAmmoBox(items, IsClothing);
        var inventory = InfantryAmmoPolicy.Build(nation, items.ToArray(), false);

        // Native A4 and A6 conversions above are never extra allocations.
        // On alternate turns retain the rifleman in the displayed slot. A
        // fresh roster pins even this turn through all member coroutines.
        bool keepRifle = useM1919A4 && skipNextA4;
        SquadData? copy;
        if (custom != null)
        {
            copy = keepRifle ? CopyOrdered(custom, custom.members[slots.Value.Remove], slots.Value)
                : CopyCustom(custom, inventory, weapon, slots.Value);
            if (copy == null) return null;
        }
        else
        {
            string? gunner = keepRifle ? rifle.Id : RegisterLoadout(template.Kit, donor, inventory, template.Bar == null);
            if (gunner == null) return null;
            var ordered = MoveMember(members.Select(member => member.Id), gunner, slots.Value);
            copy = CrewSquadCopy.Create(source, ordered);
        }
        if (airborneIssue)
        {
            if (copy == null) return null;
            airborneReplacement = slots;
            if (useM1919A4 && spawning) skipNextA4 = !skipNextA4;
            if (keepRifle) return copy;
            if (spawning) ReportAirborne(manager, data, airborneId, "assigned-roster", $"weapon={weapon};insert={slots.Value.Insert}");
        }
        Report(custom?.squad_id ?? (string.IsNullOrEmpty(squadId) ? leader.Id : squadId), template.Kit, weapon);
        return copy;
    }

    private static void ResetAirbornePhase(int phase)
    {
        airbornePhase = phase;
        loggedMemberRoster = false;
    }

    private static InfantryMachineGunnerPolicy.Member[]? ReadMembers(Il2CppStringArray? ids, CustomSquad? custom)
    {
        int count = custom?.members?.Length ?? ids?.Length ?? 0;
        if (count is < 2 or > 32) return null;
        var members = new InfantryMachineGunnerPolicy.Member[count];
        for (int i = 0; i < count; i++)
        {
            string id = custom == null ? ids![i] : "";
            var kit = custom == null ? Lookup(id) : custom.GetLoadout(i);
            if (kit?.inventory_items == null) return null;
            members[i] = new(id, kit.loadout_name_id, kit.inventory_items.ToArray());
        }
        return members;
    }

    private static (int Remove, int Insert)? FindReplacement(InfantryMachineGunnerPolicy.Member[] members,
        CustomSquad? custom, InfantryAmmoPolicy.Nation nation, bool followingM1919 = false)
    {
        var slots = InfantryMachineGunnerPolicy.FindSlots(members, followingM1919);
        if (slots == null) return null;
        var rifle = members[slots.Value.Remove];
        if (custom != null) return ClothingMatches(nation, rifle.Items) ? slots : null;
        var leader = members.First(member => member.Role == "loadout_squadleader");
        return InfantryMachineGunnerPolicy.MatchesNation(nation, leader.Id)
            && InfantryMachineGunnerPolicy.MatchesNation(nation, rifle.Id) ? slots : null;
    }

    private static SquadData? ConvertAirborneM1919(SquadData source, CustomSquad? custom,
        InfantryMachineGunnerPolicy.Member[] members)
    {
        const string a6 = InfantryMachineGunnerPolicy.M1919A6,a4 = InfantryMachineGunnerPolicy.M1919A4;
        if (!HasType(a4, PropData.PropType.weapons)) return null;
        if (custom == null)
        {
            var ids = members.Select(member => member.Id).ToArray();
            for (int i = 0; i < members.Length; i++)
            {
                var member = members[i];
                if (!member.Items.Contains(a6)) continue;
                var kit = Lookup(member.Id);
                if (kit == null) return null;
                string? converted = RegisterLoadout(member.Id, kit,
                    member.Items.Select(item => item == a6 ? a4 : item).ToArray(), keepIcon: false);
                if (converted == null) return null;
                ids[i] = converted;
            }
            return CrewSquadCopy.Create(source, ids);
        }

        var copy = custom.Duplicate();
        if (copy?.members == null || copy.members.Length != members.Length) return null;
        var convertedMembers = new Il2CppReferenceArray<CustomSquadMember>(members.Length);
        for (int i = 0; i < members.Length; i++)
        {
            var member = copy.members[i];
            if (members[i].Items.Contains(a6))
            {
                member = member.Duplicate();
                if (member == null) return null;
                if (member.weap1_id == a6) member.weap1_id = a4;
                if (member.weap2_id == a6) member.weap2_id = a4;
                var extras = member.otherItems_ids?.ToArray();
                if (extras?.Contains(a6) == true)
                    member.otherItems_ids = new Il2CppStringArray(extras.Select(item => item == a6 ? a4 : item).ToArray());
            }
            convertedMembers[i] = member;
        }
        copy.members = convertedMembers;
        return copy;
    }

    private static string? RegisterLoadout(string donorId, Loadout donor, string[] inventory, bool keepIcon)
    {
        string signature = donorId + "|" + string.Join("\u001f", inventory);
        if (added.TryGetValue(signature, out var existing)) return existing.Id;
        if (added.Count >= 128) return null;
        string id = LoadoutPrefix + ++nextId;
        var kit = new Loadout(donor.loadout_name_id, new Il2CppStringArray(inventory)) {
            meleeWeapons = donor.meleeWeapons,
            icon = keepIcon ? donor.icon : null
        };
        LoadoutsArchive.loadouts.Add(id, kit);
        InfantryAmmo.RegisterOriginal(id,kit,false);
        added.Add(signature, (id, kit));
        return id;
    }

    private static SquadData? CopyCustom(CustomSquad source, string[] inventory, string weapon, (int Remove, int Insert) slots)
    {
        var soldier = new CustomSquadMember {
            loadout_type = InfantryMachineGunnerPolicy.Gunner,
            uniform_id = inventory.FirstOrDefault(item => IsCategory(item, PropData.Category.Uniform)),
            vest_id = inventory.FirstOrDefault(item => IsCategory(item, PropData.Category.Vest)),
            headgear_id = inventory.FirstOrDefault(item => IsCategory(item, PropData.Category.Headgear)),
            weap1_id = weapon,
            weap1_bipod = inventory.FirstOrDefault(item => item is "bipod_bar" or "bipod_bren" or "bipod_bren_mk2" or "bipod_m1919"),
            weap2_id = inventory.FirstOrDefault(item => item != weapon && HasType(item, PropData.PropType.weapons))
        };
        var equipped = new[] { soldier.uniform_id, soldier.vest_id, soldier.headgear_id,
            soldier.weap1_id, soldier.weap1_bipod, soldier.weap2_id };
        soldier.otherItems_ids = new Il2CppStringArray(inventory.Where(item => !equipped.Contains(item)).ToArray());
        return CopyOrdered(source, soldier, slots);
    }

    private static SquadData? CopyOrdered(CustomSquad source, CustomSquadMember soldier, (int Remove, int Insert) slots)
    {
        var copy = source.Duplicate();
        if (copy?.members == null || copy.members.Length != source.members.Length) return null;
        var members = MoveMember(copy.members.ToArray(), soldier, slots);
        copy.members = new Il2CppReferenceArray<CustomSquadMember>(members.Length);
        for (int i = 0; i < members.Length; i++) copy.members[i] = members[i];
        return copy;
    }

    private static T[] MoveMember<T>(IEnumerable<T> original, T member, (int Remove, int Insert) slots)
    {
        var result = original.ToList();
        result.RemoveAt(slots.Remove);
        result.Insert(slots.Insert, member);
        return result.ToArray();
    }

    private static Loadout? Lookup(string? id) => !string.IsNullOrEmpty(id)
        && LoadoutsArchive.loadouts.TryGetValue(id, out var kit) ? kit : null;
    private static bool HasType(string id, PropData.PropType type) => MappedResources.prefs.TryGetValue(id, out var prop)
        && prop != null && prop.propType == type;
    private static bool IsCategory(string id, PropData.Category category) => MappedResources.prefs.TryGetValue(id, out var prop)
        && prop != null && prop.category == category;
    internal static bool IsClothing(string id) => MappedResources.prefs.TryGetValue(id, out var prop)
        && prop != null && prop.category is PropData.Category.Uniform or PropData.Category.Vest or PropData.Category.Headgear;
    private static bool IsTroopTransport(Vehicle vehicle)
    {
        if (vehicle.IsTransportVehicle()) return true;
        // The native transport flag primarily covers automatic landing
        // craft. These normal driveable transports also spawn rifle squads.
        string id = GroundWeaponPolicy.Normalize(vehicle.name_id ?? "");
        return id is "C47" or "C47US" or "M3HALFTRACK" or "BEDFORDMW" or "GMCCCKWCAGEMG" or "GMCCCKWOPENMG"
            or "LCVP" or "LCVPMGSVARIANT" or "LVT2" or "LVT2MGS" or "LVT4MGS" or "DUKWMG";
    }
    private static bool IsAirborneTransport(string? id) => GroundWeaponPolicy.Normalize(id ?? "") is "C47" or "C47US";
    private static bool UsesAirborneTransport(SpawnManager? spawner)
        => spawner?.spawnOnVehicle is { Length: > 0 } vehicles
            && vehicles.All(vehicle => vehicle != null && IsAirborneTransport(vehicle.vehiclePrefabID));
    internal static void ObserveMemberRoster(SquadData roster)
    {
        if (loggedMemberRoster || airbornePhase < 0) return;
        loggedMemberRoster = true;
        Plugin.Logger.LogInfo($"INFANTRY AIRBORNE MEMBER ROSTER: phase={airbornePhase};type={roster.squadCode_id}");
    }
    private static void ReportAirborne(BattleManager manager, BattleData? data, string squad, string result, string details)
    {
        int phase = Math.Max(0, manager.currentPhaseNum);
        if (airborneReports.Count < 96 && airborneReports.Add((phase, squad, result)))
            Plugin.Logger.LogInfo($"INFANTRY AIRBORNE: battle={data?.battle_id};phase={phase};squad={squad};result={result};{details}");
    }

    internal static void ObserveEquippedGunner(Soldier? soldier, Loadout? loadout)
    {
        // Count completed equipment, independently of the roster decisions.
        if (iwoBattle && soldier != null && loadout != null
            && loadout.loadout_name_id is "loadout_gunner" or "loadout_rifleman" or "loadout_AT"
            && InfantryAmmoPolicy.Country(soldier.faction) == InfantryAmmoPolicy.Nation.US
            && BattleManager.instance is { isPreview: false } bm && bm.Pointer == battle.Manager)
        {
            bool changed = false;
            for (int slot = 0; slot < 2; slot++)
                switch (soldier.GetHeldGun(slot)?.item_id)
                {
                    case "bar" or "bar_converted" or "bar_1918": iwoBars++; changed = true; break;
                    case Launcher: iwoLaunchers++; changed = true; break;
                }
            if (changed) Plugin.Logger.LogInfo($"IWO EQUIPPED: battle={bm.battleData?.battle_id};phase={bm.currentPhaseNum};BAR={iwoBars};M9A1={iwoLaunchers}");
        }
        if (soldier == null || loadout?.loadout_name_id != InfantryMachineGunnerPolicy.Gunner
            || loadout.inventory_items?.Contains(InfantryMachineGunnerPolicy.M1919A4) != true
            || InfantryAmmoPolicy.Country(soldier.faction) != InfantryAmmoPolicy.Nation.US
            || BattleManager.instance is not { } manager || manager.isPreview) return;
        bool equipped = soldier.GetHeldGun(0)?.item_id == InfantryMachineGunnerPolicy.M1919A4
            || soldier.GetHeldGun(1)?.item_id == InfantryMachineGunnerPolicy.M1919A4;
        ReportAirborne(manager, manager.battleData, "M1919A4", equipped ? "equipped" : "missing-after-equipping", "");
    }
    private static void Report(string squad, string kit, string weapon) =>
        Compatibility.Report("InfantryMachineGunners", squad, "APPLIED", "weapon=" + weapon + ";kit=" + kit);
    private static bool ClothingMatches(InfantryAmmoPolicy.Nation nation, string[] items)
        => items.Any(item => IsCategory(item, PropData.Category.Uniform) && (nation == InfantryAmmoPolicy.Nation.US
            ? item.StartsWith("us_", StringComparison.Ordinal) || item.StartsWith("usa_", StringComparison.Ordinal)
            : item.StartsWith("eng_", StringComparison.Ordinal) || item.StartsWith("can_", StringComparison.Ordinal)));

    internal static void Clear()
    {
        foreach (var gunner in added.Values)
            if (Lookup(gunner.Id)?.Pointer == gunner.Loadout.Pointer)
            {LoadoutsArchive.loadouts.Remove(gunner.Id);InfantryAmmo.UnregisterOriginal(gunner.Loadout);}
        added.Clear();
        rosters.Clear();
        airborneReports.Clear();
        InfantrySquadSpawn.Clear();
        battle = default;
        iwoBattle = false;
        marinePreviews.Clear();
        skipNextA4 = false;
        ResetAirbornePhase(-1);
    }
}

internal sealed class InfantrySquadSpawn
{
    private sealed record Pending(Il2CppSystem.Object Squad, Il2CppSystem.Object Member, InfantrySquadSpawn Selection);
    private static readonly Dictionary<IntPtr, Pending> pending = new();
    [ThreadStatic] internal static InfantrySquadSpawn? Current;
    internal IntPtr Spawner { get; }
    internal SpawnManager._SpawnPlayerWithSquad_d__41? Player { get; }
    internal SquadData? Roster;
    internal bool OrderedAirborne,Member;

    private InfantrySquadSpawn(IntPtr spawner, SpawnManager._SpawnPlayerWithSquad_d__41? player)
    {
        Spawner = spawner;
        Player = player;
    }

    // The squad coroutine reads the roster for sizing. Each yielded member
    // coroutine reads it again before equipping that soldier.
    internal static InfantrySquadSpawn? EnterSquad(Il2CppSystem.Object owner, int step, SpawnManager? manager,
        SpawnManager._SpawnPlayerWithSquad_d__41? player = null)
    {
        var previous = Current;
        if (pending.Remove(owner.Pointer, out var resume)) pending.Remove(resume.Member.Pointer);
        Current = step == 0 ? new(manager?.Pointer ?? IntPtr.Zero, player) : resume?.Selection;
        if (Current != null) Current.Member = false;
        return previous;
    }

    internal static void YieldMember(Il2CppSystem.Object owner, Il2CppSystem.Object? member)
    {
        if (Current is not { Roster: not null } selection || member == null) return;
        var next = new Pending(owner, member, selection);
        pending[owner.Pointer] = next;
        pending[member.Pointer] = next;
    }

    internal static InfantrySquadSpawn? EnterMember(Il2CppSystem.Object member)
    {
        var previous = Current;
        pending.Remove(member.Pointer, out var next);
        Current = next?.Selection;
        if (Current != null) Current.Member = true;
        return previous;
    }

    internal static void Clear() => pending.Clear();
}

[HarmonyPatch(typeof(SpawnManager._SpawnAISquad_d__45), "MoveNext")]
internal static class InfantryMachineGunnerAISpawn
{
    private static void Prefix(SpawnManager._SpawnAISquad_d__45 __instance, out InfantrySquadSpawn? __state)
        => __state = InfantrySquadSpawn.EnterSquad(__instance, __instance.__1__state, __instance.__4__this);
    private static void Postfix(SpawnManager._SpawnAISquad_d__45 __instance, bool __result)
    {
        if (__result) InfantrySquadSpawn.YieldMember(__instance, __instance.__2__current);
    }
    private static void Finalizer(InfantrySquadSpawn? __state) => InfantrySquadSpawn.Current = __state;
}

[HarmonyPatch(typeof(SpawnManager._SpawnPlayerWithSquad_d__41), "MoveNext")]
internal static class InfantryMachineGunnerPlayerSpawn
{
    private static void Prefix(SpawnManager._SpawnPlayerWithSquad_d__41 __instance, out InfantrySquadSpawn? __state)
        => __state = InfantrySquadSpawn.EnterSquad(__instance, __instance.__1__state, __instance.__4__this, __instance);
    private static void Postfix(SpawnManager._SpawnPlayerWithSquad_d__41 __instance, bool __result)
    {
        if (__result) InfantrySquadSpawn.YieldMember(__instance, __instance.__2__current);
    }
    private static void Finalizer(InfantrySquadSpawn? __state) => InfantrySquadSpawn.Current = __state;
}

[HarmonyPatch]
internal static class InfantryMachineGunnerMemberSpawn
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(SpawnManager._SpawnAI_d__31), "MoveNext");
        yield return AccessTools.Method(typeof(SpawnManager._SpawnUnit_d__36), "MoveNext");
    }

    private static void Prefix(Il2CppSystem.Object __instance, out InfantrySquadSpawn? __state)
        => __state = InfantrySquadSpawn.EnterMember(__instance);
    private static void Finalizer(InfantrySquadSpawn? __state) => InfantrySquadSpawn.Current = __state;
}

[HarmonyPatch(typeof(SpawnManager._SpawnPlayer_d__29), "MoveNext")]
internal static class InfantryMachineGunnerPlayerMemberSpawn
{
    private static void Prefix(SpawnManager._SpawnPlayer_d__29 __instance, out InfantrySquadSpawn? __state)
        => __state = InfantrySquadSpawn.EnterMember(__instance);
    private static void Postfix(SpawnManager._SpawnPlayer_d__29 __instance, bool __result)
    {
        // The player iterator itself yields SpawnUnit, where the member's
        // loadout is actually read.
        if (__result) InfantrySquadSpawn.YieldMember(__instance, __instance.__2__current);
    }
    private static void Finalizer(InfantrySquadSpawn? __state) => InfantrySquadSpawn.Current = __state;
}

[HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.GetSquadData))]
internal static class InfantryMachineGunnerRoster
{
    private static bool Prefix(SpawnManager __instance, ref SquadData __result)
    {
        var spawn = InfantrySquadSpawn.Current;
        if (spawn is not { Member: true, Roster: { } roster } || spawn.Spawner != __instance.Pointer) return true;
        __result = roster;
        if (spawn.OrderedAirborne) InfantryMachineGunners.ObserveMemberRoster(roster);
        return false;
    }

    private static void Postfix(SpawnManager __instance, Vehicle __0, ref SquadData __result)
    {
        try
        {
            var spawn = InfantrySquadSpawn.Current;
            bool spawning = spawn != null && spawn.Spawner == __instance.Pointer;
            if (spawning && spawn!.Roster is { } roster)
            {
                __result = roster;
                return;
            }
            if (__result == null) return;
            var original = __result;
            __result = InfantryMachineGunners.Apply(__result, __0, __instance.GetFaction(), __instance,
                spawning, out var replacement, out bool orderedPreview);
            if (spawning && __result.Pointer != original.Pointer)
            {
                spawn!.Roster = __result;
                spawn.OrderedAirborne = replacement.HasValue;
            }
            if (!orderedPreview && replacement is { } slots && spawn?.Player is { } player)
                player.loadoutID = InfantryMachineGunnerPolicy.MoveSelectedMember(player.loadoutID, slots);
        }
        catch (Exception e) { Compatibility.Error("InfantryMachineGunners", "roster", e); }
    }
}

[HarmonyPatch(typeof(RespawnPanel), nameof(RespawnPanel.GetResizedSquad))]
internal static class InfantryMachineGunnerSpawnPreview
{
    private static void Postfix(SpawnManager __1, Vehicle __2, ref SquadData __result)
    {
        if (__1 == null || __result == null) return;
        try
        {
            __result = InfantryMachineGunners.Apply(__result, __2, __1.GetFaction(), __1, false, out _, out _, spawnMenu: true);
        }
        catch (Exception e) { Compatibility.Error("InfantryMachineGunners", "spawn preview", e); }
    }
}

[HarmonyPatch(typeof(SpawnManager._SpawnAISquadGlobal_d__46), "MoveNext")]
internal static class InfantryMachineGunnerScripted
{
    private static void Prefix(SpawnManager._SpawnAISquadGlobal_d__46 __instance)
    {
        if (__instance.__1__state != 0 || __instance.sd == null) return;
        try
        {
            __instance.sd = InfantryMachineGunners.Apply(__instance.sd, __instance.spawnOnvehicle,
                __instance.faction_id, null, true, out var replacement);
            if (replacement is { } slots)
                __instance.player_pos = InfantryMachineGunnerPolicy.MoveSelectedMember(__instance.player_pos, slots);
        }
        catch (Exception e) { Compatibility.Error("InfantryMachineGunners", "scripted spawn", e); }
    }
}
