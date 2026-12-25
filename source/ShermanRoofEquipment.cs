using HarmonyLib;
using UnityEngine;
namespace ERRFO;

internal static class ShermanRoofEquipment
{
    private sealed record Choice(Vehicle Vehicle,bool Equipped);
    private static readonly Dictionary<IntPtr,Choice> choices=new();
    private static readonly Dictionary<IntPtr,Vehicle> pending=new();
    // A spawner's team may contain several national contingents. Save only
    // the resolved crew policy, never a mutable archive or preview object.
    private readonly record struct Crew(Vehicle Owner,bool British,int Rank);
    private static readonly Dictionary<IntPtr,Crew> crews=new();
    internal static bool? CrewOrigin(string? id)
    {
        if(string.IsNullOrEmpty(id))return null;
        int split=id.IndexOf('_');
        if(split<=0)return null;
        return id[..split].ToLowerInvariant() switch
        {
            "eng" or "can" or "aus" or "nzl" or "ind" or "gkh" or "gur" or "saf"=>true,
            "usa" or "us" or "usmc" or "fr" or "ussr" or "rus" or "chn" or "ger"
                or "rom" or "ita" or "jap" or "mgl" or "hun" or "mko"=>false,
            _=>null
        };
    }
    internal static void Remember(Vehicle v,SpawnManager? point,SquadData? data)
    {
        if(v==null || !v.gameObject.scene.IsValid() ||
           !(Sherman(v.name_id??"") || Sherman(NativeNameReads.Name(v.gameObject))))return;
        var custom=data?.TryCast<CustomSquad>() ?? (point!=null && point.UsesCustomSquad()?point.custom_squad:null);
        bool? british=null;
        int rank=1;
        if(custom?.members is {} members)
            foreach(var m in members)if(m!=null && (british=CrewOrigin(m.uniform_id))!=null)break;
        if(!british.HasValue && data?.loadouts is {} ids)
            foreach(var kit in ids)if((british=CrewOrigin(kit))!=null)break;
        if(british.HasValue)rank=2;
        else british=CrewOrigin(custom?.squad_id)??CrewOrigin(point?.squad_id)??CrewOrigin(data?.squadCode_id);
        if(!british.HasValue)return;
        if(crews.TryGetValue(v.Pointer,out var old) && old.Owner==v && old.Rank>rank)return;
        crews[v.Pointer]=new(v,british.Value,rank);
        if(pending.ContainsKey(v.Pointer))Observe(v,v.GetVehicleFaction());
    }
    internal static bool Commonwealth(string faction)=>faction is
        "England_allies" or "England_axis" or "Canada_allies" or "Canada_axis" or
        "Australia_allies" or "Australia_axis" or "NewZealand_allies" or "NewZealand_axis" or
        "India_allies" or "India_axis" or "Gurkha_allies" or "Gurkha_axis" or
        "SouthAfrica_allies" or "SouthAfrica_axis";
    internal static bool Equipped(string faction,bool training,float draw,bool? britishCrew=null)
        =>training||!(britishCrew??Commonwealth(faction))||draw<.5f;
    private static bool Sherman(string id)=>id.Contains("Sherman",StringComparison.OrdinalIgnoreCase);
    private static bool Training(Vehicle vehicle)=>vehicle.gameObject.scene.name=="Aberdeen"||UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="Aberdeen"||BattleManager.instance?.isPreview==true;
    internal static bool Allow(Vehicle vehicle,string id)
    {
        if(!Sherman(id)||Training(vehicle))return true;
        if(choices.TryGetValue(vehicle.Pointer,out var choice)&&choice.Vehicle==vehicle)return choice.Equipped;
        string faction=vehicle.GetVehicleFaction();
        if(!crews.ContainsKey(vehicle.Pointer))
        {
            var driver=vehicle.GetDriver();
            if(driver!=null && CrewOrigin(driver.loadoutNameId) is bool british)
                crews[vehicle.Pointer]=new(vehicle,british,2);
        }
        if(string.IsNullOrEmpty(faction)&&!crews.ContainsKey(vehicle.Pointer)){pending[vehicle.Pointer]=vehicle;return false;}
        Observe(vehicle,faction);
        return choices.TryGetValue(vehicle.Pointer,out choice)&&choice.Equipped;
    }
    internal static void Observe(Vehicle vehicle,string faction)
    {
        if(vehicle==null||!vehicle.gameObject.scene.IsValid())return;
        string raw=vehicle.name_id;
        string id=Sherman(raw??"")?raw!:NativeNameReads.Name(vehicle.gameObject);
        if(!Sherman(id)||Training(vehicle))return;
        if(!choices.TryGetValue(vehicle.Pointer,out var choice)||choice.Vehicle!=vehicle)
        {
            bool known=crews.TryGetValue(vehicle.Pointer,out var crew) && crew.Owner==vehicle;
            if(!known && string.IsNullOrEmpty(faction))return;
            bool? british=known?crew.British:null;
            bool equipped=Equipped(faction,false,(british??Commonwealth(faction))?UnityEngine.Random.value:0,british);
            choices[vehicle.Pointer]=new(vehicle,equipped);
        }
        // A native faction set after Start completes a deferred installation;
        // never build then tear down a live crew/seat to reroll its weapon.
        if(pending.Remove(vehicle.Pointer)){M4RoofGun.Register(vehicle);RearDeckGun.Add(vehicle);}
    }
    internal static void LateFaction(Vehicle v,string faction)
    {
        // SetFaction normally precedes crew selection. It may only finish a
        // registration already deferred by Start, never roll on its own.
        if(pending.ContainsKey(v.Pointer))Observe(v,faction);
    }
    internal static void Forget(Vehicle vehicle){choices.Remove(vehicle.Pointer);pending.Remove(vehicle.Pointer);crews.Remove(vehicle.Pointer);}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.SetFaction))]
internal static class ShermanRoofFaction
{private static void Postfix(Vehicle __instance,string __0){try{ShermanRoofEquipment.LateFaction(__instance,__0);}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","faction",e);}}}
[HarmonyPatch(typeof(SpawnManager),"GetSquadData")]
internal static class ShermanRoofSpawnFaction
{[HarmonyPriority(Priority.First)]private static void Postfix(SpawnManager __instance,Vehicle __0,SquadData __result)
    {try{ShermanRoofEquipment.Remember(__0,__instance,__result);}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","crew",e);}}}
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.SpawnVehicle))]
internal static class ShermanRoofSpawnVehicle
{private static void Postfix(SpawnManager __instance,Vehicle __result)
    {try{ShermanRoofEquipment.Remember(__result,__instance,null);}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","spawn",e);}}}
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.SpawnVehicleForSpawner))]
internal static class ShermanRoofSpawnSlot
{private static void Postfix(SpawnManager __instance,Vehicle __result)
    {try{ShermanRoofEquipment.Remember(__result,__instance,null);}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","slot",e);}}}
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.SpawnAISquadGlobal))]
internal static class ShermanRoofGlobalCrew
{[HarmonyPriority(Priority.First)]private static void Prefix(SquadData __2,Vehicle __5)
    {try{ShermanRoofEquipment.Remember(__5,null,__2);}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","global crew",e);}}}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class ShermanRoofEquipmentDestroy
{private static void Prefix(Vehicle __instance)=>ShermanRoofEquipment.Forget(__instance);}
