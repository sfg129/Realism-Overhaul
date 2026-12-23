using System.Collections;
using System.Diagnostics;

namespace ERRFO;

internal static class InventoryCampaignPreload
{
    private const int MaxNames=192;
    private static readonly long SliceTicks=Math.Max(1,Stopwatch.Frequency*2/1000);

    private static string[] Collect(IBattle battle)
    {
        var items=new List<string>();
        var seenItems=new HashSet<string>(StringComparer.Ordinal);
        var squads=new HashSet<string>(StringComparer.Ordinal);
        var loadouts=new HashSet<string>(StringComparer.Ordinal);
        var crewFactions=new HashSet<string>(StringComparer.Ordinal);
        var squadArchive=SquadsArchive.squads;
        var loadoutArchive=LoadoutsArchive.loadouts;
        int year=battle.GetBattleData()?.year??0;
        void Item(string? id)
        {
            if(items.Count<MaxNames&&!string.IsNullOrEmpty(id)&&seenItems.Add(id))items.Add(id);
        }
        void Squad(string? id)
        {
            if(items.Count>=MaxNames||string.IsNullOrEmpty(id)||!squads.Add(id)
                ||squadArchive==null||loadoutArchive==null||!squadArchive.TryGetValue(id,out var squad)||squad?.loadouts==null)return;
            foreach(var name in squad.loadouts)
            {
                if(items.Count>=MaxNames)break;
                if(string.IsNullOrEmpty(name)||!loadouts.Add(name)||!loadoutArchive.TryGetValue(name,out var kit)
                    ||kit?.inventory_items==null)continue;
                foreach(var item in kit.inventory_items)Item(item);
            }
        }
        void Custom(CustomSquad? squad)
        {
            if(squad?.members==null)return;
            foreach(var member in squad.members)
            {
                if(items.Count>=MaxNames)break;
                if(member==null)continue;
                Item(member.weap1_id);Item(member.weap2_id);
                if(member.otherItems_ids!=null)foreach(var item in member.otherItems_ids)Item(item);
            }
        }
        void CrewHints(string faction,bool crew)
        {
            if(!crew||items.Count>=MaxNames||string.IsNullOrEmpty(faction)||!crewFactions.Add(faction))return;
            foreach(var id in CampaignEquipmentPreload.AddedMagazineIds(faction,year,true))Item(id);
        }

        var editor=battle.TryCast<MissionEditorBattleData.MissionEditorBattle>();
        if(editor!=null)
        {
            if(editor.vphases!=null)foreach(var phase in editor.vphases)
                if(phase?.unit_spawns!=null)foreach(var spawn in phase.unit_spawns)
                    if(spawn!=null){Squad(spawn.SquadId);CrewHints(spawn.GetFaction(),spawn.spawnOnVehicle is {Length:>0});}
            if(editor.customSquads!=null)foreach(var squad in editor.customSquads)Custom(squad);
        }
        else if(battle.TryCast<BattleManager>() is {phases:{ } phases})
        {
            foreach(var phase in phases)
                if(phase!=null)foreach(var group in new[]{phase.alliedSpawns,phase.axisSpawns,phase.civilianSpawns})
                    if(group!=null)foreach(var spawn in group)
                        if(spawn!=null){Squad(spawn.squad_id);Custom(spawn.custom_squad);CrewHints(spawn.GetFaction(),spawn.spawnOnVehicle is {Length:>0});}
        }
        return items.ToArray();
    }

    internal static IEnumerator Prepare(IBattle battle,string scene)
    {
        int prefabs=0,names=0,failed=0,skipped=0;
        // Use the native reference cache and the exact stock inventory row prefab.
        // The loading scene has already changed; nothing is instantiated here.
        foreach(var (asset,bundle) in new[]{("virtualItemView","er2gui"),("FPSGun","er2units")})
        {
            try{if(PrefabPool.GetPrefabReference(asset,bundle,null!,false)!=null)prefabs++;else skipped++;}
            catch(Exception){failed++;}
            yield return null;
        }
        string[] ids;
        try{ids=Collect(battle);}
        catch(Exception e){ids=Array.Empty<string>();failed++;Compatibility.Error("InventoryCampaignPreload","catalog",e);}
        for(int i=0;i<ids.Length;)
        {
            long start=Stopwatch.GetTimestamp();int steps=0;
            do
            {
                var id=ids[i++];steps++;
                try
                {
                    if(!MappedResources.prefs.TryGetValue(id,out var prop)||prop==null||string.IsNullOrEmpty(prop.translation_id))
                    {skipped++;continue;}
                    // GetName reaches the same localized-name cache as an inventory row.
                    _=new VirtualItem(id).GetName();names++;
                }
                catch(Exception){failed++;}
            }
            while(i<ids.Length&&steps<16&&Stopwatch.GetTimestamp()-start<SliceTicks);
            if(i<ids.Length)yield return null;
        }
        Plugin.Logger.LogInfo($"INVENTORY PRELOAD: scene={scene}; prefabs={prefabs}; names={names}; skipped={skipped}; deferred={failed}");
    }
}
