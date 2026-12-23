using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Command-only support for native open MG seats. Their native targeting,
// seating and suppression behavior remain in charge outside the forced period.
internal static class NativeRoofCover
{
    private sealed class OrderState
    {
        internal readonly Vehicle Vehicle;
        internal readonly Seats[] Seats;
        internal readonly IntPtr[] Guns;
        internal float Until;
        internal OrderState(Vehicle vehicle,Seats[] seats,float until){Vehicle=vehicle;Seats=seats;Guns=seats.Select(s=>s.connectedTurret.Pointer).ToArray();Until=until;}
    }
    private static readonly Dictionary<IntPtr,OrderState> orders=new();
    private static readonly Dictionary<IntPtr,OrderState> guns=new();
    internal static bool HasAny=>guns.Count!=0;
    private static readonly List<IntPtr> expired=new();
    private static float nextTick;
    private static bool Eligible(Seats? seat)
    {
        if(seat?.seat?.canCrouch!=true||seat.connectedTurret?.TryCast<TurretGun>() is not {} gun)return false;
        if(gun.weapons==null)return false;
        foreach(var w in gun.weapons)
        {
            var ammo=w?.ammos??w?.data?.ammos;
            if(ammo==null)continue;
            foreach(var slot in ammo)if(slot?.GetBulletData() is {} b&&b.caliber>0&&b.caliber<20)return true;
        }
        return false;
    }
    internal static bool Supports(Vehicle vehicle)
    {
        if(vehicle.TryCast<MovableVehicle>()==null||vehicle.TryCast<VehiclePlane>()!=null||vehicle.seats==null)return false;
        foreach(var seat in vehicle.seats)if(Eligible(seat))return true;
        return false;
    }
    internal static void Set(Vehicle vehicle,bool hidden)
    {
        Forget(vehicle);
        if(!Supports(vehicle))return;
        var seats=vehicle.seats.Where(Eligible).ToArray();
        if(!hidden)
        {
            foreach(var seat in seats)Release(seat);
            return;
        }
        var state=new OrderState(vehicle,seats,CoverOrderSettings.Until(Time.time));
        orders[vehicle.Pointer]=state;
        foreach(var gun in state.Guns)guns[gun]=state;
        Enforce(state);
    }
    private static void Enforce(OrderState state)
    {
        foreach(var seat in state.Seats)
        {
            var unit=seat.unitSet;
            if(!RoofGunnerAI.Ai(unit)||unit!.GetCurrentVehicleSeat()?.Pointer!=seat.Pointer||unit.is_in_exit_veh_animation)continue;
            seat.connectedTurret?.TryCast<TurretGun>()?.StopFire();
            if(unit.Pose!=SoldierPose.Crouch)unit.SetPoseVehicle(false);
        }
    }
    private static void Release(Seats seat)
    {
        var unit=seat.unitSet;
        if(!RoofGunnerAI.Ai(unit)||unit!.GetCurrentVehicleSeat()?.Pointer!=seat.Pointer||unit.is_in_exit_veh_animation)return;
        if(unit.GetSuppressionValue()<30&&unit.Pose==SoldierPose.Crouch)unit.SetPoseVehicle(true);
        var ai=seat.connectedTurret?.GetTurretAI();
        if(ai!=null)ai.nextRefreshTime=0;
    }
    internal static void Tick()
    {
        if(orders.Count==0||Time.time<nextTick)return;
        nextTick=Time.time+.15f;expired.Clear();
        foreach(var pair in orders)
        {
            var state=pair.Value;
            if(state.Vehicle==null||Time.time>=state.Until){expired.Add(pair.Key);continue;}
            try{Enforce(state);}catch(Exception e){expired.Add(pair.Key);Compatibility.Error("Roof cover order","native MG",e);}
        }
        foreach(var key in expired)
        {
            var state=orders[key];Remove(key,state);
            if(state.Vehicle==null)continue;
            try{foreach(var seat in state.Seats)Release(seat);}catch(Exception e){Compatibility.Error("Roof cover order","release",e);}
        }
    }
    internal static bool Autopilot(TurretAI ai,Soldier user)
    {
        if(guns.Count==0||ai.turret==null||!guns.TryGetValue(ai.turret.Pointer,out var state)||Time.time>=state.Until||!RoofGunnerAI.Ai(user))return true;
        ai.turret.SetGunTriggerPressed(false,user);
        return false;
    }
    internal static void Pose(Soldier unit,ref bool standing)
    {
        if(!standing||guns.Count==0||!RoofGunnerAI.Ai(unit))return;
        var seat=unit.GetCurrentVehicleSeat();
        if(seat?.connectedTurret!=null&&guns.TryGetValue(seat.connectedTurret.Pointer,out var state)&&Time.time<state.Until)standing=false;
    }
    private static void Remove(IntPtr key,OrderState state)
    {
        orders.Remove(key);
        foreach(var gun in state.Guns)guns.Remove(gun);
    }
    internal static void Forget(Vehicle vehicle)
    {
        if(orders.TryGetValue(vehicle.Pointer,out var state))Remove(vehicle.Pointer,state);
    }
    internal static void Clear(){orders.Clear();guns.Clear();expired.Clear();nextTick=0;}
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetPoseVehicle))]
internal static class NativeRoofCoverPose
{
    private static void Prefix(Soldier __instance,ref bool __0)=>NativeRoofCover.Pose(__instance,ref __0);
}
