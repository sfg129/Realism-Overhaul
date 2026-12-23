using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal static class ShermanLoader
{
    internal const int Index=4;
    private const string Label="errfo_vehicle_role_loader";
    private static readonly Dictionary<IntPtr,Seats> seats=new();
    private static readonly Dictionary<string,SquadData> expanded=new(StringComparer.Ordinal);
    internal static bool HasSeat(Vehicle v)=>seats.ContainsKey(v.Pointer);
    internal static bool IsSeat(Vehicle v,int index)=>seats.TryGetValue(v.Pointer,out var seat)&&seat.seatID==index;
    private static bool SupportsLoader(string name) => name.Contains("Sherman", StringComparison.OrdinalIgnoreCase)
        && !RoofCrewOrderPolicy.IsFirefly(name.Replace("(Clone)", "").Trim());
    internal static bool StockLayout(Vehicle v)=>v.seats?.Length==Index && SupportsLoader(v.gameObject.name) &&
        v.seats[3]?.connectedTurret?.name=="turretLookPos" && v.seats[1]?.visionPort!=null;
    internal static void Add(Vehicle v)
    {
        var body=v.gameObject;
        if(body==null || !SupportsLoader(body.name) || !body.scene.IsValid() || HasSeat(v)) return;
        var slots=v.seats;
        if(slots?.Length!=Index || slots[3]?.connectedTurret?.name!="turretLookPos" ||
            slots[1]?.visionPort==null || slots[1].connectedTurret?.TryCast<TurretGun>()==null) return;
        var turret=v.transform.Find("TurretData/TurretY");
        var source=slots[1].visionPort;
        if(turret==null || source.transform.parent!=turret || source.camPos==null) return;
        GameObject? holder=null;
        try
        {
            holder=M4SplitHatch.Child("ERRFO loader",turret);
            holder.SetActive(false);
            var port=Object.Instantiate(source,holder.transform,false);
            var eye=port.transform.localPosition;
            eye.x=-Mathf.Abs(eye.x);
            port.transform.localPosition=eye;
            // Move the chair below the assigned viewer, without moving the independent optical head.
            var sit=M4SplitHatch.Child("seat",holder.transform);
            sit.transform.localPosition=eye+new Vector3(0,-.9f,-.12f);
            var anchor=sit.AddComponent<VehicleSeat>();
            anchor.onSeatAnimator_id=slots[1].seat.onSeatAnimator_id;
            anchor.canCrouch=false;
            // Seats.SetVehicle reads activeSelf as the initial crew exposure flag,
            // then enables the anchor so passengers can be attached to it.
            sit.SetActive(false);
            var added=new Seats{seatID=Index,seat=anchor,visionPort=port,forceHideWeaponWhenHere=true,
                maxLookY=slots[1].maxLookY,showUnitSet=false};
            var next=slots.ToArray().Append(added).ToArray();
            holder.SetActive(true);
            port.Disable();
            v.seats=next; // Vehicle.Awake initializes the additional seat along with the original four.
            seats[v.Pointer]=added;
            Compatibility.Report("ShermanLoader",body.name.Replace("(Clone)",""),"APPLIED","seat 5; independent left viewport; commander keeps seat 4");
        }
        catch(Exception e){seats.Remove(v.Pointer);v.seats=slots;if(holder!=null)Object.Destroy(holder);Compatibility.Error("ShermanLoader",body.name,e);}
    }
    internal static void Forget(Vehicle v)=>seats.Remove(v.Pointer);
    internal static void Clear(){seats.Clear();expanded.Clear();Language.languages?.Remove(Label);}
    internal static SquadData Crew(SquadData source,Vehicle v)
    {
        if(source.loadouts?.Length is not (4 or 5) || !(HasSeat(v) || StockLayout(v)))return source;
        var ids=source.loadouts.ToArray();
        // Native mandatory sizing repeats the last entry. A custom crew may put
        // the commander there; never duplicate the leader as the fifth man.
        if(ids.Length==5 && (ids[4]!=ids[3] || !LoadoutsArchive.loadouts.TryGetValue(ids[4],out var last) ||
            last?.loadout_name_id!="loadout_squadleader"))return source;
        string? extra=ids.Take(Index).LastOrDefault(id=>!string.IsNullOrEmpty(id) && LoadoutsArchive.loadouts.TryGetValue(id,out var l) &&
            l?.loadout_name_id=="loadout_tankcrew");
        if(extra==null)return source;
        var key=source.squadCode_id+"|"+source.squadName+"|"+string.Join("|",ids);
        if(!expanded.TryGetValue(key,out var squad))
            expanded[key]=squad=CrewSquadCopy.Create(source,ids.Take(Index).Append(extra).ToArray());
        return squad;
    }
    internal static string RoleKey()
    {
        var table=Language.languages;
        if(table==null)return "vehicle_role_passenger";
        table[Label]=Language.currentlanguage switch {
            Languages.ChineseSimplified=>"装填手",Languages.ChineseTraditional=>"裝填手",Languages.Russian=>"Заряжающий",
            Languages.Ukrainian=>"Заряджаючий",Languages.German=>"Ladeschütze",Languages.French=>"Chargeur",
            Languages.Italian=>"Servente",Languages.Spanish=>"Cargador",Languages.Portuguese=>"Municiador",
            Languages.Hungarian=>"Töltőkezelő",Languages.Polish=>"Ładowniczy",Languages.Turkish=>"Doldurucu",
            Languages.Japanese=>"装填手",Languages.Korean=>"장전수",Languages.Arabic=>"الملقّم",_=>"Loader"};
        return Label;
    }
}

