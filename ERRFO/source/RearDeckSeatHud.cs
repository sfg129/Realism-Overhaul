using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ERRFO;

// A visual overlay only. Native seat ownership and multiplayer permissions remain native.
internal static class RearDeckSeatHud
{
    private static RearDeckGun? building,current;
    private static int seatIndex;
    private static Image? frame;
    private static float nextCheck;

    internal static void Begin()
    {
        building=RearDeckGun.For(PlayerController.currentController?.ControlledVehicle);
        if(building?.ExternalEnabled!=true)building=null;
        seatIndex=0;
    }
    internal static void Bind(VehicleSeatGUI icon)
    {
        if(building==null || seatIndex++!=building.ExternalIndex)return;
        var source=icon.GetComponent<Image>();
        if(source==null || source.sprite==null)
        {
            Compatibility.Report("RearDeckSeatHud","native seat frame","MISSING","seat marker skipped; seat controls unchanged");
            return;
        }
        var go=new GameObject("ERRFO rear gun unavailable",Il2CppInterop.Runtime.Il2CppType.Of<RectTransform>(),Il2CppInterop.Runtime.Il2CppType.Of<Image>());
        go.transform.SetParent(icon.transform,false);
        frame=go.GetComponent<Image>();
        var rect=frame.rectTransform;
        rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        frame.sprite=source.sprite;frame.type=source.type;frame.fillCenter=source.fillCenter;
        frame.preserveAspect=source.preserveAspect;frame.pixelsPerUnitMultiplier=source.pixelsPerUnitMultiplier;
        frame.material=source.material;frame.raycastTarget=false;
        // VehicleSeatGUI.SetOccupied: remote occupied seat uses (0.75,0,0,0.5).
        frame.color=new(.75f,0,0,.5f);frame.enabled=false;
        current=building;nextCheck=0;
    }
    internal static void End(){building=null;Tick();}
    internal static void Clear()
    {
        if(frame!=null){frame.enabled=false;Object.Destroy(frame.gameObject);}
        frame=null;current=null;nextCheck=0;
    }
    internal static void Tick()
    {
        if(current==null || frame==null || Time.unscaledTime<nextCheck)return;
        nextCheck=Time.unscaledTime+.2f;
        if(PlayerController.currentController?.ControlledVehicle?.Pointer!=current.Vehicle.Pointer)
        {Clear();return;}
        frame.enabled=!current.HasOperatingPosition();
    }
    internal static void Failed(Exception e)
    {Clear();building=null;Compatibility.Error("RearDeckSeatHud","display",e);}
}

[HarmonyPatch(typeof(VehicleGUI),nameof(VehicleGUI.ShowVehicleSeatsGUI))]
internal static class RearDeckSeatHudBuild
{
    private static void Prefix(){try{RearDeckSeatHud.Begin();}catch(Exception e){RearDeckSeatHud.Failed(e);}}
    private static void Postfix(){try{RearDeckSeatHud.End();}catch(Exception e){RearDeckSeatHud.Failed(e);}}
}
[HarmonyPatch(typeof(VehicleSeatGUI),nameof(VehicleSeatGUI.SetOccupied))]
internal static class RearDeckSeatHudIcon
{
    private static void Postfix(VehicleSeatGUI __instance)
    {try{RearDeckSeatHud.Bind(__instance);}catch(Exception e){RearDeckSeatHud.Failed(e);}}
}
[HarmonyPatch(typeof(VehicleGUI),nameof(VehicleGUI.ClearSeatsGUI))]
internal static class RearDeckSeatHudClear
{private static void Prefix()=>RearDeckSeatHud.Clear();}
[HarmonyPatch(typeof(VehicleGUI),nameof(VehicleGUI.Update))]
internal static class RearDeckSeatHudUpdate
{
    private static void Postfix(){try{RearDeckSeatHud.Tick();}catch(Exception e){RearDeckSeatHud.Failed(e);}}
}
