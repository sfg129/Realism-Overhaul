using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Watch only actors that use modded rear-deck seats. Native SwitchSeat can clear
// the old occupant even when GetOnVehicle rejects the destination. Keep failed
// switches intact, and reconcile settled native seat references for AI as well.
internal static class RoofSeatTransitions
{
    private sealed class Entry
    {
        internal readonly Soldier Unit;
        internal int Index,Generation;
        internal float Until,NextCheck;
        internal IntPtr Suspect;
        internal Entry(Soldier unit,int index){Unit=unit;Index=index;}
    }
    internal sealed class SwitchState
    {
        internal readonly Soldier Actor;
        internal readonly Soldier? Displaced;
        internal readonly Seats Seat;
        internal readonly Seats? Destination;
        internal readonly Transform? Parent;
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal readonly int Generation;
        internal readonly SwitchState? Previous;
        internal SwitchState(Soldier actor,Seats seat,Seats? destination,int generation)
        {
            Actor=actor;Seat=seat;Destination=destination;Displaced=destination?.unitSet;
            var t=actor.transform;Parent=t.parent;Position=t.localPosition;Rotation=t.localRotation;
            Generation=generation;Previous=switching;
        }
    }
    [ThreadStatic]private static SwitchState? switching;
    private static readonly Dictionary<IntPtr,Entry> tracked=new();
    private static readonly List<Entry> order=new();
    private static int cursor;
    private static float nextPlayer,nextReport;
    private static bool Relevant(Seats? seat)=>RearDeckGun.For(seat?.seatVehicle)!=null;
    private static Entry Track(Soldier unit)
    {
        if(tracked.TryGetValue(unit.Pointer,out var e))return e;
        e=new(unit,order.Count);tracked.Add(unit.Pointer,e);order.Add(e);return e;
    }
    internal static void Begin(Soldier unit,Seats? destination)
    {
        var old=unit.GetCurrentVehicleSeat();
        if(!Relevant(destination)&&!Relevant(old))return;
        RoofGunnerAI.RememberCrewHome(unit,destination);
        var e=Track(unit);e.Generation++;e.Until=Time.unscaledTime+.65f;e.Suspect=IntPtr.Zero;
    }
    internal static bool Ready(Soldier? unit)
    {
        if(unit==null||unit.setOnvehicleCr!=null)return false;
        if(tracked.TryGetValue(unit.Pointer,out var e)&&Time.unscaledTime<e.Until)return false;
        var seat=unit.GetCurrentVehicleSeat();
        return seat==null?!unit.IsOnVehicle():seat.unitSet?.Pointer==unit.Pointer;
    }
    internal static bool ReadyToOperate(Soldier? unit,Seats seat)
    {
        // The 650ms lease protects a second AI seat switch, not an already
        // settled gun's controls. Do retain native asynchronous entry guards.
        return unit!=null&&unit.IsAlive&&unit.setOnvehicleCr==null
            &&unit.GetCurrentVehicleSeat()?.Pointer==seat.Pointer&&seat.unitSet?.Pointer==unit.Pointer;
    }
    internal static bool CanAiSwitch(Soldier unit,Seats? destination)
    {
        if(!Relevant(destination)&&!Relevant(unit.GetCurrentVehicleSeat()))return true;
        if(!Ready(unit))return false;
        var other=destination?.unitSet;
        return other==null||!other.IsAlive||other.Pointer==unit.Pointer||
            (!RoofGunnerAI.HasLease(other)&&Ready(other));
    }
    internal static SwitchState? CaptureSwitch(Soldier unit,Seats? destination)
    {
        var seat=unit.GetCurrentVehicleSeat();
        if(seat==null||(!Relevant(seat)&&!Relevant(destination))||!unit.IsAlive||
            seat.unitSet?.Pointer!=unit.Pointer||unit.GetSyncher()?.OwnSyncher!=true)return null;
        var e=Track(unit);
        var state=new SwitchState(unit,seat,destination,e.Generation);
        if(state.Displaced!=null)Track(state.Displaced);
        switching=state;return state;
    }
    internal static bool CompletingPlayerSwap(Vehicle vehicle,int index,Soldier unit)
    {
        // SwitchSeat makes TWO GetOnVehicle calls. A roof assignment must not
        // veto the displaced AI's second leg after the player already took its
        // seat; otherwise both soldiers point at the player's new station.
        var s=switching;
        return s!=null&&s.Displaced?.Pointer==unit.Pointer&&
            PlayerController.currentController?.ControlledCharacter?.Pointer==s.Actor.Pointer&&
            s.Actor.GetCurrentVehicleSeat()?.Pointer==s.Destination?.Pointer&&
            s.Destination?.unitSet?.Pointer==s.Actor.Pointer&&
            s.Seat.seatVehicle?.Pointer==vehicle.Pointer&&s.Seat.seatID==index&&
            (s.Seat.unitSet==null||s.Seat.unitSet.Pointer==unit.Pointer);
    }
    internal static void EndSwitch(SwitchState? state)
    {if(state!=null&&ReferenceEquals(switching,state))switching=state.Previous;}
    internal static void FinishSwitch(Soldier unit,SwitchState? state)
    {
        if(state is not {} s||unit==null||!unit.IsAlive||!unit.IsOnVehicle()||unit.setOnvehicleCr!=null||
            !tracked.TryGetValue(unit.Pointer,out var e)||e.Generation!=s.Generation||
            unit.GetCurrentVehicleSeat()?.Pointer!=s.Seat.Pointer||unit.GetSyncher()?.OwnSyncher!=true)return;
        // No SetOnVehicle happened, and the soldier still names the old seat.
        // Only undo SwitchSeat's failed departure; never rewind a newer request.
        if(s.Seat.unitSet!=null&&s.Seat.unitSet.Pointer!=unit.Pointer)return;
        if(!UniqueSeat(unit,s.Seat))return;
        bool missing=s.Seat.unitSet==null;
        s.Seat.unitSet=unit;
        if(s.Parent!=null)
        {
            var t=unit.transform;t.SetParent(s.Parent,false);
            t.localPosition=s.Position;t.localRotation=s.Rotation;
        }
        e.Suspect=IntPtr.Zero;
        if(missing)Report(unit,s.Seat,"rejected switch restored");
    }
    private static bool UniqueSeat(Soldier unit,Seats seat)
    {
        var slots=seat.seatVehicle?.seats;if(slots==null)return false;
        bool member=false;
        foreach(var slot in slots)
        {
            if(slot==null)continue;
            if(slot.Pointer==seat.Pointer)member=true;
            else if(slot.unitSet?.Pointer==unit.Pointer)return false;
        }
        return member;
    }
    internal static void CheckCrew()
    {
        float now=Time.unscaledTime;
        // Also discover the local actor after changing controlled character.
        if(now>=nextPlayer)
        {
            nextPlayer=now+.5f;var player=PlayerController.currentController?.ControlledCharacter;
            if(player!=null&&Relevant(player.GetCurrentVehicleSeat()))Track(player);
        }
        // Bounded work with no scene search or per-frame list allocation.
        int budget=Math.Min(8,order.Count);
        for(int i=0;i<budget&&order.Count>0;i++)
        {
            if(cursor>=order.Count)cursor=0;
            var e=order[cursor++];if(now<e.NextCheck)continue;e.NextCheck=now+.5f;
            try{Check(e,now);}catch(Exception error)
            {e.Suspect=IntPtr.Zero;e.NextCheck=now+10;Compatibility.Error("Roof seat association","crew reconciliation",error);}
        }
    }
    private static void Check(Entry e,float now)
    {
        var unit=e.Unit;
        if(unit==null||!unit.IsAlive){Remove(e);return;}
        if(unit.setOnvehicleCr!=null||now<e.Until){e.Suspect=IntPtr.Zero;return;}
        var seat=unit.GetCurrentVehicleSeat();
        if(!unit.IsOnVehicle()||seat==null||!Relevant(seat)){Remove(e);return;}
        if(unit.GetSyncher()?.OwnSyncher!=true||seat.unitSet!=null){e.Suspect=IntPtr.Zero;return;}
        // Two consecutive settled observations of the same empty native slot.
        if(e.Suspect!=seat.Pointer){e.Suspect=seat.Pointer;return;}
        if(!UniqueSeat(unit,seat))return;
        seat.unitSet=unit;e.Suspect=IntPtr.Zero;
        Report(unit,seat,"settled empty occupant restored");
    }
    private static void Report(Soldier unit,Seats seat,string reason)
    {
        var pc=PlayerController.currentController;bool player=pc?.ControlledCharacter?.Pointer==unit.Pointer;
        if(player)
        {
            pc!.selectedVehicleTurret=seat.seatID;
            if(VehicleGUI.instance!=null)VehicleGUI.SetVehicleGUIEnabled(seat,seat.seatVehicle.name_id);
        }
        if(Time.unscaledTime<nextReport)return;nextReport=Time.unscaledTime+30;
        Plugin.Logger.LogWarning($"Roof seat association restored: {seat.seatVehicle.name_id}; seat={seat.seatID}; actor={(player?"player":"AI")}; {reason}; no crew displaced");
    }
    private static void Remove(Entry e)
    {
        tracked.Remove(e.Unit.Pointer);int last=order.Count-1;
        if(e.Index!=last){var moved=order[last];order[e.Index]=moved;moved.Index=e.Index;}
        order.RemoveAt(last);
    }
    internal static void Clear(){tracked.Clear();order.Clear();cursor=0;switching=null;nextPlayer=nextReport=0;}
    internal static void Forget(Soldier unit){if(tracked.TryGetValue(unit.Pointer,out var e))Remove(e);}
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetOnVehicle))]
internal static class RoofSeatTransitionStart
{private static void Prefix(Soldier __instance,Seats __0)=>RoofSeatTransitions.Begin(__instance,__0);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.OnDestroy))]
internal static class RoofSeatTransitionForget
{private static void Prefix(Soldier __instance)=>RoofSeatTransitions.Forget(__instance);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SwitchSeat))]
internal static class RoofSeatSwitchIntegrity
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(Soldier __instance,Seats __0,out RoofSeatTransitions.SwitchState? __state)
    {
        __state=null;
        try{__state=RoofSeatTransitions.CaptureSwitch(__instance,__0);}
        catch(Exception e){Compatibility.Error("Roof seat association","switch capture",e);}
    }
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Soldier __instance,RoofSeatTransitions.SwitchState? __state,bool __runOriginal)
    {
        try{if(__runOriginal)RoofSeatTransitions.FinishSwitch(__instance,__state);}
        catch(Exception e){Compatibility.Error("Roof seat association","switch completion",e);}
    }
    private static void Finalizer(RoofSeatTransitions.SwitchState? __state)=>RoofSeatTransitions.EndSwitch(__state);
}