// Native crew sizing inspects the first available vehicle prefab before an actor exists.
// Observe its actual choice; mixed spawn lists and custom squads keep their native selection.
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.GetMandatorySquadSize),new Type[0])]
internal static class ShermanLoaderPreviewCount
{
    internal static bool Reading;
    internal static GameObject? Chosen;
    private static void Prefix(out (bool Reading,GameObject? Chosen) __state)
    {__state=(Reading,Chosen);Reading=true;Chosen=null;}
    private static void Postfix(ref int __result)
    {if(__result==4 && Chosen!=null && Chosen.name.Contains("Sherman",StringComparison.OrdinalIgnoreCase)
        && Chosen.GetComponent<Vehicle>() is Vehicle v && ShermanLoader.StockLayout(v))__result=5;}
    private static void Finalizer((bool Reading,GameObject? Chosen) __state)
    {(Reading,Chosen)=__state;}
}
[HarmonyPatch(typeof(VehicleSpawner),nameof(VehicleSpawner.GetVehiclePrefab))]
internal static class ShermanLoaderPreviewChoice
{
    private static void Postfix(GameObject __result){if(ShermanLoaderPreviewCount.Reading)ShermanLoaderPreviewCount.Chosen=__result;}
}
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.GetMandatorySquadSize),typeof(Vehicle),typeof(SpawnManager))]
internal static class ShermanLoaderVehicleCount
{
    private static void Postfix(Vehicle __0,ref int __result)
    {if(__result==4 && __0!=null && ShermanLoader.StockLayout(__0))__result=5;}
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SwitchSeat))]
internal static class ShermanLoaderKeepCommander
{
    private static bool Prefix(Soldier __instance,Seats __0)
    {
        if(__0==null || __0.seatVehicle==null || !ShermanLoader.IsSeat(__0.seatVehicle,__0.seatID) ||
            RoofCrewOrder.Applied(__0.seatVehicle) || !__instance.IsAI())return true;
        var current=__instance.GetCurrentVehicleSeat();
        return current==null || current.Pointer!=RoofCrewOrder.Original(__0.seatVehicle,3)?.Pointer;
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class ShermanLoaderAwake
{
    private static void Prefix(Vehicle __instance)=>ShermanLoader.Add(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetSeatRoleLocalizationKey))]
internal static class ShermanLoaderRole
{
    private static void Postfix(Vehicle __instance,int __0,ref string __result)
    {if(ShermanLoader.IsSeat(__instance,__0))__result=ShermanLoader.RoleKey();}
}
