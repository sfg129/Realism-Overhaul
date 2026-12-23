using HarmonyLib;
using MissionEditorBattleData;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal static class LateSovietMounts
{
    internal const string Marker="ERRFO A-19S with roof DShK";
    private static GameObject? holder,template;
    internal static BattleData? Unpacking;
    internal static bool Late(int year, MonthName month)=>year>1945 || year==1945 && month>=MonthName.february;
    internal static string Map(string id)
    {
        var target=id switch {
            "IS-2" or "IS-2 1944"=>"IS-2 1944 DSHK",
            "ISU-122"=>Isu122Dshk.Key, "ISU-122S"=>Isu122Dshk.Donor, "ISU-152"=>"ISU-152 DSHK", _=>null};
        if(target==null)return id;
        var match=MatchData.data;
        if(match==null || match.editorAction is MatchData.EditorAction.EditingMission or MatchData.EditorAction.EditingTerrain)return id;
        var battle=Unpacking??match.loadedBattle?.GetBattleData();
        if(battle==null || !Late(battle.year,battle.month))return id;
        if(target==Isu122Dshk.Key)
        {
            if(!MappedResources.prefs.ContainsKey(Isu122Dshk.Donor))return id;
            Isu122Dshk.Register();
            return Isu122Dshk.IsKey(target)?target:id;
        }
        return MappedResources.prefs.ContainsKey(target)?target:id;
    }
    internal static bool Enter(ref string id)
    {
        var previous=Isu122Dshk.Requested;
        id=Map(id);
        Isu122Dshk.Requested=Isu122Dshk.IsKey(id);
        if(Isu122Dshk.Requested)id=Isu122Dshk.Donor;
        return previous;
    }
    // Placed props instantiate the returned GameObject after leaving the lookup.
    // Put the identity on the clone so its Awake doesn't depend on a global flag.
    internal static GameObject MarkedPrefab(GameObject donor)
    {
        if(template!=null)return template;
        holder=new GameObject("ERRFO ISU-122 template"); holder.SetActive(false);
        Object.DontDestroyOnLoad(holder);
        try
        {
            var copy=Object.Instantiate(donor,holder.transform,false);
            copy.name=donor.name;
            M4SplitHatch.Child(Marker,copy.transform);
            copy.SetActive(true);
            return template=copy;
        }
        catch{Clear();throw;}
    }
    internal static bool Marked(Vehicle v)=>template!=null && v.gameObject.name.StartsWith(Isu122Dshk.Donor,StringComparison.Ordinal)
        && v.transform.Find(Marker)!=null;
    internal static void Clear(){if(holder!=null)Object.Destroy(holder);holder=null;template=null;}
}

[HarmonyPatch(typeof(MissionEditorBattle),nameof(MissionEditorBattle.Unpack))]
internal static class LateSovietMissionDate
{
    private static void Prefix(MissionEditorBattle __instance,out BattleData? __state)
    {__state=LateSovietMounts.Unpacking;LateSovietMounts.Unpacking=__instance.battleData;}
    private static void Finalizer(BattleData? __state)=>LateSovietMounts.Unpacking=__state;
}

[HarmonyPatch(typeof(MissionEditorBattle),nameof(MissionEditorBattle.InstantiatePlacedProps))]
internal static class LateSovietPlacedVehicles
{
    private static void Prefix(Il2CppSystem.Collections.Generic.List<MissionEditorProp> __0,
        out List<(MissionEditorProp Prop,string Id)>? __state)
    {
        __state=null;
        if(__0==null)return;
        foreach(var prop in __0)
        {
            if(prop==null)continue;
            string id=prop.prop_id,target=LateSovietMounts.Map(id);
            if(target==id)continue;
            (__state??=new()).Add((prop,id)); prop.prop_id=target;
        }
    }
    private static void Finalizer(List<(MissionEditorProp Prop,string Id)>? __state)
    {if(__state!=null)foreach(var row in __state)row.Prop.prop_id=row.Id;}
}

[HarmonyPatch(typeof(VehicleSpawner),nameof(VehicleSpawner.GetVehicleId))]
internal static class LateSovietSpawnerId
{
    private static void Postfix(ref string __result)=>__result=LateSovietMounts.Map(__result);
}

[HarmonyPatch(typeof(VehicleSpawner),nameof(VehicleSpawner.SpawnVehicleGlobal),typeof(string),typeof(Vector3),typeof(Vector3),typeof(int),typeof(Il2CppSystem.Nullable<Vector3>))]
internal static class LateSovietSpawn
{
    private static void Prefix(ref string __0,out bool __state)=>__state=LateSovietMounts.Enter(ref __0);
    private static void Postfix(Vehicle __result)
    {if(Isu122Dshk.Requested && __result!=null)Isu122Dshk.Complete(__result);}
    private static void Finalizer(bool __state)=>Isu122Dshk.Requested=__state;
}

[HarmonyPatch(typeof(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18),"MoveNext")]
internal static class LateSovietAsyncSpawn
{
    // Each coroutine can yield while another vehicle spawns. Restore both fields at every yield.
    private static void Prefix(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18 __instance,out (string Id,bool Previous) __state)
    {
        string original=__instance.vehicle_id,id=original;
        __state=(original,LateSovietMounts.Enter(ref id));__instance.vehicle_id=id;
    }
    private static void Finalizer(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18 __instance,(string Id,bool Previous) __state)
    {__instance.vehicle_id=__state.Id; Isu122Dshk.Requested=__state.Previous;}
}
