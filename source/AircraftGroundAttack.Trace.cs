#if AIR_DECISIONS
using UnityEngine;
using System.Text;
using System.Globalization;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private static AircraftDecisionLog? flightLog;
    private static bool traceWarned;
    private static int nextPass;
    private const string Header=
        "time\tframe\tplane\tmodel\tfaction\tevent\tstate\tstateSec\tmode\ttarget\ttargetModel\tarmor\tfollow\tswitchIn"+
        "\tx\ty\tz\tspeed\tvy\theading\tpitch\tthrottle\tcommand\tmaxHeight\tengine\tgear\tactive"+
        "\twpX\twpY\twpZ\twpDist\twpHoriz\twpDY\twpAngle\twpClosing\twpBest"+
        "\tgoalX\tgoalY\tgoalZ\tgoalDist\tgoalHeight\tgoalAngle\tbombs\tweaponSlot\ttrigger\tammoBySlot"+
        "\tprofile\tangle\tplannedSpeed\tlaunchHeight\tlaunchRange\tfloor\teta\trail\tmiss\ttolerance\treqSlot\tshots\tgate"+
        "\tpreviousGate\tpulloutFloor\tlaunchRequests\texitRemaining\tturnDegrees\tpassId\tstationId\tstationModel\tseatId\tgunnerId\tgunnerAlive\tgunnerVehicle"+
        "\tseatOccupant\tgunnerSide\tstationSide\tstationLife\tstationDisabled\tstationActive\tstationHierarchyActive";
    private sealed class Track
    {
        internal int Id;
        internal FlightState State=(FlightState)(-1);
        internal float Entered,Next,Best=float.PositiveInfinity;
        internal Vector3 Waypoint;
        internal bool Follow;
        internal string? Event;
        internal float RepeatAt;
        internal float Heading,Turn;
    }
    private static readonly Dictionary<IntPtr,Track> tracks=new();

    private static void StartDecisionTrace()
    {
        try
        {
            var log=new AircraftDecisionLog(Path.Combine(BepInEx.Paths.BepInExRootPath,"performance-recordings"),Header);
            flightLog=log;
            AppDomain.CurrentDomain.ProcessExit+=(_,_)=>log.Finish("exit");
            Plugin.Logger.LogInfo("Aircraft decisions only -> "+log.Folder);
        }
        catch(Exception e){Plugin.Logger.LogWarning("Cannot open aircraft trace: "+e.Message);return;}
        // Observe the actual results. Do not ask the AI to re-run decisions.
        try
        {
            Patch(typeof(AIPlane), "NeedRefill", null, nameof(RefillDecision));
            Patch(typeof(AIPlane), "TooFarFromBattleArea", null, nameof(LeashDecision));
            Patch(typeof(AIPlane), "ExitDive", nameof(BeforeExit));
            Patch(typeof(VehiclePlane), "DropBombs", null, nameof(AfterBombs));
            Patch(typeof(AIPlane), "SetFlyAroundConquerArea", null, nameof(AfterPatrol));
            Patch(typeof(AIPlane), "GetBestAircraftVisibleEnemy", null, nameof(AfterSearch));
        }
        catch(Exception e){Plugin.Logger.LogWarning("Optional AI decision probes unavailable: "+e.Message);}
    }
    // Capture the last gate before native code clears the pass or moves the waypoint.
    private static void BeforeExit(AIPlane __instance)=>Observe(__instance,"exit-dive");
    private static void AfterPatrol(AIPlane __instance)=>Observe(__instance,"resume-patrol");
    private static void AfterSearch(AIPlane __instance,Spottable? __result)
    {
        if(lookingForAir || current?.Pointer!=__instance.Pointer)return;
        Observe(__instance,__result is null?"search-empty":"search-found");
        if(__result!=null)Choice(__instance,"native",__result,search.Vehicle?.Cast<Spottable>(),0);
    }
    static partial void Choice(AIPlane ai,string action,Spottable? before,Spottable? after,int reserve,string? reason)
    {
        if(flightLog==null || flightLog.Closed)return;
        static string Id(Spottable? t)
        {
            if(t==null)return "-";
            if(t.TryCast<Soldier>() is {} s)return s==null?"lost":$"s{s.GetInstanceID()}";
            if(t.TryCast<Vehicle>() is {} v)return v==null?"lost":$"v{v.GetInstanceID()}";
            return "other";
        }
        try{Observe(ai,$"{action}:{reason??"ok"}:{Id(before)}>{Id(after)}:n={reserve}");}
        catch(Exception){Observe(ai,"contact-unreadable");}
    }
    private static void RefillDecision(AIPlane __instance,bool __result)
    {
        if(__result&&current?.Pointer==__instance.Pointer)Observe(__instance,"native-refill");
    }
    private static void LeashDecision(AIPlane __instance,bool __result)
    {
        if(__result&&current?.Pointer==__instance.Pointer)Observe(__instance,"native-leash");
    }
    static partial void ForgetAircraft(IntPtr vehicle)=>tracks.Remove(vehicle);

    private static string Field(string? value)
    {
        if(string.IsNullOrEmpty(value))return "-";
        return value[..Math.Min(value.Length,80)].Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
    }
    private static void XYZ(StringBuilder b,Vector3 v)=>b.Append(CultureInfo.InvariantCulture,$"\t{v.x:F1}\t{v.y:F1}\t{v.z:F1}");

    private static void AfterBombs(VehiclePlane __instance)
    {
        if(current!=null && passes.TryGetValue(__instance.Pointer,out var p) && p.Station!=null && p.Mode==DiveMode.Bomb)
            Observe(current,"emplacement-bomb-result",p);
    }
    static partial void StationTrigger(AIPlane ai,Pass p,bool pressed)
    {
        if(pressed==p.Firing)return;
        p.Firing=pressed;
        Observe(ai,pressed?"emplacement-strafe-request":"emplacement-strafe-stop",p);
    }
    private const string NoStation="\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-";
    private static string StationFields(Vehicle? weapon,Turret? seat,Soldier? gunner)
    {
        try
        {
            static int Id(UnityEngine.Object? obj)=>obj==null?0:obj.GetInstanceID();
            var v=gunner==null?null:gunner.GetCurrentVehicle();
            var occupant=seat==null || weapon==null?null:seat.GetSittedUnit(weapon);
            var data=$"\t{Id(weapon)}\t{(weapon==null?"-":Field(weapon.name_id))}\t{Id(seat)}\t{Id(gunner)}"+
                $"\t{(gunner!=null && gunner.IsAlive)}\t{Id(v)}\t{Id(occupant)}\t{(gunner==null?"-":Field(gunner.faction))}";
            return weapon==null ? data+"\t-\t-\t-\t-\t-" :
                data+FormattableString.Invariant($"\t{Field(weapon.GetVehicleFaction())}\t{weapon.life}\t{weapon.IsDisabled()}\t{weapon.IsActive()}\t{weapon.gameObject.activeInHierarchy}");
        }
        catch(Exception){return NoStation;}
    }
    static partial void StationEvent(AIPlane ai,string action,Vehicle weapon,Turret? seat,Soldier? gunner)
    {
        if(flightLog==null || flightLog.Closed)return;
        try
        {
            Observe(ai,$"emplacement-{action}:{(weapon==null?0:weapon.GetInstanceID())}:{(seat==null?0:seat.GetInstanceID())}",
                null,StationFields(weapon,seat,gunner));
        }
        catch(Exception){Observe(ai,"emplacement-unreadable");}
    }

    static partial void Observe(AIPlane ai,string? decision,Pass? pass,string? stationData)
    {
        var log=flightLog;
        if(log==null||log.Closed)return;
        try
        {
            if(ai==null)return;
            var plane=ai.veh;
            if(plane==null)return;
            float now=Time.time;
            var state=ai.planeState;
            if(!tracks.TryGetValue(plane.Pointer,out var record))
            {
                if(!Local(plane))return;
                tracks[plane.Pointer]=record=new Track{Id=plane.GetInstanceID()};
            }
            bool changed=record.State!=state || now<record.Entered;
            bool follow=ai.followTarget;
            bool toggle=record.Follow!=follow;
            if(!changed&&!toggle)
            {
                if(decision==null&&now<record.Next)return;
                if(decision!=null&&decision==record.Event&&now<record.RepeatAt)return;
            }
            if(changed){record.State=state;record.Entered=now;record.Best=float.PositiveInfinity;}
            if(decision!=null){record.Event=decision;record.RepeatAt=now+.5f;}
            record.Follow=follow;
            record.Next=now+(state==FlightState.doingDive?.2f:state==FlightState.preparingDive?.5f:1f);
            pass??=FindPass(ai);
            var tr=plane.transform;
            var pos=tr.position;
            var forward=tr.forward;
            float heading=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            record.Turn=changed?0:record.Turn+Mathf.DeltaAngle(record.Heading,heading);
            record.Heading=heading;
            var body=plane.GetRigidbody();
            var vel=body==null?Vector3.zero:body.GetPointVelocity(body.worldCenterOfMass);
            var wp=ai.flyTargetPosition;
            var step=wp-pos;
            if((wp-record.Waypoint).sqrMagnitude>1){record.Waypoint=wp;record.Best=float.PositiveInfinity;}
            record.Best=Math.Min(record.Best,step.magnitude);
            var tag=decision??(changed?"state":toggle?"follow-switch":"sample");
            if(decision==null&&!changed&&state==FlightState.preparingDive && now-record.Entered>=30)tag="long-approach";
            int targetId=0;
            string targetName="-";
            bool armored=false;
            var goal=Vector3.one*float.NaN;
            var target=ai.targetToAttack;
            // Read only live vehicle/soldier coordinates. Never invoke an
            // interface method on the cached target after its destruction.
            if(target!=null)
            {
                var v=GroundUnit(target);
                if(v!=null)
                {
                    targetId=v.GetInstanceID();targetName=Field(v.name_id);armored=Armor(v);
                    goal=v.GetCenterOfUnit();
                }
                else if(target.TryCast<Soldier>() is {} soldier && soldier!=null)
                {
                    targetId=soldier.GetInstanceID();targetName="soldier";goal=soldier.GetCenterOfUnit();
                }
                else targetName="other-or-lost";
            }
            var b=new StringBuilder(440);
            var inv=CultureInfo.InvariantCulture;
            b.Append(inv,$"{now:F3}\t{Time.frameCount}\t{record.Id}\t{Field(plane.name_id)}\t{Field(plane.GetVehicleFaction())}\t{tag}\t{state}\t{now-record.Entered:F2}\t{pass?.Mode.ToString()??"-"}");
            b.Append(inv,$"\t{targetId}\t{targetName}\t{armored}\t{follow}\t{ai.nextPlaneFightMode-now:F1}");
            XYZ(b,pos);
            b.Append(inv,$"\t{vel.magnitude:F1}\t{vel.y:F1}\t{heading:F1}\t{Mathf.Asin(Mathf.Clamp(forward.y,-1,1))*Mathf.Rad2Deg:F1}\t{plane.throttle:F2}\t{plane._trgtThrust:F2}\t{plane.maxFlyHeight:F0}\t{plane.engineStarted}\t{plane.gear_opened}\t{ai.isPlaneActive}");
            XYZ(b,wp);
            b.Append(inv,$"\t{step.magnitude:F1}\t{Mathf.Sqrt(step.x*step.x+step.z*step.z):F1}\t{step.y:F1}\t{Vector3.Angle(forward,step):F1}\t{Vector3.Dot(vel,step.normalized):F1}\t{record.Best:F1}");
            XYZ(b,goal);
            b.Append(inv,$"\t{(goal-pos).magnitude:F1}\t{pos.y-goal.y:F1}\t{Vector3.Angle(forward,goal-pos):F1}\t{(plane.bombBay==null?0:plane.CountBombs())}");
            var gun=plane.seats is {Length:>0}?ai.GetPilotGun():null;
            if(gun!=null && gun.weapons is {} guns)
            {
                b.Append(inv,$"\t{gun.selectedWeapon_id}\t{gun.pressTriggerRequest}\t");
                for(int i=0;i<guns.Length;i++)
                {
                    var weapon=guns[i];
                    if(i!=0)b.Append(',');
                    if(weapon==null){b.Append('-');continue;}
                    var rack=P51Volley.ForWeapon(weapon);
                    if(rack!=null)b.Append(Field(rack.Spec.Weapon)).Append('=');
                    b.Append(weapon.loadedAmmoCount);
                }
            }
            else b.Append("\t-\t-\t-");
            if(pass?.Run is {} run)run.AppendStatus(b,pos,vel,goal);
            else b.Append("\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t-");
            b.Append(inv,$"\t{Math.Max(0,ai.exitDiveEndTime-now):F2}\t{record.Turn:F1}");
            b.Append('\t').Append(pass?.Serial??0);
            if(stationData==null && pass?.Station is {} station)
                stationData=StationFields(station.Weapon,station.Seat,station.Gunner);
            b.Append(stationData??NoStation);
            log.Write(b.ToString(),decision is "first-shot" or "last-shot" or "unsafe" or "exit-dive" or "rocket abort");
            if(log.Closed)Plugin.Logger.LogWarning("Aircraft trace capacity reached. Recording stopped.");
        }
        catch(Exception e)
        {
            if(e is IOException or UnauthorizedAccessException)log.Finish("writer-error");
            if(!traceWarned){traceWarned=true;Plugin.Logger.LogWarning("Aircraft trace sample failed: "+e);}
        }
    }
    internal sealed partial class RocketRun
    {
        private string gate="staging",previousGate="-";
        private int launchRequests;
        partial void PathContact(Collider collider,Vector3 hit,Vector3 predicted,float offset,string verdict)
        {
            try
            {
                Observe(ai,FormattableString.Invariant($"rocket-path:{verdict}:collider={Field(collider.name)}#{collider.GetInstanceID()}:hit={hit.x:F2},{hit.y:F2},{hit.z:F2}:pred={predicted.x:F2},{predicted.y:F2},{predicted.z:F2}:offset={offset:F2}"));
            }
            catch(Exception){Observe(ai,"rocket-path:unreadable");}
        }
        partial void Gate(string reason)
        {
            if(reason=="request")launchRequests++;
            if(reason!=gate){previousGate=gate;gate=reason;}
        }
        internal void AppendStatus(StringBuilder b,Vector3 pos,Vector3 vel,Vector3 goal)
        {
            float eta=vel.y< -1?(pos.y-goal.y-Plan.Height)/-vel.y:float.NaN;
            b.Append(CultureInfo.InvariantCulture,$"\t{profile.Id}\t{Plan.Angle:F0}\t{Plan.Speed:F1}\t{Plan.Height:F1}\t{Plan.Range:F1}\t{Plan.Floor:F1}\t{eta:F2}\t{rail}\t{miss:F2}\t{Tolerance:F1}\t{request}\t{salvo.Fired}\t{gate}");
            b.Append(CultureInfo.InvariantCulture,$"\t{previousGate}\t{Plan.Floor+Math.Max(15,-vel.y*.45f):F1}\t{launchRequests}");
        }
    }
}
#endif
