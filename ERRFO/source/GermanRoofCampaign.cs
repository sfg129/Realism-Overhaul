using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Reuse the player's displayed ticket only inside its matching spawn.
// Other spawns still draw once, including across async yields.
internal static class GermanRoofCampaign
{
    internal sealed record Decision(string Id,GermanRoofLayout? Layout);
    internal readonly record struct Scope(Decision? Previous,GermanRoofLayout? Requested);
    private static readonly Dictionary<IntPtr,Decision> pending=new();
    private static Decision? current;
    internal static int TrainingDepth;
    // Twelve tickets express 1/3, 1/2 and 3/4 without rounding or a second roll.
    internal static int Tickets(string id,int year)=>id switch
    {
        "PANZERIIIMFLEMMEN"=>12,
        "PANZERIIIJ" or "PANZERIIIJ1" or "PANZERIIIL" or "PANZERIIIM" or "PANZERIIIN"
            or "PANZERIVH" or "PANZERIVJ" or "PANZERIVHLW" or "PANZERIVJLW"
            or "PANZERVPANTHER" or "PANZERVPANTHERG"
            or "PANZERTIGERE" or "PANZERTIGEREZM" or "TIGERII"
            =>year>=1945?9:year==1944?6:year==1943?4:0,
        _=>0
    };
    internal static Decision Choose(string id,bool preview=false)
    {
        string key=GroundWeaponPolicy.Normalize(id);
        if(!preview && current?.Id==key)return current;
        if(!preview && GermanRoofVariants.Requested is {} requested && GroundWeaponPolicy.Normalize(requested.root)==key)
            return new(key,requested);
        if(GermanRoofVariants.Key(id) is {} explicitVariant)return new(key,explicitVariant);
        if(TrainingDepth>0)return new(key,null);
        if(Tickets(key,9999)==0)return new(key,null);
        if(!preview && SpawnMenuVariants.Current?.German is {} saved && saved.Id==key)return saved;
        var match=MatchData.data;
        if(match==null||match.editorAction is MatchData.EditorAction.EditingMission or MatchData.EditorAction.EditingTerrain)
            return new(key,null);
        var date=LateSovietMounts.Unpacking??match.loadedBattle?.GetBattleData();
        if(date==null)return new(key,null);
        int chance=Tickets(key,date.year);
        if(chance==0)return new(key,null);
        var layout=GermanRoofVariants.Layouts.FirstOrDefault(l=>!l.direct&&GroundWeaponPolicy.Normalize(l.root)==key);
        return new(key,layout!=null&&(chance==12||(preview?System.Random.Shared.Next(12):UnityEngine.Random.Range(0,12))<chance)?layout:null);
    }
    internal static Scope Enter(string id,IntPtr coroutine=default)
    {
        var old=new Scope(current,GermanRoofVariants.Requested);
        if(coroutine==IntPtr.Zero)current=Choose(id);
        else
        {
            if(!pending.TryGetValue(coroutine,out var choice))pending[coroutine]=choice=Choose(id);
            current=choice;
        }
        GermanRoofVariants.Requested=current.Layout;
        return old;
    }
    internal static void Leave(Scope old){current=old.Previous;GermanRoofVariants.Requested=old.Requested;}
    internal static void End(IntPtr coroutine)=>pending.Remove(coroutine);
    internal static void Clear(){SpawnMenuVariants.Clear();pending.Clear();current=null;TrainingDepth=0;}
}

[HarmonyPatch(typeof(VehicleSpawner),nameof(VehicleSpawner.SpawnVehicleGlobal),typeof(string),typeof(Vector3),typeof(Vector3),typeof(int),typeof(Il2CppSystem.Nullable<Vector3>))]
internal static class GermanRoofCampaignSpawn
{
    private static void Prefix(string __0,out GermanRoofCampaign.Scope __state)=>__state=GermanRoofCampaign.Enter(__0);
    private static void Postfix(Vehicle __result)
    {
        if(__result==null||GermanRoofVariants.Requested==null)return;
        GermanRoofVariants.Capture(__result);
    }
    private static void Finalizer(GermanRoofCampaign.Scope __state)=>GermanRoofCampaign.Leave(__state);
}

[HarmonyPatch(typeof(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18),"MoveNext")]
internal static class GermanRoofCampaignAsync
{
    private static void Prefix(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18 __instance,out GermanRoofCampaign.Scope __state)
        =>__state=GermanRoofCampaign.Enter(__instance.vehicle_id,__instance.Pointer);
    private static void Postfix(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18 __instance,bool __result)
    {if(!__result)GermanRoofCampaign.End(__instance.Pointer);}
    private static void Finalizer(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18 __instance,GermanRoofCampaign.Scope __state,Exception? __exception)
    {GermanRoofCampaign.Leave(__state);if(__exception!=null)GermanRoofCampaign.End(__instance.Pointer);}
}

[HarmonyPatch(typeof(BattleManager),"Awake")]
internal static class GermanRoofCampaignReset
{private static void Prefix()=>GermanRoofCampaign.Clear();}
