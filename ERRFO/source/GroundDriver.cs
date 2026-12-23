using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class GroundDriver
{
    internal sealed class Queries
    {
        internal int Depth;
        internal bool SeatRead,AliveRead,PlayerRead,ControlRead,OwnerRead,PhysicsRead,Observed,LocalPlayerValidRead;
        internal Soldier? Seat,Player;
        // Keep the two weak-pool views reachable only for this vehicle.
        // The array, slot and occupant are still fetched anew for every query.
        internal Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Seats>? SeatArray;
        internal Seats? DriverSeat;
        internal Soldier? Occupant;
        internal bool Alive,Control,Owner,Physics,LocalPlayerValid;
        internal bool VitalRead;
        internal VitalStatus Vital;
        internal void Invalidate()
        { SeatRead=AliveRead=PlayerRead=ControlRead=OwnerRead=PhysicsRead=Observed=LocalPlayerValidRead=VitalRead=false;Seat=Player=null; }
    }
    internal readonly record struct VitalStatus(bool Engine,bool Fuel,bool Hull)
    {internal bool Alive=>Engine&&Fuel&&Hull;}
    private static bool vitalCache;
    internal static void Initialize()=>vitalCache=Compatibility.HasHook(nameof(GroundVitalMutation));
    internal static void EngineGateSkipped(){}
    private static VitalStatus ReadVital(GroundMotion.State state)
    {
        var v=state.Vehicle;return new((short)v.engineLife>0,(short)v.fueltankLife>0,(short)v.life_total>0);
    }
    internal static VitalStatus Vitals(GroundMotion.State state)
    {
        var q=state.DriverQueries;if(!vitalCache||q.Depth==0)return ReadVital(state);
        if(!q.VitalRead){q.Vital=ReadVital(state);q.VitalRead=true;}
        else {}
        return q.Vital;
    }
    internal readonly struct QueryScope : IDisposable
    {
        private readonly Queries queries;
        internal QueryScope(Queries value)
        {queries=value;if(queries.Depth++==0)queries.Invalidate();}
        public void Dispose(){if(--queries.Depth==0)queries.Invalidate();}
    }
    // Deliberately scoped to a managed calculation, not a rendered/physics
    // frame: seat changes and native owner refreshes can occur within a frame.
    internal static QueryScope Query(GroundMotion.State state)=>new(state.DriverQueries);
    internal static void Invalidate(GroundMotion.State state)=>state.DriverQueries.Invalidate();
    private static Soldier? Player(GroundMotion.State state)
    {
        var q=state.DriverQueries;
        if(q.Depth==0){return PlayerController.currentController?.ControlledCharacter;}
        if(!q.PlayerRead){q.Player=PlayerController.currentController?.ControlledCharacter;q.PlayerRead=true;}
        return q.Player;
    }
    internal static Soldier? SeatDriver(GroundMotion.State state)
    {
        var q=state.DriverQueries;
        if(q.Depth==0)return ReadSeatDriver(state);
        if(!q.SeatRead){q.Seat=ReadSeatDriver(state);q.SeatRead=true;}
        return q.Seat;
    }
    private static Soldier? ReadSeatDriver(GroundMotion.State state)
    {
        var q=state.DriverQueries;
        var seats=LiveSeatFields.Array(state.Vehicle,ref q.SeatArray);
        if(seats is not {Length:>0}){q.DriverSeat=null;q.Occupant=null;return null;}
        var seat=q.DriverSeat=seats[0];
        if(seat is null){q.Occupant=null;return null;}
        var driver=LiveSeatFields.Occupant(seat,ref q.Occupant);
        // Diagnostic leases lend the local soldier to empty seats during native
        // calls. They are not a real driver arrival/departure (or a driver death).
        if(driver!=null&&driver.Pointer==Player(state)?.Pointer
            &&driver.GetCurrentVehicleSeat()?.Pointer!=seat.Pointer)return null;
        return driver;
    }
    internal static Vector2 PolledInput(Vector2 input,bool tank,bool backTrackSteeringInverted)
    {
        // Matches PlayerController.Update: false flips tracked steering when
        // reverse input is below -0.15. Native Move inputs are already converted.
        if(tank&&!backTrackSteeringInverted&&input.y<-.15f)input.x=-input.x;
        return input;
    }
    private static bool DriverAlive(GroundMotion.State state)
    {
        var q=state.DriverQueries;
        if(q.Depth==0)return SeatDriver(state)?.IsAlive==true;
        if(!q.AliveRead){q.Alive=SeatDriver(state)?.IsAlive==true;q.AliveRead=true;}
        return q.Alive;
    }
    internal static bool PlayerControls(GroundMotion.State state)
    {
        using var scope=Query(state);
        var q=state.DriverQueries;
        if(!q.ControlRead){q.Control=CanControl(state,Player(state));q.ControlRead=true;}
        return q.Control;
    }
    internal static bool HasLiveControl(GroundMotion.State state)
    {
        using var scope=Query(state);
        return DriverAlive(state)||GroundMotion.PlayerDriving(state);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static bool CanControl(GroundMotion.State state,Soldier? player)
    {
        using var scope=Query(state);
        if(player==null)return false;
        var q=state.DriverQueries;
        if(player.Pointer==Player(state)?.Pointer)
        {
            if(!q.LocalPlayerValidRead)
            {q.LocalPlayerValid=player.IsAlive&&player.GetCurrentVehicle()?.Pointer==state.Vehicle.Pointer;q.LocalPlayerValidRead=true;}
            if(!q.LocalPlayerValid)return false;
        }
        else if(!player.IsAlive||player.GetCurrentVehicle()?.Pointer!=state.Vehicle.Pointer)return false;
        var driver=SeatDriver(state);
        return driver?.Pointer==player.Pointer
            ||state.Vehicle.playerCanDriveFromAnySeat&&DriverAlive(state);
    }
    internal static bool HasControl(GroundMotion.State state) => HasLiveControl(state) || state.Tank && state.DeathInputActive;
    internal static bool Owns(GroundMotion.State state)
    {
        var q=state.DriverQueries;
        if(q.Depth==0)return ReadOwner(state);
        if(!q.OwnerRead){q.Owner=ReadOwner(state);q.OwnerRead=true;}
        return q.Owner;
    }
    private static bool ReadOwner(GroundMotion.State state)=>state.Vehicle.OwnDriverOrVehicle()
        ||GroundMotion.PlayerDriving(state)||state.Vehicle.GetSyncher()?.OwnSyncher==true;

    private static void ClearPlayer(GroundMotion.State state)
    {
        Invalidate(state);
        state.PlayerInput=Vector2.zero;
        state.LastPlayerCommand=state.LastPolledInput=float.NegativeInfinity;
        state.PlayerHoldBrakeFrame=-1;state.DamagedTrackTorque=0;
    }
    private static void ClearDrive(GroundMotion.State state)
    {
        ClearPlayer(state);
        if(!Owns(state))return;
        state.Vehicle.movingDir=Vector2.zero;state.Vehicle.curTorque=0;
        foreach(var wheel in state.Wheels)if(wheel.Collider!=null)wheel.Collider.motorTorque=0;
    }
    internal static void Observe(GroundMotion.State state)
    {
        using var scope=Query(state);
        if(state.DriverQueries.Observed)return;
        ObserveCore(state);
        state.DriverQueries.Observed=true;
    }
    private static void ObserveCore(GroundMotion.State state)
    {
        var driver=SeatDriver(state);
        if(DriverAlive(state))
        {
            if(state.ObservedDriver?.Pointer!=driver!.Pointer)
            {
                if(state.ObservedDriver!=null||state.DeathInputActive)ClearDrive(state);
                state.ObservedDriver=driver;state.LastDriverInput=Vector2.zero;
            }
            state.DeathInputActive=false;state.DeathInput=Vector2.zero;
            return;
        }
        if(state.ObservedDriver is {} previous)
        {
            bool killed=state.Tank&&previous!=null&&!previous.IsAlive;
            state.DeathInputActive=killed;
            state.DeathInput=killed?state.LastDriverInput:Vector2.zero;
            state.ObservedDriver=null;ClearDrive(state);
        }
        // A corpse or empty seat grants neither ownership nor a faction. Only
        // the local physics owner replays commands, without inventing a driver.
        if(!GroundMotion.PlayerDriving(state)&&Owns(state))
            state.Vehicle.movingDir=state.DeathInputActive?state.DeathInput:Vector2.zero;
    }
    internal static void Remember(GroundMotion.State state)
    {
        using var scope=Query(state);
        if(!state.Tank||state.ObservedDriver?.IsAlive!=true)return;
        var driver=SeatDriver(state);
        if(driver?.Pointer!=state.ObservedDriver.Pointer)return;
        state.LastDriverInput=GroundMotion.PlayerDriving(state)?state.PlayerInput:state.Vehicle.movingDir;
    }
    internal static GroundMotion.State? BeforeDeath(Soldier soldier)
    {
        var state=GroundMotion.FindVehicle(soldier.GetCurrentVehicle());
        if(state!=null)Invalidate(state);
        if(state==null||!state.Tank||SeatDriver(state)?.Pointer!=soldier.Pointer
            ||soldier.GetCurrentVehicleSeat()?.Pointer!=state.Vehicle.seats[0].Pointer)return null;
        // Kill may be entered after life has reached zero, before seat cleanup.
        state.ObservedDriver=soldier;
        state.LastDriverInput=Time.time-state.LastPolledInput<.15f?state.PlayerInput:state.Vehicle.movingDir;
        return state;
    }
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.Kill))]
internal static class GroundDriverDeathPatch
{
    private static void Prefix(Soldier __instance,out GroundMotion.State? __state)
    {
        __state=null;
        try{__state=GroundDriver.BeforeDeath(__instance);}
        catch(Exception e){Compatibility.Error("GroundDriver","capture-death",e);}
    }
    private static Exception? Finalizer(GroundMotion.State? __state,Exception? __exception)
    {
        if(__state!=null)try{GroundDriver.Invalidate(__state);GroundDriver.Observe(__state);}catch(Exception e){GroundMotion.Fail(__state,e);}
        return __exception;
    }
}
