using UnityEngine;

namespace ERRFO;

internal static partial class P51Volley
{
    private sealed class GunRegistration
    {
        internal IntPtr Vehicle,Slots;
        internal RegistrationSlot[] Entries=Array.Empty<RegistrationSlot>();
        internal int Revision,Frame=-1;
        internal float RetryAt;
        internal bool CannonReady,OnPlane;
    }
    private readonly record struct RegistrationSlot(IntPtr Weapon,IntPtr Data,IntPtr Barrels,P51VolleyState? State);
    private static readonly Dictionary<IntPtr,GunRegistration> registrations=new();
    private static int registrationRevision;

    // Include unsupported slots: a bomb/ordinary MG beside a registered gun
    // must not cause profile/name allocation at every HoldFire/Shoot entry.
    // Negative results expire; late profile/name readiness is never permanent.
    private static bool RefreshRegistration(TurretGun gun,Vehicle vehicle)
    {
        if(!registrations.TryGetValue(gun.Pointer,out var cached)
            ||cached.Vehicle!=vehicle.Pointer||cached.Revision!=registrationRevision
            ||cached.CannonReady!=AircraftCannonData.Ready||Time.unscaledTime>=cached.RetryAt)return false;
        var slots=gun.weapons;
        if(slots==null||slots.Pointer!=cached.Slots||slots.Length!=cached.Entries.Length)return false;
        int frame=Time.frameCount;
        bool refresh=cached.Frame!=frame;
        for(int i=0;i<slots.Length;i++)
        {
            var weapon=slots[i];var entry=cached.Entries[i];
            if(weapon?.Pointer!=entry.Weapon||weapon?.data?.Pointer!=entry.Data
                ||weapon?.firePosMulti?.Pointer!=entry.Barrels)return false;
            if(refresh&&entry.State is {} state)
            {
                if(weapon!.roundPerMinute!=state.Spec.Rpm)weapon.roundPerMinute=state.Spec.Rpm;
                AircraftMgDispersion.Apply(state);
            }
        }
        cached.Frame=frame;return true;
    }
    private static void RememberRegistration(TurretGun gun,Vehicle vehicle)
    {
        var slots=gun.weapons;
        if(slots==null||slots.Length==0||!AircraftCannonData.Ready)return;
        if(!registrations.TryGetValue(gun.Pointer,out var cached))registrations[gun.Pointer]=cached=new();
        if(cached.Entries.Length!=slots.Length)cached.Entries=new RegistrationSlot[slots.Length];
        bool unknown=false;
        for(int i=0;i<slots.Length;i++)
        {
            var weapon=slots[i];var data=weapon?.data;var barrels=weapon?.firePosMulti;
            // Incomplete Awake/variant setup retries immediately.
            if(weapon==null||data==null||barrels==null){registrations.Remove(gun.Pointer);return;}
            weapons.TryGetValue(weapon.Pointer,out var state);
            if(state!=null&&(state.Gun.Pointer!=gun.Pointer||state.Vehicle?.Pointer!=vehicle.Pointer
                ||state.RegisteredData!=data.Pointer||state.Barrels.Pointer!=barrels.Pointer))
            {registrations.Remove(gun.Pointer);return;}
            unknown|=state==null;
            cached.Entries[i]=new(weapon.Pointer,data.Pointer,barrels.Pointer,state);
        }
        cached.Vehicle=vehicle.Pointer;cached.Slots=slots.Pointer;
        cached.OnPlane=NativeVehicleViews.Is<VehiclePlane>(vehicle);
        cached.Revision=registrationRevision;cached.CannonReady=AircraftCannonData.Ready;
        cached.Frame=Time.frameCount;cached.RetryAt=unknown?Time.unscaledTime+1f:float.PositiveInfinity;
    }
    private static bool IsDriverGun(Vehicle vehicle,TurretGun gun)
    {
        var seats=vehicle.seats;if(seats==null)return false;
        for(int i=0;i<seats.Length;i++)
        {var seat=seats[i];if(seat!=null&&seat.isDriver&&seat.connectedTurret?.Pointer==gun.Pointer)return true;}
        return false;
    }
}
