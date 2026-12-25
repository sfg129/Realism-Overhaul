using System.Text.Json;
using System.Runtime.CompilerServices;
using UnityEngine;
using AiAccuracyMode = SoldierAI.AiAccuracyMode;

namespace ERRFO;

internal static class GroundCombatAI
{
    internal enum StopReason { None, NotAiDriver, Disabled, RunningGear, NativeIntervention, NoArmoredTarget, AwaitingPath }
    internal sealed class State
    {
        internal readonly VehicleWithWheels Vehicle;
        internal readonly int Seed;
        internal readonly IntPtr Controller;
        internal readonly GroundCombatPolicy.Phase Phase=new();
        internal Turret? Gun;
        internal Vehicle? Target;
        internal bool Rotating,Holding,Failed;
        internal StopReason Blocker;
        internal GroundCombatPolicy.Objective LastObjective;
        internal float NextCheck,NextPath,HoldingUntil,TurnSince=-1,YieldUntil;
        internal TurretAI? TargetController;
        internal IntPtr TargetControllerPtr;
        internal Vehicle? ObservedTarget;
        internal float TargetObservedAt=float.NegativeInfinity,TargetRefreshInterval=1,PathWaitSince=-1;
        internal bool HasGunner,PathRecovery;
        internal IntPtr RecoveryTarget;
        internal string LastDecision="";
        internal bool? LastNative;
        internal State(VehicleWithWheels v,AIVehicle ai){Vehicle=v;Seed=v.randomSeed;Controller=ai.Pointer;}
    }
    private static readonly Dictionary<string,string> layouts=new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,(int Seed,string Kind)> kinds=new();
    // One start per hull, shared by normal and single-track pivots. Target
    // changes and a replacement AI driver must not refresh this timer.
    private static readonly Dictionary<IntPtr,(int Seed,float Until)> turns=new();
    internal static bool RequestTurn(IntPtr hull,int seed,float now)
    {
        if(turns.TryGetValue(hull,out var last)&&last.Seed==seed&&now<last.Until)return false;
        turns[hull]=(seed,now+12f);
        return true;
    }
    private static readonly Dictionary<IntPtr,State> states=new();
    private static readonly HashSet<IntPtr> ignored=new();
    private static readonly Dictionary<IntPtr,State> targetOwners=new();
    internal static bool Ready {get;private set;}
    internal static bool Enabled {get;private set;}=true;
    internal static void LoadLayouts()
    {
        if(layouts.Count>0)return;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GroundCombatLayouts.json") ?? throw new FileNotFoundException("Ground combat classification");
        foreach(var p in JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!)layouts[GroundWeaponPolicy.Normalize(p.Key)]=p.Value;
    }
    internal static string Kind(Vehicle v)
    {
        int seed=v.randomSeed;
        if(kinds.TryGetValue(v.Pointer,out var row) && row.Seed==seed)return row.Kind;
        string kind=layouts.TryGetValue(GroundWeaponPolicy.Normalize(v.name_id),out var value)?value:"";
        kinds[v.Pointer]=(seed,kind);return kind;
    }
    // Key all caches by the vehicle. AIVehicle can be removed/recreated on an
    // existing vehicle; its short native OnDestroy body must stay unpatched.
    internal static void ForgetVehicle(IntPtr pointer)
    {
        turns.Remove(pointer);kinds.Remove(pointer);ignored.Remove(pointer);
        if(states.Remove(pointer,out var state)&&state.TargetControllerPtr!=IntPtr.Zero)
        {
            targetOwners.Remove(state.TargetControllerPtr);
            state.TargetControllerPtr=IntPtr.Zero;
        }
    }
    internal static void Initialize(bool enabled)
    {
        Enabled=enabled;
        foreach(var hook in new[]{nameof(GroundCombatDrivePatch),nameof(GroundCombatUnstuckPatch),nameof(GroundCombatVehicleDestroyPatch),nameof(GroundCombatTargetRefresh)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException(hook);
        LoadLayouts();Ready=true;
        Compatibility.Report("GroundCombatAI","TimedMovementEnabled",Enabled?"ENABLED":"DISABLED","config;timed combat movement only");
        if(Enabled)Compatibility.Report("GroundCombatAI","startup","APPLIED","tracked chassis only;visible armored target;hull40/30deg;stop8-16s;stop/move75/25;attacker inside assigned objective stop/move25/75;defender inside assigned objective stop/move90/10;move6-18s;native navigation and damage priority");
    }
    internal static void Shutdown(){Ready=false;turns.Clear();states.Clear();targetOwners.Clear();ignored.Clear();kinds.Clear();}
    internal static bool Holding(AIVehicle ai)=>Ready && Enabled && ai.veh is {} v && states.TryGetValue(v.Pointer,out var s)
        && s.Controller==ai.Pointer && s.Seed==v.randomSeed && !s.Failed && s.Holding && Time.time<=s.HoldingUntil
        && s.Target!=null&&Time.time-s.TargetObservedAt<=GroundCombatPolicy.TargetLease(s.TargetRefreshInterval)
        &&NativeVehicleViews.Matches(s.TargetController,s.Target);

    private static void ResetControl(State s)
    {s.Holding=false;s.HoldingUntil=float.NegativeInfinity;s.Phase.Reset();s.Rotating=false;s.TurnSince=-1;s.PathWaitSince=-1;}
    private static void LoseTarget(State s)
    {ResetControl(s);s.Target=null;s.PathRecovery=false;s.RecoveryTarget=IntPtr.Zero;s.LastObjective=GroundCombatPolicy.Objective.None;}
    // A live wrapper retains its IL2CPP object. Reuse only for that precise
    // object, and re-evaluate target validity/occupancy every time.
    internal static Vehicle? VehicleView(Spottable? source,Vehicle? previous)
    {
        if(source is null)return null;
        if(previous is not null&&previous.Pointer==source.Pointer&&previous!=null)return previous;
        return source.TryCast<Vehicle>();
    }
    internal static void TargetRefreshed(TurretAI ai,bool failed=false)
    {
        if(!Ready||!targetOwners.TryGetValue(ai.Pointer,out var s))return;
        try
        {
        if(s.Vehicle==null||s.Seed!=s.Vehicle.randomSeed){targetOwners.Remove(ai.Pointer);return;}
        var target=failed?null:NativeVehicleViews.Current(ai,s.ObservedTarget);
        if(failed||target==null||s.ObservedTarget?.Pointer!=target.Pointer) LoseTarget(s);
        s.ObservedTarget=target;s.TargetObservedAt=failed?float.NegativeInfinity:Time.time;
        s.TargetRefreshInterval=ai.refreshTime;
        }
        catch(Exception e)
        {
            LoseTarget(s);s.ObservedTarget=null;s.TargetObservedAt=float.NegativeInfinity;
            Compatibility.Error("GroundCombatAI","target observation;native AI retained",e);
        }
    }
    private static Vehicle? VisibleTarget(State s,float now,out string reason)
    {
        reason="native-no-visible-target";var ai=s.TargetController;
        if(!s.HasGunner){reason="native-no-ai-gunner";return null;}
        if(ai==null||s.ObservedTarget==null)return null;
        if(now-s.TargetObservedAt>GroundCombatPolicy.TargetLease(s.TargetRefreshInterval)){reason="native-stale-target";return null;}
        var target=NativeVehicleViews.Current(ai,s.ObservedTarget);
        if(target==null||target.Pointer!=s.ObservedTarget.Pointer)return null;
        if(target.Pointer==s.Vehicle.Pointer||target.life<=0||target.IsDisabled())return null;
        if(!ai.targetInWeaponRange){reason="native-out-of-range";return null;}
        if(Kind(target) is not ("tracked" or "armoured_wheeled" or "halftrack")){reason="native-no-armored-target";return null;}
        return target;
    }
    // The interop return type of get_path changed from A.d to CPathData.
    // Bind once against the loaded assembly and keep reflection off the AI tick.
    private static class PathAccess
    {
        internal static readonly Func<AIVehicle,bool> HasNodes=Bind();

        private static Func<AIVehicle,bool> Bind()
        {
            var path=typeof(AIVehicle).GetProperty("path")?.GetMethod
                ??throw new MissingMemberException(nameof(AIVehicle),"path");
            var count=path.ReturnType.GetProperty("NodesCount")?.GetMethod
                ??throw new MissingMemberException(path.ReturnType.Name,"NodesCount");
            return (Func<AIVehicle,bool>)typeof(PathAccess).GetMethod(nameof(Create),
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(path.ReturnType).Invoke(null,new object[]{path,count})!;
        }

        private static Func<AIVehicle,bool> Create<T>(System.Reflection.MethodInfo path,
            System.Reflection.MethodInfo count) where T:class
        {
            var getPath=path.CreateDelegate<Func<AIVehicle,T?>>();
            var getCount=count.CreateDelegate<Func<T,int>>();
            return ai=>getPath(ai) is {} route && getCount(route)>0;
        }
    }
    private static bool Route(AIVehicle ai)=>ai.destinationActive&&PathAccess.HasNodes(ai);
    private static string NativeReason(StopReason reason)=>reason switch
    {
        StopReason.NotAiDriver=>"native-NotAiDriver",StopReason.Disabled=>"native-Disabled",
        StopReason.RunningGear=>"native-RunningGear",StopReason.NativeIntervention=>"native-NativeIntervention",
        StopReason.NoArmoredTarget=>"native-NoArmoredTarget",StopReason.AwaitingPath=>"native-AwaitingPath",
        _=>"native-None"
    };
    private static bool Decision(AIVehicle ai,State s,bool native,string reason,float now)
    {
        return native;
    }
    private static bool Recover(AIVehicle ai,State s,string reason,float now)
    {
        ResetControl(s);s.PathRecovery=true;s.RecoveryTarget=s.Target?.Pointer??IntPtr.Zero;
        return Decision(ai,s,true,reason,now);
    }
    internal static bool Run(AIVehicle ai,Vehicle? vehicle,GroundMotion.State? motion)
    {
        if(!Ready || !Enabled)return true;
        try{return RunCore(ai,vehicle,motion);}
        catch(Exception e)
        {
            // Catch missing-member/JIT binding failures outside the method using game APIs.
            Ready=false;
            Compatibility.Error("GroundCombatAI","runtime contract;native AI restored",e);
            return true;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static GroundCombatPolicy.Objective ObjectiveRole(AIVehicle ai,Vehicle vehicle)
    {
        try
        {
            var battle=BattleManager.instance;
            var task=ai.squadInside?.currentTask?.TryCast<MissionTask>();
            if(battle==null || battle.battleData==null || task==null || !task.IsTaskEnabled())return GroundCombatPolicy.Objective.None;
            // An objective is not a temporary navigation node or a squad order
            // position. Native area checks retain both box and circular shapes.
            if(task.TryCast<MissionTaskConquerArea>()==null && task.TryCast<MissionTaskPushFrontline>()==null)return GroundCombatPolicy.Objective.None;
            if(!task.IsInsideTaskArea(vehicle.transform.position,1))return GroundCombatPolicy.Objective.None;
            string faction=vehicle.GetVehicleFaction();
            if(battle.battleData.IsInvaderFaction(faction))return GroundCombatPolicy.Objective.Attacking;
            return battle.battleData.IsDefenderFaction(faction)?GroundCombatPolicy.Objective.Defending:GroundCombatPolicy.Objective.None;
        }
        catch(Exception error)
        {
            Compatibility.Report("GroundCombatAI","objective-movement","UNAVAILABLE",
                "normal movement weights retained; "+error.GetType().Name);
            return GroundCombatPolicy.Objective.None;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool RunCore(AIVehicle ai,Vehicle? vehicle,GroundMotion.State? motion)
    {
        if(!Ready)return true;
        State? state=null;
        VehicleWithWheels? v=null;
        try
        {
            v=motion?.Vehicle;
            var source=v??vehicle;
            if(source is null||ignored.Contains(source.Pointer))return true;
            if(v is null)
            {
                if(states.TryGetValue(source.Pointer,out var known)&&known.Vehicle!=null&&known.Seed==source.randomSeed)
                    v=known.Vehicle;
                else v=NativeVehicleViews.As<VehicleWithWheels>(source);
            }
            if(v==null)return true;
            if(!states.TryGetValue(v.Pointer,out state) || state.Seed!=v.randomSeed || state.Controller!=ai.Pointer)
            {
                string kind=Kind(v);
                if(kind!="tracked" || !NativeVehicleViews.Is<VehicleTank>(v))
                {
                    ignored.Add(v.Pointer);
                    if(kind=="" || kind=="tracked")Compatibility.Report("GroundCombatAI",v.name_id,"UNSUPPORTED_SKIPPED","unknown or changed chassis;native AI retained");
                    return true;
                }
                if(state!=null&&state.TargetControllerPtr!=IntPtr.Zero)
                {
                    targetOwners.Remove(state.TargetControllerPtr);
                    state.TargetControllerPtr=IntPtr.Zero;
                }
                state=new(v,ai);states[v.Pointer]=state;
                Compatibility.Report("GroundCombatAI",v.name_id,"APPLIED","tracked AI combat phases and hull facing;native task path retained");
            }
            state.Holding=false;
            if(state.Failed)return true;
            float now=Time.time;
            // Native routine is entered only after the game's ownership/crew/task checks.
            // Recheck player control and damage here because debug seat leases may intervene.
            state.Blocker=Blocked(ai,v,motion,now,state.YieldUntil);
            if(state.Blocker!=StopReason.None)
            {ResetControl(state);state.Target=null;return Decision(ai,state,true,NativeReason(state.Blocker),now);}
            if(now>=state.NextCheck)
            {
                state.NextCheck=now+.5f;
                state.Gun=v.GetMainTurret(false);
                var turretAI=state.Gun?.autoPilot;
                var turretAIPtr=turretAI!=null?turretAI.Pointer:IntPtr.Zero;
                if(state.TargetControllerPtr!=turretAIPtr)
                {
                    if(state.TargetControllerPtr!=IntPtr.Zero)targetOwners.Remove(state.TargetControllerPtr);
                    LoseTarget(state);state.TargetController=turretAI;state.TargetControllerPtr=turretAIPtr;state.ObservedTarget=null;state.TargetObservedAt=float.NegativeInfinity;
                    if(turretAIPtr!=IntPtr.Zero)targetOwners[turretAIPtr]=state;
                }
                var gunner=state.Gun?.GetSittedUnit(v);
                state.HasGunner=gunner!=null&&gunner.IsAlive&&gunner.IsAI()&&gunner.GetCurrentVehicle()?.Pointer==v.Pointer;
                if(!state.HasGunner){state.ObservedTarget=null;state.TargetObservedAt=float.NegativeInfinity;}
            }
            var visible=VisibleTarget(state,now,out string targetReason);
            if(visible==null||state.Gun==null)
            {state.Blocker=StopReason.NoArmoredTarget;LoseTarget(state);state.ObservedTarget=null;return Decision(ai,state,true,targetReason,now);}
            if(state.Target?.Pointer!=visible.Pointer)
            {
                ResetControl(state);
                if(state.RecoveryTarget!=visible.Pointer){state.PathRecovery=false;state.RecoveryTarget=IntPtr.Zero;}
                state.Target=visible;
            }
            if(state.PathRecovery)return Decision(ai,state,true,"native-path-recovery",now);
            if(state.Phase.Moving)
            {
                if(Route(ai))state.Phase.BeginTravel(now);
                else if(now>=state.Phase.End||state.PathWaitSince>=0&&now-state.PathWaitSince>=8)
                    return Recover(ai,state,"native-path-timeout",now);
            }
            bool due=!state.Rotating && (!state.Phase.Active || now>=state.Phase.End);
            if(due)state.LastObjective=ObjectiveRole(ai,v);
            bool started=!state.Rotating && state.Phase.Advance(now,due?UnityEngine.Random.value:0,due?UnityEngine.Random.value:0,
                state.LastObjective==GroundCombatPolicy.Objective.Attacking,state.LastObjective==GroundCombatPolicy.Objective.Defending);
            if(started){state.NextPath=now;state.Rotating=false;state.TurnSince=-1;}
            if(state.Phase.Moving)
            {
                bool route=Route(ai);
                if(!route && !ai.HasPathRequest && now>=state.NextPath)
                {
                    // Keep native task-area sampling/pathfinding; never drive blindly toward a target.
                    state.NextPath=now+2;ai.rerollDestination=true;ai.UpdatePath();
                    route=Route(ai);
                }
                if(route)
                {
                    state.PathWaitSince=-1;
                    state.Phase.BeginTravel(now);
                    ai.MoveTowardCurrentNodeTank();
                    ai.VehicleStuckCheck();
                    if(now>ai.nextNodeCheck){ai.nextNodeCheck=now+.3f;ai.CheckReachedNode();}
                }
                else
                {
                    if(state.PathWaitSince<0)state.PathWaitSince=now;
                    state.Blocker=StopReason.AwaitingPath;v.Brake();v.Move(Vector2.zero);
                }
                return Decision(ai,state,false,route?"mod-travel":"mod-awaiting-path",now);
            }
            var dir=state.Target.GetCenterOfUnit()-v.transform.position;
            float angle=ai.GetAngleToward(dir);
            state.Rotating=GroundCombatPolicy.Rotate(state.Rotating,angle,state.Gun.yAxisBond)
                && (state.Rotating || RequestTurn(v.Pointer,state.Seed,now));
            if(state.Rotating)
            {
                if(state.TurnSince<0)state.TurnSince=now;
                // A blocked pivot must eventually return to native navigation/unstuck logic.
                if(now-state.TurnSince>8)return Recover(ai,state,"native-pivot-timeout",now);
                ai.RotateVehicleTowardEnemy(angle);
            }
            else {state.TurnSince=-1;v.Brake();v.Move(Vector2.zero);}
            state.Holding=true;state.HoldingUntil=now+.15f;
            ai.ResetUnstuckChecks();
            return Decision(ai,state,false,state.Rotating?"mod-pivot":"mod-hold",now);
        }
        catch(Exception e)
        {
            if(state!=null){state.Failed=true;state.Holding=false;state.Phase.Reset();}
            else if(v!=null)ignored.Add(v.Pointer);
            Compatibility.Error("GroundCombatAI",state?.Vehicle.name_id??"controller",e);
            return true;
        }
    }

    private static StopReason Blocked(AIVehicle ai,VehicleWithWheels v,GroundMotion.State? motion,float now,float yieldUntil)
    {
        if(!v.IsLocalAIDriving() || v.PlayerIsDriving() || !v.OwnDriverOrVehicle()
            || motion!=null && GroundMotion.PlayerDriving(motion))return StopReason.NotAiDriver;
        if(motion is { AiMobilityLost:true })return StopReason.RunningGear;
        if(v.life<=0 || v.IsDisabled() || !v.IsPhysicsEnabled || v.engineLife<=0 || v.fueltankLife<=0)
            return StopReason.Disabled;
        var behavior=ai.AI;
        return behavior==null || NativeVehicleViews.Is<VAI_Scripted>(behavior)
            || ai.going_in_retro || ai.slidingToNode || ai.placingInUnstuck
            || now<ai.resumeDriveTime || ai.hasRadioRequest || now<yieldUntil
            ?StopReason.NativeIntervention:StopReason.None;
    }
}

