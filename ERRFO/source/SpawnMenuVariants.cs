using HarmonyLib;

namespace ERRFO;

// A menu entry is a promise only for the local player's next successful spawn
// from that exact slot. No prefab changes, Unity random draws or AI reservations.
internal static class SpawnMenuVariants
{
    internal sealed record Plan(int Phase,string Id,string Faction,string Model,
        GermanRoofCampaign.Decision German);
    private static readonly Dictionary<(IntPtr Point,IntPtr Slot),Plan> plans=new();
    [ThreadStatic] internal static SpawnManager? Menu;
    [ThreadStatic] internal static SpawnManager? Player;
    [ThreadStatic] internal static Plan? Current;
    internal static int Revision {get;private set;}
    internal static void Clear(){plans.Clear();Revision=0;}

    internal static bool Active()=>BattleManager.instance is { isPreview:false }
        && MatchData.data is {} m && m.editorAction is not (MatchData.EditorAction.EditingMission or MatchData.EditorAction.EditingTerrain);
    internal static string Model(Vehicle v)=>v.gameObject.name.Replace("(Clone)","").Trim();
    internal static Plan? Find(IntPtr point,IntPtr slot,int phase,string id,string faction)
        =>plans.TryGetValue((point,slot),out var p) && p.Phase==phase && p.Id==id && p.Faction==faction?p:null;
    internal static void Store(IntPtr point,IntPtr slot,Plan plan)=>plans[(point,slot)]=plan;
    internal static void Consume(IntPtr point,IntPtr slot,Plan plan)
    {
        if(plans.TryGetValue((point,slot),out var p)&&ReferenceEquals(p,plan))
        {
            plans.Remove((point,slot));
            Revision=unchecked(Revision+1);
        }
    }
    internal static Plan? Pending(VehicleSpawner slot)
    {
        if(Player==null || plans.Count==0 || !plans.ContainsKey((Player.Pointer,slot.Pointer)))return null;
        return Find(Player.Pointer,slot.Pointer,BattleManager.instance.currentPhaseNum,slot.vehiclePrefabID,Player.GetFaction());
    }
    internal static string Label(SpawnManager point,Vehicle vehicle,string name)
    {
        if(!Active() || vehicle.gameObject.scene.IsValid())return name;
        var model=Model(vehicle);
        // Aircraft names already come from CampaignAircraftDisplay, as in play.
        if(vehicle.TryCast<VehiclePlane>()!=null)return name;
        var list=point.spawnOnVehicle;
        if(list==null || list.Length==0)return name;
        var slot=list.FirstOrDefault(x=>x!=null && x.IsAvailable())??list[0];
        if(slot==null || string.IsNullOrEmpty(slot.vehiclePrefabID))return name;
        string id=slot.vehiclePrefabID;
        string key=GroundWeaponPolicy.Normalize(id);
        bool matches=key==GroundWeaponPolicy.Normalize(model)||key==GroundWeaponPolicy.Normalize(vehicle.name_id??"");
        // The A-19S variant uses the S prefab. Resolve the mission's actual ID
        // without calling GetVehicleId again (it can write back a fallback ID).
        if(id==Isu122Dshk.Key || key.StartsWith("IS",StringComparison.Ordinal))
        {
            string mapped=LateSovietMounts.Map(id);
            if(matches || GroundWeaponPolicy.Normalize(mapped)==GroundWeaponPolicy.Normalize(model)
               || Isu122Dshk.IsKey(mapped) && model==Isu122Dshk.Donor)
                return DshkVehicleNames.ForId(mapped)??name;
        }
        if(GermanRoofVariants.Key(id) is {} explicitMg)return GermanRoofVariants.Display(explicitMg,name);
        if(!matches || GermanRoofCampaign.Tickets(key,9999)==0)return name;
        string faction=point.GetFaction();
        if(string.IsNullOrEmpty(faction))return name;
        int phase=BattleManager.instance.currentPhaseNum;
        // Never put a speculative suffix or probability in the vehicle name.
        if(MatchData.data.isMultiplayer || !Compatibility.HasHook(nameof(MenuPlayerScope))
            || !Compatibility.HasHook(nameof(MenuVehicleSpawn)))
        {
            if(GermanRoofCampaign.Tickets(key,BattleManager.instance.battleData?.year??0)!=12)return name;
            var fixedVariant=GermanRoofCampaign.Choose(id,preview:true).Layout;
            return fixedVariant!=null?GermanRoofVariants.Display(fixedVariant,name):name;
        }
        var plan=Find(point.Pointer,slot.Pointer,phase,id,faction);
        if(plan==null || plan.Model!=model)
        {
            plan=new(phase,id,faction,model,GermanRoofCampaign.Choose(id,preview:true));
            Store(point.Pointer,slot.Pointer,plan);
        }
        return plan.German.Layout is {} roof?GermanRoofVariants.Display(roof,name):name;
    }
}

