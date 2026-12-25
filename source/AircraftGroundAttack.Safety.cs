using UnityEngine;
using V=System.Numerics.Vector3;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private static string StationId(Vehicle v)
    {
        var id=v.name_id;
        return ArmorThicknessPolicy.Normalize(FixedWeapon(id)?id:v.gameObject.name);
    }

    private static bool IsStation(Vehicle v)=>!NativeVehicleViews.Is<MovableVehicle>(v) &&
        !NativeVehicleViews.Is<VehicleParachute>(v) && !v.IsAirVehicle() && FixedWeapon(StationId(v));

    private static bool AntiAircraft(Vehicle v)=>v.IsAA() || StationId(v) is
        "Breda37_Tripod_AA" or "MG30_31M Tripod AA" or "MaximMG_AA" or "Flak38 AAW" or
        "Flak38 AA" or "Type 96 aa" or "Ger Flak 88 Shield" or "Ger Flak 88" or
        "Bofors 40mm" or "M45Quadmount" or "Type10 12cm" or "Type10 12cm Shield" or
        "Type98_AA" or "Type98_AA_Wheeled";

    // The accepted pass owns the reservation. Searches and rejected orders
    // never acquire it. A resumed AI must check again before taking control.
    private static string? StationBlock(Vehicle v,IntPtr plane)
    {
        if(!IsStation(v))return null;
        foreach(var pass in passes.Values)
            if(pass.Vehicle!=plane && !pass.Suspended && pass.Mode!=DiveMode.BreakOff &&
               pass.Station?.Weapon.Pointer==v.Pointer)return "station-claimed";
        return !AntiAircraft(v) && RadioManager.GetNearRadio(v.GetCenterOfUnit())!=null
            ?"station-radio":null;
    }

    private static bool Ally(string side,string? other)=>!string.IsNullOrEmpty(other) &&
        (side==other || !ResourcesManager.IsEnemyFaction(side,other));

    private static bool FiniteImpact(Vector3 p)=>float.IsFinite(p.x) && float.IsFinite(p.y) &&
        float.IsFinite(p.z) && p.sqrMagnitude>0;

    private static Il2CppReferenceArray<Collider>? impactBuffer;
    private static bool FriendlyAt(VehiclePlane plane,string side,Vector3 point)
    {
        // Include physical extremities as well as units without an enabled
        // bullet collider. Only entered at the actual release gate.
        var all=impactBuffer??=new Il2CppReferenceArray<Collider>(256);
        int count;
        while((count=Physics.OverlapSphereNonAlloc(point,10f,all,ResourcesManager.bulletMask,
              QueryTriggerInteraction.Ignore))==all.Length)
        {
            if(all.Length>=4096)return true;
            all=impactBuffer=new Il2CppReferenceArray<Collider>(all.Length*2);
        }
        for(int i=0;i<count;i++)
        {
            var c=all[i];
            if(c==null)continue;
            var s=c.GetComponentInParent<Soldier>()??c.GetComponentInParent<BodyPart>()?.unit?.TryCast<Soldier>();
            if(s!=null && s.IsAlive && Ally(side,s.faction))return true;
            var part=c.GetComponent<VehicleDamagablePart>();
            var v=part!=null && part.rootVeh!=null?part.rootVeh:c.GetComponentInParent<Vehicle>();
            if(FriendlyVehicle(v,plane,side))return true;
        }
        var units=Creature.aliveCreatures;
        if(units!=null)for(int i=0,n=units.Count;i<n;i++)
        {
            var u=units[i];
            if(u==null || (u.GetCenterOfUnit()-point).sqrMagnitude>100f)continue;
            if(u.TryCast<Soldier>() is {} s && s!=null && s.IsAlive && Ally(side,s.faction))return true;
        }
        var vehicles=Vehicle.allVehicles;
        if(vehicles!=null)for(int i=0,n=vehicles.Count;i<n;i++)
        {
            var v=vehicles[i];
            if(v!=null && (v.GetCenterOfUnit()-point).sqrMagnitude<=100f && FriendlyVehicle(v,plane,side))return true;
        }
        return false;
    }
    private static bool FriendlyVehicle(Vehicle? v,VehiclePlane plane,string side)=>
        v!=null && v.Pointer!=plane.Pointer && v.life>0 && v.gameObject.activeInHierarchy &&
        !(v.IsEmpty() && IsStation(v)) && Ally(side,v.GetVehicleFaction());

    // Shared across pilots only while a ground strafe is actually being checked.
    // Cache positions, never the result for a particular nose direction.
    private static readonly List<(IntPtr Id,V Point,string Side)> coneUnits=new();
    private static float coneStamp=float.NegativeInfinity;
    private static void SampleCone(float now)
    {
        if(now-coneStamp is >=0 and <.05f)return;
        coneUnits.Clear();
        var units=Creature.aliveCreatures;
        if(units!=null)for(int i=0,n=units.Count;i<n;i++)
        {
            var u=units[i];
            if(u==null || (u as Soldier??u.TryCast<Soldier>()) is not {} s || s==null || !s.IsAlive ||
                (s.IsOnVehicle() && !s.FallingWithParachute()))continue;
            coneUnits.Add((s.Pointer,N(s.GetCenterOfUnit()),s.faction));
        }
        var vehicles=Vehicle.allVehicles;
        if(vehicles!=null)for(int i=0,n=vehicles.Count;i<n;i++)
        {
            var v=vehicles[i];
            if(v==null || !v.IsAirVehicle() || v.life<=0 || !v.gameObject.activeInHierarchy ||
               NativeVehicleViews.As<VehiclePlane>(v) is {isGrounded:true})continue;
            coneUnits.Add((v.Pointer,N(v.GetCenterOfUnit()),v.GetVehicleFaction()));
        }
        coneStamp=now;
    }
    private static bool InsideCone(V nose,V offset)
    {
        float forward=V.Dot(nose,offset);
        return forward>0 && forward*forward>=.99240386f*offset.LengthSquared(); // cos²(5°)
    }
    private static bool FriendlyAhead(VehiclePlane plane,string side)
    {
        SampleCone(Time.time);
        var tr=plane.transform;
        var origin=N(tr.position);
        var nose=N(tr.forward);
        var id=plane.Pointer;
        foreach(var u in coneUnits)
            if(u.Id!=id && InsideCone(nose,u.Point-origin) && Ally(side,u.Side))return true;
        return false;
    }
    private static void HoldStrafe(AIPlane ai,Pass pass)
    {
        bool hold=FriendlyAhead(ai.veh,ai.veh.GetVehicleFaction());
        if(!pass.Schedule.SetHold(Time.time,hold))return;
        if(hold)SilencePilot(ai);
        Observe(ai,hold?"strafe-friendly":"strafe-clear",pass);
    }
}
