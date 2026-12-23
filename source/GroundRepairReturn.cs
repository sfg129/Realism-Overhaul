using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(Soldier), nameof(Soldier.RepairVehicle))]
internal static class GroundRepairReturn
{
    internal sealed class Request
    {
        internal readonly Soldier Unit;
        internal readonly VehicleRepairTask Task;
        internal readonly Vehicle Vehicle;
        internal readonly Squad Squad;
        internal readonly bool Crew;
        private readonly Order order;
        private readonly IntPtr squadTask;
        private readonly Vector3 orderPoint;
        internal bool Completed,Cancelled,Started;
        internal float Deadline;
        internal Request(Soldier unit,VehicleRepairTask task,Vehicle vehicle,Squad squad)
        {
            Unit=unit;Task=task;Vehicle=vehicle;Squad=squad;
            Crew=squad.IsVehicleCrew&&(task.getOnVehicleAfter||VehicleCrewMembership.Belongs(vehicle,unit));
            order=squad.order;squadTask=squad.currentTask?.Pointer??IntPtr.Zero;
            orderPoint=squad.moveOrderPosition;
        }
        
        internal string? StopReason()
        {
            if(Cancelled)return "explicit-leave-order";
            if(Unit==null||!Unit.IsAlive)return "unit-unavailable";
            if(!Unit.IsAI()||RepairFacing.PlayerControls(Unit))return "player-takeover";
            if(Unit.GetSyncher()?.OwnSyncher!=true)return "ownership-changed";
            if(Unit.IsOnVehicle())return Unit.GetCurrentVehicle()?.Pointer==Vehicle.Pointer?"boarded":"boarded-other-vehicle";
            if(Vehicle==null||!Vehicle.IsActive())return "vehicle-unavailable";
            if(Vehicle.IsLocked())return "vehicle-locked";
            if(Squad==null||Unit.joinedSquad?.Pointer!=Squad.Pointer)return "squad-changed";
            if(Squad.order!=order)return "order-changed";
            // Crew mission tasks and follow points change normally as the
            // vehicle/leader moves. Neither is a dismount command.
            if((!Crew||order!=Order.follow)&&(Squad.moveOrderPosition-orderPoint).sqrMagnitude>1)return "order-point-changed";
            if(!Crew&&(Squad.currentTask?.Pointer??IntPtr.Zero)!=squadTask)return "infantry-task-changed";
            if(ResourcesManager.IsEnemyFaction(Unit.faction,Vehicle.GetVehicleFaction()))return "vehicle-hostile";
            var destination=Unit.targetDestination;
            if(destination?.TryCast<VehicleRepairTask>() is {} repair&&repair.vehToRepair?.Pointer!=Vehicle.Pointer)
                return "different-repair";
            if(destination?.TryCast<Vehicle>() is {} other&&other.Pointer!=Vehicle.Pointer)return "different-vehicle-order";
            return null;
        }
    }
    [ThreadStatic] internal static Request? Current;
    private static readonly Dictionary<IntPtr,Request> active=new();
    private static void Prefix(Soldier __instance,Vehicle __0,out Request? __state)
    {
        __state=Current;Current=null;
        try
        {
            if(__0==null||__0.IsAirVehicle()||!__instance.IsAI()||__instance.GetSyncher()?.OwnSyncher!=true
                ||RepairFacing.PlayerControls(__instance)
                ||__instance.joinedSquad is not {} squad
                ||__instance.targetDestination?.TryCast<VehicleRepairTask>() is not {} task
                ||task.vehToRepair?.Pointer!=__0.Pointer)return;
            bool belongs=VehicleCrewMembership.Belongs(__0,__instance);
            if(!task.getOnVehicleAfter&&!belongs)return;
            RoofGunnerAI.ReleaseForRepair(__instance,__0);
            Current=new Request(__instance,task,__0,squad);
        }
        catch(Exception e){Compatibility.Error("GroundRepairReturn","capture",e);}
    }
    private static void Finalizer(Request? __state)=>Current=__state;
    internal static void Started(Request? request)
    {
        if(request==null||request.Started||request.Unit==null)return;
        try
        {
            request.Started=true;request.Deadline=Time.time+90;
            active[request.Unit.Pointer]=request;
            request.Unit.StartCoroutine(ReturnAfterRepair(request).WrapToIl2Cpp());
        }
        catch(Exception e)
        {
            active.Remove(request.Unit.Pointer);
            Compatibility.Error("GroundRepairReturn","start bounded return",e);
        }
    }
    internal static void Completed(Request? request)
    {
        if(request==null)return;
        Started(request);request.Completed=true;request.Deadline=Time.time+30;
        
    }
    internal static void Cancel(Squad squad,Vehicle? vehicle=null)
    {
        foreach(var request in active.Values)
            if(request.Squad.Pointer==squad.Pointer&&(vehicle==null||request.Vehicle.Pointer==vehicle.Pointer))
            {request.Cancelled=true;}
    }
    internal static void Forget(Vehicle vehicle)
    {
        foreach(var pair in active.Where(p=>p.Value.Vehicle.Pointer==vehicle.Pointer).ToArray())
        {pair.Value.Cancelled=true;active.Remove(pair.Key);}
    }
    internal static void Forget(Soldier unit)
    {if(active.Remove(unit.Pointer,out var request)){}}
    private static IEnumerator ReturnAfterRepair(Request request)
    {
        var step=new WaitForSeconds(.5f);
        try
        {
            yield return null;
            while(Time.time<=request.Deadline)
            {
                if(!active.TryGetValue(request.Unit.Pointer,out var latest)||!ReferenceEquals(latest,request))yield break;
                bool retry;
                try{retry=TryBoard(request);}
                catch(Exception e)
                {Compatibility.Error("GroundRepairReturn","board after repair",e);yield break;}
                if(!retry)yield break;
                yield return step;
            }
            
        }
        finally
        {
            if(active.TryGetValue(request.Unit.Pointer,out var latest)&&ReferenceEquals(latest,request))active.Remove(request.Unit.Pointer);
        }
    }
    internal static bool TryBoard(Request request)
    {
        if(request.StopReason() is {} stop){return false;}
        if(!request.Completed){return true;}
        if(request.Task.VehicleStillneedsRepair){return true;}
        var unit=request.Unit;var target=request.Vehicle;
        if(unit.IsEnteringOnVehicle()||unit.IsExitingFromVehicle()||unit.setOnvehicleCr!=null)
        {return true;}
        // Follow a moving vehicle, not the old four-metre repair location.
        if((unit.transform.position-target.transform.position).sqrMagnitude>1600)
        {return false;}
        RoofGunnerAI.ReleaseForRepair(unit,target);
        if(unit.targetDestination?.Pointer!=target.Pointer)unit.CoverPosition(target.Cast<AiDestination>());
        if(unit.targetDestination?.Pointer!=target.Pointer)
        {return true;}
        bool accepted=target.GetOnVehicleBestPos(unit);
        
        // Keep watching until seated: native entry/pathing can be cancelled.
        return !unit.IsOnVehicle();
    }
}

[HarmonyPatch(typeof(Squad),nameof(Squad.OrderLeaveAllVehiclesAndCovers))]
internal static class GroundRepairLeaveAll
{private static void Prefix(Squad __instance)=>GroundRepairReturn.Cancel(__instance);}
[HarmonyPatch(typeof(Squad),nameof(Squad.OrderLeaveVehicle))]
internal static class GroundRepairLeaveVehicle
{private static void Prefix(Squad __instance,Vehicle __0)=>GroundRepairReturn.Cancel(__instance,__0);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundRepairReturnVehicleGone
{private static void Prefix(Vehicle __instance)=>GroundRepairReturn.Forget(__instance);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.Kill))]
internal static class GroundRepairReturnUnitGone
{private static void Prefix(Soldier __instance)=>GroundRepairReturn.Forget(__instance);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.OnDestroy))]
internal static class GroundRepairReturnUnitDestroyed
{private static void Prefix(Soldier __instance)=>GroundRepairReturn.Forget(__instance);}