[HarmonyPatch(typeof(RespawnPanel.__c__DisplayClass76_3),"_RefreshCR_b__1")]
internal static class MenuVehicleRow
{
    private static void Prefix(RespawnPanel.__c__DisplayClass76_3 __instance,out SpawnManager? __state)
    {__state=SpawnMenuVariants.Menu;SpawnMenuVariants.Menu=__instance.spawn;}
    private static void Finalizer(SpawnManager? __state)=>SpawnMenuVariants.Menu=__state;
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetSpawnName))]
internal static class MenuVehicleLabel
{
    private static void Postfix(Vehicle __instance,string __0,ref string __result)
    {
        if(SpawnMenuVariants.Menu==null || string.IsNullOrEmpty(__result))return;
        try
        {
            string prefix=__0+" (";
            if(!__result.StartsWith(prefix,StringComparison.Ordinal)||!__result.EndsWith(')'))return;
            string label=SpawnMenuVariants.Label(SpawnMenuVariants.Menu,__instance,__result[prefix.Length..^1]);
            __result=prefix+label+")";
        }
        catch(Exception e){Compatibility.Error("SpawnMenu","vehicle label",e);}
    }
}
[HarmonyPatch(typeof(BattleManager._SpawnPlayer_d__99),"MoveNext")]
internal static class MenuPlayerScope
{
    private static void Prefix(BattleManager._SpawnPlayer_d__99 __instance,out SpawnManager? __state)
    {__state=SpawnMenuVariants.Player;SpawnMenuVariants.Player=__instance.forceVehicle==null?__instance.spawn:null;}
    private static void Finalizer(SpawnManager? __state)=>SpawnMenuVariants.Player=__state;
}
[HarmonyPatch(typeof(VehicleSpawner),nameof(VehicleSpawner.SpawnVehicle),new Type[0])]
internal static class MenuVehicleSpawn
{
    private static void Prefix(VehicleSpawner __instance,out SpawnMenuVariants.Plan? __state)
    {
        __state=SpawnMenuVariants.Current;
        SpawnMenuVariants.Current=null;
        try{SpawnMenuVariants.Current=SpawnMenuVariants.Pending(__instance);}
        catch(Exception e){Compatibility.Error("SpawnMenu","lookup",e);}
    }
    private static void Postfix(VehicleSpawner __instance,Vehicle __result)
    {
        if(SpawnMenuVariants.Current is not {} p || __result==null || SpawnMenuVariants.Player==null)return;
        try
        {
            // Failed slots and mismatched replacements must not spend the preview.
            if(SpawnMenuVariants.Model(__result)!=p.Model)return;
            SpawnMenuVariants.Consume(SpawnMenuVariants.Player.Pointer,__instance.Pointer,p);
        }
        catch(Exception e){Compatibility.Error("SpawnMenu","vehicle spawned",e);}
    }
    private static void Finalizer(SpawnMenuVariants.Plan? __state)=>SpawnMenuVariants.Current=__state;
}
