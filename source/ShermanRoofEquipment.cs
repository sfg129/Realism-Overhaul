using HarmonyLib;
using UnityEngine;
namespace ERRFO;

internal static class ShermanRoofEquipment
{
    private sealed record Choice(Vehicle Vehicle,bool Equipped);
    private static readonly Dictionary<IntPtr,Choice> choices=new();
    private static readonly Dictionary<IntPtr,Vehicle> pending=new();
    internal static bool Commonwealth(string faction)=>faction is
        "England_allies" or "England_axis" or "Canada_allies" or "Canada_axis" or
        "Australia_allies" or "Australia_axis" or "NewZealand_allies" or "NewZealand_axis" or
        "India_allies" or "India_axis" or "Gurkha_allies" or "Gurkha_axis" or
        "SouthAfrica_allies" or "SouthAfrica_axis";
    internal static bool Equipped(string faction,bool training,float draw)=>training||!Commonwealth(faction)||draw<.5f;
    private static bool Sherman(string id)=>id.Contains("Sherman",StringComparison.OrdinalIgnoreCase);
    private static bool Training(Vehicle vehicle)=>vehicle.gameObject.scene.name=="Aberdeen"||UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="Aberdeen"||BattleManager.instance?.isPreview==true;
    internal static bool Allow(Vehicle vehicle,string id)
    {
        if(!Sherman(id)||Training(vehicle))return true;
        if(choices.TryGetValue(vehicle.Pointer,out var choice)&&choice.Vehicle==vehicle)return choice.Equipped;
        string faction=vehicle.GetVehicleFaction();
        if(string.IsNullOrEmpty(faction)){pending[vehicle.Pointer]=vehicle;return false;}
        Observe(vehicle,faction);
        return choices.TryGetValue(vehicle.Pointer,out choice)&&choice.Equipped;
    }
    internal static void Observe(Vehicle vehicle,string faction)
    {
        if(vehicle==null||string.IsNullOrEmpty(faction)||!vehicle.gameObject.scene.IsValid())return;
        string raw=vehicle.name_id;
        string id=Sherman(raw??"")?raw!:NativeNameReads.Name(vehicle.gameObject);
        if(!Sherman(id)||Training(vehicle))return;
        if(!choices.TryGetValue(vehicle.Pointer,out var choice)||choice.Vehicle!=vehicle)
        {
            bool equipped=Equipped(faction,false,Commonwealth(faction)?UnityEngine.Random.value:0);
            choices[vehicle.Pointer]=new(vehicle,equipped);
        }
        // A native faction set after Start completes a deferred installation;
        // never build then tear down a live crew/seat to reroll its weapon.
        if(pending.Remove(vehicle.Pointer)){M4RoofGun.Register(vehicle);RearDeckGun.Add(vehicle);}
    }
    internal static void Forget(Vehicle vehicle){choices.Remove(vehicle.Pointer);pending.Remove(vehicle.Pointer);}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.SetFaction))]
internal static class ShermanRoofFaction
{private static void Postfix(Vehicle __instance,string __0){try{ShermanRoofEquipment.Observe(__instance,__0);}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","faction",e);}}}
[HarmonyPatch(typeof(SpawnManager),"GetSquadData")]
internal static class ShermanRoofSpawnFaction
{[HarmonyPriority(Priority.First)]private static void Prefix(SpawnManager __instance,Vehicle __0){if(__0!=null)try{ShermanRoofEquipment.Observe(__0,__instance.GetFaction());}catch(Exception e){Compatibility.Error("ShermanRoofEquipment","spawn",e);}}}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class ShermanRoofEquipmentDestroy
{private static void Prefix(Vehicle __instance)=>ShermanRoofEquipment.Forget(__instance);}
