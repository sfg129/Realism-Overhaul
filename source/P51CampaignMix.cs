using HarmonyLib;
using MissionEditorBattleData;

namespace ERRFO;

// Change runtime spawn slots, not shared mission data or individual respawns.
internal static class P51CampaignMix
{
    internal const string Target = "P51D20";
    private static IntPtr processed;
    internal static bool Eligible(BattleData? date) => date != null
        && (date.year > 1944 || date.year == 1944 && date.month >= MonthName.december);
    internal static bool Source(string? id) => id != null && AircraftVolleyPolicy.CanonicalPlane(id) == "P51";
    internal static bool ReplaceOrdinal(int ordinal) => ordinal > 0 && ordinal % 3 == 0;
    private static bool Editing => MatchData.data != null && MatchData.data.editorAction
        is MatchData.EditorAction.EditingMission or MatchData.EditorAction.EditingTerrain;

    internal static void Apply(BattleManager? manager)
    {
        if(manager == null || manager.isPreview || Editing || !Eligible(manager.battleData)
            || manager.phases == null || processed == manager.Pointer) return;
        if(!MappedResources.prefs.ContainsKey(Target))
        {Compatibility.Report("P51CampaignMix",Target,"MISSING","original P51D-5 spawn slots retained");return;}
        var edits = new List<(VehicleSpawner Slot,string Original)>();
        try
        {
            int candidates=0;
            foreach(var phase in manager.phases)
            {
                if(phase == null) continue;
                int ordinal=0;
                var seen=new HashSet<IntPtr>();
                foreach(var group in new[]{phase.alliedSpawns,phase.axisSpawns,phase.civilianSpawns})
                    if(group != null) foreach(var spawn in group)
                    {
                        if(spawn == null || !UsCrewPolicy.American(spawn.GetFaction()) || spawn.spawnOnVehicle == null) continue;
                        foreach(var vehicle in spawn.spawnOnVehicle)
                        {
                            if(vehicle == null || !seen.Add(vehicle.Pointer) || !Source(vehicle.vehiclePrefabID)) continue;
                            candidates++;
                            if(ReplaceOrdinal(++ordinal)) edits.Add((vehicle,vehicle.vehiclePrefabID));
                        }
                    }
            }
            foreach(var edit in edits)edit.Slot.vehiclePrefabID=Target;
            processed=manager.Pointer;
            if(edits.Count>0)Compatibility.Report("P51CampaignMix",manager.battleData.battle_id??"battle","APPLIED",
                $"US phase lists: {candidates} P51D-5 slots; {edits.Count} replaced with P51D-20; floor(count/3) per phase");
        }
        catch(Exception e)
        {
            foreach(var edit in edits)if(edit.Slot!=null)edit.Slot.vehiclePrefabID=edit.Original;
            Compatibility.Error("P51CampaignMix","runtime spawn list",e);
        }
    }

    internal static bool NeedsPreload(IBattle battle)
    {
        if(!Eligible(battle.GetBattleData()) || Editing) return false;
        var mission=battle.TryCast<MissionEditorBattle>();
        if(mission?.vphases == null) return false;
        foreach(var phase in mission.vphases)
        {
            if(phase?.unit_spawns == null)continue;
            var seen=new HashSet<IntPtr>();
            int count=0;
            foreach(var spawn in phase.unit_spawns)
            {
                if(spawn==null || !UsCrewPolicy.American(spawn.GetFaction()) || spawn.spawnOnVehicle==null)continue;
                foreach(var vehicle in spawn.spawnOnVehicle)
                    if(vehicle!=null && seen.Add(vehicle.Pointer) && Source(vehicle.vehicle_id) && ++count>=3)return true;
            }
        }
        return false;
    }
    internal static void Forget(BattleManager manager){if(processed==manager.Pointer)processed=IntPtr.Zero;}
    internal static void Clear()=>processed=IntPtr.Zero;
}

[HarmonyPatch(typeof(MissionEditorBattle),nameof(MissionEditorBattle.Unpack))]
internal static class P51CampaignUnpack
{
    private static void Postfix(BattleManager __result)=>P51CampaignMix.Apply(__result);
}

[HarmonyPatch(typeof(BattleManager),"Start")]
internal static class P51CampaignStart
{
    private static void Prefix(BattleManager __instance)=>P51CampaignMix.Apply(__instance);
}

[HarmonyPatch(typeof(BattleManager),"Awake")]
internal static class P51CampaignForget
{
    private static void Prefix(BattleManager __instance)=>P51CampaignMix.Forget(__instance);
}
