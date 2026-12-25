using CircularMenuSelection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace ERRFO;

internal static class RoofCoverOrder
{
    [ThreadStatic] internal static Vehicle? MenuVehicle;
    internal static string Title=>Language.currentlanguage switch
    {
        Languages.ChineseSimplified=>"隐蔽",Languages.ChineseTraditional=>"隱蔽",
        Languages.Russian=>"В укрытие",Languages.Ukrainian=>"В укриття",
        Languages.German=>"Deckung",Languages.French=>"À couvert",
        Languages.Italian=>"Al riparo",Languages.Spanish=>"A cubierto",
        Languages.Portuguese=>"Abrigar-se",Languages.Hungarian=>"Fedezékbe",
        Languages.Polish=>"Kryć się",Languages.Turkish=>"Siper alın",
        Languages.Japanese=>"身を隠せ",Languages.Korean=>"엄폐",Languages.Arabic=>"احتماء",
        _=>"Take cover"
    };
    internal static void Menu(ref Il2CppReferenceArray<CircularMenuData> data,
        ref Il2CppSystem.Action<CircularMenuData> callback)
    {
        var v=MenuVehicle;var state=RoofGunnerAI.For(v);
        if(v==null||data==null||data.Length==0||state==null&&!NativeRoofCover.Supports(v))return;
        string freeTitle=Language.GetText("free_fire");
        // Keep both orders in fixed adjacent slots. Replace a native free-fire
        // entry if this menu already has one rather than drawing it twice.
        var cover=new CircularMenuData(ItemsDatabase.LoadAndCacheSprite("order_hold_fire","er2gui"),Title,data[0].returnData);
        var free=new CircularMenuData(ItemsDatabase.LoadAndCacheSprite("order_free_fire","er2gui"),freeTitle,data[0].returnData);
        var list=data.ToList();list.RemoveAll(x=>x?.text==freeTitle);
        int index=Math.Min(1,list.Count);list.Insert(index,cover);list.Insert(index+1,free);
        data=new Il2CppReferenceArray<CircularMenuData>(list.ToArray());
        var original=callback;
        callback=DelegateSupport.ConvertDelegate<Il2CppSystem.Action<CircularMenuData>>((Action<CircularMenuData>)(selected=>
        {
            bool hiding=selected?.Pointer==cover.Pointer;
            bool firing=selected?.Pointer==free.Pointer;
            if(!hiding&&!firing){original?.Invoke(selected!);return;}
            if(v==null||PlayerController.currentController?.ControlledCharacter?.GetCurrentVehicle()?.Pointer!=v.Pointer)return;
            try
            {
                RoofGunnerAI.Hidden(v,hiding);
                NativeRoofCover.Set(v,hiding);
                if(firing)SayFreeFire(v);
            }
            catch(Exception e){Compatibility.Error("Roof cover order",hiding?"take cover":"free fire",e);}
        }))!;
    }
    internal static void SayFreeFire(Vehicle vehicle)
    {
        var state=RoofGunnerAI.For(vehicle);
        var speaker=state?.CommanderSeat?.unitSet;
        if(speaker==null&&state?.CommanderSeat!=null&&state.Assignment is {} assignment&&
            assignment.Home?.Pointer==state.CommanderSeat?.Pointer)
            speaker=assignment.Unit;
        if(speaker==null||!speaker.IsAlive)
        {
            var controlled=PlayerController.currentController?.ControlledCharacter;
            if(controlled?.GetCurrentVehicle()?.Pointer==vehicle.Pointer)speaker=controlled;
        }
        // Native Squad.SetHoldFireOrder(false) uses fireTank (33), even for
        // infantry. Call only its voice path, so repeated orders still speak
        // without toggling the squad's unrelated orders or hand animations.
        if(SoundOverride.Enabled&&speaker!=null&&speaker.IsAlive)speaker.Say(VoiceManager.VoiceClip.fireTank,0,-1,null!);
    }
    internal static void ResetLabel(){} // No additional on-screen label.

}

[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.OpenOrdersMenu))]
internal static class RoofOrderScope
{
    private static void Prefix(PlayerController __instance,out Vehicle? __state)
    {__state=RoofCoverOrder.MenuVehicle;RoofCoverOrder.MenuVehicle=__instance.ControlledCharacter?.GetCurrentVehicle();}
    private static void Finalizer(Vehicle? __state)=>RoofCoverOrder.MenuVehicle=__state;
}
[HarmonyPatch(typeof(CircularMenu2),nameof(CircularMenu2.ShowCircle))]
internal static class RoofOrderEntry
{
    private static void Prefix(ref Il2CppReferenceArray<CircularMenuData> __0,ref Il2CppSystem.Action<CircularMenuData> __2)
    {try{RoofCoverOrder.Menu(ref __0,ref __2);}catch(Exception e){Compatibility.Error("Roof cover order","menu",e);}}
}
