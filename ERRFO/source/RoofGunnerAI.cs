using HarmonyLib;
using Corvostudio.Weapons;
using UnityEngine;

namespace ERRFO;

// Native turrets still aim, lead, reload and fire. This controller owns only
// roof-seat assignments, exposure safety and the selected target.
internal static class RoofGunnerAI
{
    internal sealed class Mount
    {
        internal readonly Vehicle Vehicle;
        internal readonly TurretGun Gun;
        internal readonly bool Heavy;
        internal readonly M4RoofGun? M4;
        internal readonly DshkCommanderHatch? Dshk;
        internal readonly RearDeckGun? Rear;
        internal readonly Seats? NativeSeat;
        internal readonly Seats[] CrewSeats;
        internal Seats? Driver,Main;
        internal readonly Seats? CommanderSeat;
        internal TurretAI? Ai;
        internal float NextScan,LastShell=-1000,Suppression,NextSuppression,SuppressedSince=-1,Retry;
        internal bool Disabled,TargetAir;
        internal float CrewCoverUntil,InfantryCoverUntil;
        internal bool InfantryAwaitTarget;
        internal bool CrewHidden=>Time.time<CrewCoverUntil;
        internal bool Hidden=>Mode==RoofAiPolicy.Mode.ExternalInfantry?Time.time<InfantryCoverUntil:CrewHidden;
        internal void ExpireCover(float now)
        {
            bool expired=false;
            if(CrewCoverUntil>0&&now>=CrewCoverUntil){CrewCoverUntil=0;expired=true;}
            if(InfantryCoverUntil>0&&now>=InfantryCoverUntil){InfantryCoverUntil=0;expired=true;}
            if(expired){Search=null;DecisionStage=0;NextScan=Math.Min(NextScan,now);}
        }
        internal RoofAiPolicy.Kind TargetKind;
        internal Spottable? Target,InternalTarget,TransferTarget;
        internal bool TransferInside;
        internal float NextTransferCheck,TransferDeadline,NextTransferAllowed;
        internal Soldier? Actor;
        internal IntPtr ActorPtr;
        internal bool Wounded;
        internal float WoundUntil;
        internal Lease? Assignment;
        internal readonly Dictionary<IntPtr,Seats> CrewHomes=new();
        internal int Errors,DecisionStage;
        internal float NoTargetSince=-1;
        internal float NextAmmo;internal bool HasAmmo=true;
        internal void ResolveVitalSeats()
        {
            // Stuart and Sherman prefabs leave all native isDriver flags clear.
            // Their mounted seat layouts keep the original driver and gunner.
            if (UsesOriginalRearCrew)
            {
                Driver ??= RoofCrewOrder.Original(Vehicle, 0);
                Main ??= RoofCrewOrder.Original(Vehicle, 1);
                return;
            }
            Driver??=Vehicle.GetDriverSeat();
            Main??=Rear?.Commander?.GunnerSeat??Vehicle.GetMainTurretSeat(false);
        }
        internal SearchJob? Search;
        internal readonly SearchJob SearchBuffer=new();
        internal Mount(Vehicle v,M4RoofGun? m,DshkCommanderHatch? d,RearDeckGun? r,Seats? nativeSeat=null)
        {
            Vehicle=v;M4=m;Dshk=d;Rear=r;NativeSeat=nativeSeat;Gun=m?.gun??d?.AiGun??r?.Gun??nativeSeat!.connectedTurret.Cast<TurretGun>();
            // The rear M2 is known even before its cloned weapon resolves ammo.
            Heavy=r is { Stuart: false }||FiltersArmour||IsHeavy(Gun);
            CrewSeats=v.seats.ToArray();
            Driver=r?.Commander!=null?RoofCrewOrder.Original(v,0):null;
            ResolveVitalSeats();
            if (UsesOriginalRearCrew) CommanderSeat=RoofCrewOrder.Original(v,3);
            else
            {
                int commander=v.GetCommanderSeatID();
                CommanderSeat=r?.Commander?.CommanderSeat??(commander>=0&&commander<v.seats.Length?v.seats[commander]:null);
            }
            NextScan=Time.time+.2f+(Gun.GetInstanceID()&31)*.07f;
        }
        internal Seats? HatchSeat=>M4?.Seat??Dshk?.AiSeat;
        internal bool HatchOpen=>M4?.Raised??Dshk?.Raised??false;
        internal bool FiltersArmour=>M4?.German!=null||Stuart;
        internal bool Stuart=>Rear?.Stuart==true;
        internal bool UsesOriginalRearCrew=>Rear!=null&&!RearDeckGeometry.Destroyer(Rear.Layout);
        internal bool UsingHatch=>HatchSeat!=null&&(!Stuart||M4?.Reserved==true);
        internal bool Inside=>Rear?.Commander?.Reserved==true;
        internal Soldier? Current=>NativeSeat?.unitSet??(UsingHatch?HatchSeat?.unitSet:null)??(Inside?Rear?.Commander?.Operator:Rear?.Seat.unitSet);
        internal RoofAiPolicy.Mode Mode=>UsingHatch?RoofAiPolicy.Mode.Hatch:Inside?RoofAiPolicy.Mode.Internal:
            Assignment?.Home!=null?RoofAiPolicy.Mode.ExternalCrew:RoofAiPolicy.Mode.ExternalInfantry;
        internal bool Ready=>NativeSeat!=null?!Vehicle.vehicleDisabled:Stuart?Rear!.CanFire:M4?.Ready??Dshk?.Ready??Rear?.CanFire??false;
        internal void Expose(bool value)
        {
            var unit=HatchSeat?.unitSet;
            if(unit!=null&&unit.IsAI()){M4?.SetAiOpen(unit,value);Dshk?.SetAiOpen(value);}
        }
        internal void ClearTarget(){Target=null;TargetAir=false;if(Ai!=null){Ai.CurrentVisibleTarget=null;Ai.targetInWeaponRange=false;Ai.supportedSquad=null;}}
    }
    internal sealed class Lease
    {
        internal readonly Mount Mount;
        internal readonly Soldier Unit;
        internal readonly Seats? Home;
        internal readonly Squad? Squad;
        internal readonly Order Order;
        internal readonly IntPtr Task;
        internal readonly Vector3 OrderPosition;
        internal readonly bool DontLeave;
        internal float Started,NextApproach,NextPath;
        internal DestinationWithoutCover? Approach;
        internal bool Boarded;
        internal bool Returning;
        internal Seats? ReturnSeat;
        internal Lease(Mount m,Soldier s,Seats? home)
        {
            Mount=m;Unit=s;Home=home;Squad=s.joinedSquad;
            Order=Squad?.order??default;Task=Squad?.currentTask?.Pointer??IntPtr.Zero;
            OrderPosition=Squad?.moveOrderPosition??default;DontLeave=s.dontLeaveVehicle;Started=Time.time;
        }
    }
    internal readonly record struct Contact(Spottable Target,Component Object,RoofAiPolicy.Kind Kind,string Faction,Vector3 Position);
    internal readonly record struct Candidate(Contact Contact,float Distance,int Rank);
    internal sealed class SearchJob
    {
        internal RoofAiPolicy.Mode Mode;
        internal Contact[] Snapshot=Array.Empty<Contact>();
        internal readonly PriorityQueue<Candidate,(int Rank,float Distance,int Order)> Candidates=new();
        internal readonly Dictionary<string,bool> Relations=new(StringComparer.Ordinal);
        internal string Faction="";
        internal Vector3 Origin;
        internal int Cursor;
        internal void Begin(RoofAiPolicy.Mode mode,Contact[] snapshot,string faction,Vector3 origin)
        {Mode=mode;Snapshot=snapshot;Faction=faction;Origin=origin;Cursor=0;Best=null;Entry=false;Candidates.Clear();Relations.Clear();}
        internal Spottable? Best;
        internal bool Entry;
    }
    private readonly record struct Refused(IntPtr Vehicle,IntPtr Squad,Order Order,IntPtr Task,Vector3 Destination);
    private static readonly Dictionary<IntPtr,Mount> mounts=new(),guns=new();
    private static readonly Dictionary<IntPtr,Lease> leases=new();
    private static readonly Dictionary<IntPtr,Mount> watched=new();
    private static readonly Dictionary<IntPtr,Refused> refused=new();
    private static readonly Queue<Vehicle> pending=new();
    private static readonly HashSet<IntPtr> queued=new();
    private static readonly List<Lease> detached=new();
    private static readonly List<Mount> active=new();
    private static List<Contact> contacts=new(),buildingContacts=new();
    private static List<Soldier> infantry=new(),buildingInfantry=new();
    private static bool refreshingContacts;
    // Index only the last complete snapshot. Never retain dead lists or
    // reuse dynamic fields (position, faction, health, seat, visibility).
    private static Dictionary<IntPtr,int> publishedIndex=new(),buildingIndex=new();
    private static Contact Previous(IntPtr id)
    {
        if(publishedIndex.TryGetValue(id,out int slot)&&(uint)slot<(uint)contactSnapshot.Length)
        {
            var c=contactSnapshot[slot];
            if(c.Object!=null&&c.Object.Pointer==id&&c.Target.Pointer==id)return c;
        }
        return default;
    }
    private static int contactFrame=-1;
    private static int creatureCursor,vehicleCursor,creatureLimit,vehicleLimit;
    private static Contact[] contactSnapshot=Array.Empty<Contact>();
    private static int searchBudgetFrame=-1;
    private static long searchDeadline;
    // Shared across all guns and command-triggered scans in this frame.
    private static void BeginSearchBudget()
    {
        if(searchBudgetFrame==Time.frameCount)return;
        searchBudgetFrame=Time.frameCount;
        searchDeadline=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/1000;
    }
    private static bool SearchTimeLeft()=>System.Diagnostics.Stopwatch.GetTimestamp()<searchDeadline;
    private static float nextContacts;
    private static bool enabled;
    private static int scanCursor,remainingChecks;
    [ThreadStatic] private static bool assigning;
    internal static bool IsolationAssigning {get=>assigning;set=>assigning=value;}
    internal static bool Assigning=>assigning;
    internal static void Initialize()
    {
        foreach(string hook in new[]{nameof(RoofAiSpawn),nameof(RoofAiDestroy),nameof(RoofAiWounded),nameof(RoofAiSuppressed),
            nameof(RoofAiShellHit),nameof(RoofAiSelect),nameof(RoofAiPilot),nameof(RoofAiReserveSeat),nameof(RoofAiKeepStation),
            nameof(RoofAiApproachOrder),nameof(RoofAiBoardExact),nameof(RoofAiReservedBoard),nameof(RoofSeatTransitionStart),nameof(RoofSeatSwitchIntegrity)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("Roof AI dependency unavailable: "+hook);
        enabled=true;
    }
    internal static void Clear()
    {
        enabled=false;
        RoofTargetTypes.Clear();
        foreach(var l in leases.Values.ToArray())try{Return(l);}catch{}
        contactSnapshot=Array.Empty<Contact>();searchBudgetFrame=-1;
        leases.Clear();watched.Clear();refused.Clear();mounts.Clear();guns.Clear();active.Clear();pending.Clear();queued.Clear();detached.Clear();publishedIndex.Clear();buildingIndex.Clear();contacts.Clear();infantry.Clear();buildingContacts.Clear();buildingInfantry.Clear();refreshingContacts=false;nextContacts=0;
        RoofCoverOrder.ResetLabel();
        NativeRoofCover.Clear();
        RoofSeatTransitions.Clear();
    }
    internal static void Queue(Vehicle v){if(enabled&&v!=null&&queued.Add(v.Pointer))pending.Enqueue(v);}
    internal static Mount? For(Vehicle? v)=>v!=null?mounts.GetValueOrDefault(v.Pointer):null;
    internal static Mount? For(Turret? g)=>g!=null?guns.GetValueOrDefault(g.Pointer):null;
    internal static bool Ai(Soldier? unit)=>unit!=null&&unit.IsAlive&&!unit.IsInjured&&unit.IsAI()&&PlayerController.currentController?.ControlledCharacter?.Pointer!=unit.Pointer&&unit.GetSyncher()?.OwnSyncher==true;
    private static bool Occupies(Soldier? unit,Seats? seat)=>unit!=null&&seat!=null&&unit.IsAlive&&unit.GetCurrentVehicleSeat()?.Pointer==seat.Pointer;
    internal static void Forget(Vehicle v)
    {
        RoofTargetTypes.Forget(v.Pointer);
        NativeRoofCover.Forget(v);
        queued.Remove(v.Pointer); // stale queue entry is discarded without native access
        mounts.Remove(v.Pointer);
        // OnDestroy may run after Seats/animators have already been torn down.
        // Only discard our bookkeeping here; never call a native seat/path action.
        for(int i=active.Count-1;i>=0;i--)
        {
            var m=active[i];if(m.Vehicle.Pointer!=v.Pointer)continue;
            if(m.Assignment is {} l){leases.Remove(l.Unit.Pointer);m.Assignment=null;detached.Add(l);}
            if(m.ActorPtr!=IntPtr.Zero)watched.Remove(m.ActorPtr);
            guns.Remove(m.Gun.Pointer);active.RemoveAt(i);
        }
        if(active.Count==0){contactSnapshot=Array.Empty<Contact>();publishedIndex.Clear();buildingIndex.Clear();contacts.Clear();infantry.Clear();buildingContacts.Clear();buildingInfantry.Clear();refreshingContacts=false;refused.Clear();nextContacts=0;RoofCoverOrder.ResetLabel();}
    }
    
    private static void RegisterPending()
    {
        // A wave can register many vehicles at once. Only registration is
        // deferred; newly spawned native weapons still work immediately.
        for(int count=0;count<2&&pending.Count>0;count++)
        {
            var v=pending.Dequeue();
            if(!queued.Remove(v.Pointer)||v==null)continue;
            var m=M4RoofGun.ForVehicle(v);var d=DshkCommanderHatch.ForVehicle(v);var r=RearDeckGun.For(v);
            try
            {
                if((m!=null||d!=null||r!=null)&&!mounts.ContainsKey(v.Pointer))
                {var state=new Mount(v,m,d,r);mounts.Add(v.Pointer,state);guns.Add(state.Gun.Pointer,state);active.Add(state);}
                if(v.seats==null){continue;}
                foreach(var seat in v.seats)
                {
                    var gun=seat?.connectedTurret;
                    if(gun==null||guns.ContainsKey(gun.Pointer)||!NativeRoofTargeting.Supports(v,seat!))continue;
                    var state=new Mount(v,null,null,null,seat);guns.Add(gun.Pointer,state);active.Add(state);
                }
            }
            catch(Exception e){Compatibility.Error("RoofGunnerAI",v.name_id+" registration",e);}
        }
    }
    internal static void Tick()
    {
        if(!enabled||Time.timeScale<=0)return;
        foreach(var l in detached)
            try{if(l.Unit!=null){l.Unit.dontLeaveVehicle=l.DontLeave;if(l.Home==null&&l.Unit.IsAlive&&!l.Unit.IsOnVehicle())l.Unit.CoverPosition(null!);}}
            catch(Exception e){Compatibility.Error("RoofGunnerAI","destroyed vehicle assignment cleanup",e);}
        detached.Clear();
        RegisterPending();
        NativeRoofCover.Tick();
        try{RoofSeatTransitions.CheckCrew();}catch(Exception e){Compatibility.Error("Roof seat association","crew",e);}
        float now=Time.time;
        for(int i=active.Count-1;i>=0;i--)
        {
            var m=active[i];if(m.Disabled||now<m.Retry)continue;
            try{Safety(m,now);}
            catch(Exception e){Fail(m,e);}
        }
        if(active.Count==0)return;
        RefreshContacts(now);
        if(refreshingContacts&&contacts.Count==0)return;
        // At most one target search per frame. Every gun has its own staggered
        // deadline; no all-guns refresh spike when a campaign spawns vehicles.
        for(int n=0;n<active.Count;n++)
        {
            if(scanCursor>=active.Count)scanCursor=0;
            var m=active[scanCursor++];if(m.Disabled||now<Math.Max(m.Retry,m.NextScan))continue;
            m.NextScan=now+RoofAiPolicy.ScanInterval+UnityEngine.Random.Range(0,.5f);
            try{Decide(m,now);}
            catch(Exception e){Fail(m,e);}
            break;
        }
    }
    private static void Fail(Mount m,Exception e)
    {
        m.Retry=Time.time+10;m.Errors++;m.Search=null;m.DecisionStage=0;m.ClearTarget();
        try{m.Gun.StopFire();m.Expose(false);m.Rear?.Commander?.SetAiOpen(false);if(m.Assignment!=null)Return(m.Assignment);}
        catch{ /* Native destruction can invalidate the actor during cleanup. */ }
        if(m.Errors>=3)m.Disabled=true;
        Compatibility.Error("RoofGunnerAI",m.Vehicle.name_id+(m.Disabled?" AI disabled for this vehicle":" retry delayed"),e);
    }
    private static void Safety(Mount m,float now)
    {
        if(m.Vehicle==null||m.Gun==null)return;
        if(m.NativeSeat!=null)
        {
            // Native exposed seats keep native crouching, crew ownership and
            // seating. Sharing targeting must never assign or eject their crew.
            if(m.Vehicle.vehicleDisabled||!Ai(m.Current))
            {if(m.Target!=null)m.ClearTarget();m.Search=null;return;}
            if(m.Target!=null&&!Valid(m.Target)){m.ClearTarget();m.Gun.StopFire();m.NextScan=now;}
            return;
        }
        m.ExpireCover(now);
        m.ResolveVitalSeats();
        if(m.Assignment is {Returning:true} returning)
        {
            FinishReturn(returning);
            return;
        }
        var current=m.Current;
        var currentPtr=current!=null?current.Pointer:IntPtr.Zero;
        if(m.ActorPtr!=currentPtr)
        {
            if(m.ActorPtr!=IntPtr.Zero)watched.Remove(m.ActorPtr);
            m.Actor=current;m.ActorPtr=currentPtr;m.Wounded=false;m.SuppressedSince=-1;m.NoTargetSince=-1;
            if(currentPtr!=IntPtr.Zero)watched[currentPtr]=m;
        }
        // Also adopt an AI left here by player character switching or a native
        // boarding action. Its crew/infantry safety rules must not depend on
        // whether our dispatcher originally put it in this seat.
        if(m.Rear!=null&&!m.Inside&&m.Assignment==null&&Ai(current)&&RoofSeatTransitions.Ready(current)&&!leases.ContainsKey(current!.Pointer)&&Occupies(current,m.Rear.Seat))
        {
            Seats? home=m.CrewHomes.GetValueOrDefault(current!.Pointer);
            if(VehicleCrewMembership.Belongs(m.Vehicle,current!))
            {
                if(home==null&&!Alive(m.Driver))home=m.Driver;
                else if(home==null&&!Alive(m.Main))home=m.Main;
                else if(home==null&&!Alive(m.CommanderSeat))home=m.CommanderSeat;
                if(home==null)
                    foreach(var seat in m.CrewSeats)
                        if(seat.Pointer!=m.Rear.Seat.Pointer&&!Alive(seat)){home=seat;break;}
            }
            var adopted=new Lease(m,current!,home){Boarded=true};
            leases[current!.Pointer]=adopted;m.Assignment=adopted;
            if(home==null)current.dontLeaveVehicle=true;
        }
        if(m.Assignment is {} lease)
        {
            if(!Ai(lease.Unit)){Release(lease,false);return;}
            if(!lease.Boarded){Approach(lease,now);return;}
            if(!Occupies(lease.Unit,m.Rear?.Seat)){Release(lease,true);m.NextScan=now+3;}
            else if(lease.Home!=null&&(!Alive(m.Driver)||!Alive(m.Main))){Return(lease);return;}
        }
        if(!Ai(current))return; // Player choices and remotely owned AI are never forced.
        if(m.Vehicle.vehicleDisabled && !(m.Mode==RoofAiPolicy.Mode.ExternalInfantry&&m.Rear?.Intact==true))
        {
            m.Expose(false);m.Rear?.Commander?.SetAiOpen(false);
            if(m.Assignment?.Home!=null)Return(m.Assignment);
            return;
        }
        RefreshSuppression(m,now);
        float suppression=m.Mode==RoofAiPolicy.Mode.ExternalInfantry?current!.GetSuppressionValue():Math.Max(m.Suppression,current!.GetSuppressionValue());
        if(suppression>=30){if(m.SuppressedSince<0)m.SuppressedSince=now;}else m.SuppressedSince=-1;
        bool validTarget=Valid(m.Target);
        UpdateIdle(m,validTarget,now);
        bool air=m.TargetAir&&validTarget;
        var action=RoofAiPolicy.Safety(m.Mode,m.Hidden,m.Wounded,air,suppression,m.SuppressedSince<0?0:now-m.SuppressedSince);
        if(m.Mode==RoofAiPolicy.Mode.ExternalInfantry&&m.InfantryAwaitTarget&&!m.Hidden)
        {
            // Expiring the four-second order is not itself permission to stand.
            // Select() already checks prospective firing geometry/visibility.
            if(validTarget&&TargetWithinRange(m)&&m.HasAmmo&&suppression<30)
                m.InfantryAwaitTarget=false;
            else action=RoofAiPolicy.Action.Duck;
        }
        if(action==RoofAiPolicy.Action.Return || m.Mode!=RoofAiPolicy.Mode.ExternalInfantry&&IdleExpired(m,now))
        {
            m.TransferTarget=null;
            m.Gun.StopFire();m.Expose(false);m.Rear?.Commander?.SetAiOpen(false);
            if(m.Assignment?.Home!=null)Return(m.Assignment);
            if(action==RoofAiPolicy.Action.Return)m.NextScan=Math.Max(m.NextScan,now+.5f);
        }
        else if(m.Rear!=null&&!m.Inside)m.Rear.SetAiDuck(action==RoofAiPolicy.Action.Duck);
        if(action==RoofAiPolicy.Action.Stay&&validTarget)ConsiderTransfer(m,now);
        if(m.Wounded&&now>=m.WoundUntil)m.Wounded=false;
        if(m.Target!=null&&!validTarget){m.ClearTarget();m.Gun.StopFire();}
    }
    private static void RefreshSuppression(Mount m,float now)
    {
        if(now<m.NextSuppression)return;m.NextSuppression=now+.15f;m.Suppression=0;
        foreach(var seat in m.CrewSeats){var s=seat?.unitSet;if(s!=null&&s.IsAlive)m.Suppression=Math.Max(m.Suppression,s.GetSuppressionValue());}
    }
    private static bool Alive(Seats? seat)=>seat?.unitSet!=null&&seat.unitSet.IsAlive;
    private static void Decide(Mount m,float now)
    {
        BeginSearchBudget();
        if(m.Vehicle==null||m.Vehicle.vehicleDisabled&&m.Rear?.Intact!=true||!m.Vehicle.OwnDriverOrVehicle()){return;}
        if(m.NativeSeat!=null&&!Ai(m.Current)){m.Search=null;m.ClearTarget();return;}
        if(m.Assignment?.Returning==true){m.NextScan=now+.2f;return;}
        if(m.Current!=null&&!Ai(m.Current)){return;}
        if(now>=m.NextAmmo){m.NextAmmo=now+.5f;m.HasAmmo=RoofAmmo.Available(m.Gun,m.Vehicle);}
        if(!m.HasAmmo)
        {
            m.TransferTarget=null;m.Search=null;m.DecisionStage=0;m.ClearTarget();m.Gun.StopFire();
            m.Expose(false);m.Rear?.Commander?.SetAiOpen(false);
            if(m.Assignment?.Home!=null)Return(m.Assignment);
return;
        }
        if(m.Hidden){m.TransferTarget=null;m.ClearTarget();return;}
        if(ContinueTransfer(m,now)){return;}
        if(m.UsingHatch&&!Ai(m.HatchSeat?.unitSet)){return;}
        remainingChecks=12;
        RefreshSuppression(m,now);
        m.Ai??=m.Gun.GetTurretAI();if(m.Ai==null){return;}
        m.Ai.targets=AITargets.infantryAndVehicles;m.Ai.supportedSquad=null;
        if(m.NativeSeat!=null)
        {
            if(!Select(m,RoofAiPolicy.Mode.ExternalCrew,out var nativeTarget,out _)){m.NextScan=now;return;}
            SetTarget(m,nativeTarget);return;
        }
        var inside=m.Rear?.Commander;
        var internalActor=inside?.CommanderSeat.unitSet;
        if(internalActor==null && inside!=null && m.Assignment?.Home?.Pointer==inside.CommanderSeat.Pointer)internalActor=m.Assignment.Unit;
        if(m.DecisionStage==0 && !m.CrewHidden && !m.Vehicle.vehicleDisabled && inside!=null && Ai(internalActor) && (!inside.Reserved||inside.Operator?.IsAI()==true))
        {
            if(!Select(m,RoofAiPolicy.Mode.Internal,out var internalTarget,out bool begin)){m.NextScan=now;return;}
            m.InternalTarget=internalTarget;            if(begin&&!m.Hidden&&(m.Suppression<30||internalTarget?.IsAirVehicle()==true)&&!m.Wounded)
            {
                if(m.Assignment?.Home!=null)
                {
                    Return(m.Assignment);m.Search=null;m.DecisionStage=0;m.NextScan=now+.65f;
                    return; // Complete native seat transition before rebinding its turret.
                }
                if(!RoofSeatTransitions.Ready(internalActor)){m.NextScan=now+.2f;return;}
                inside.SetAiOpen(true);
            }
            else
            {
                if(inside.Requested && (m.Hidden || m.InternalTarget==null&&IdleExpired(m,now)))inside.SetAiOpen(false);
            }
        }
        if(inside?.Reserved==true)
        {
            m.DecisionStage=0;SetTarget(m,m.InternalTarget);
            // Finish putting the shared gun down before handing it to an external
            // operator. A missing internal target must not hold that role forever.
            if(!inside.Requested)m.NextScan=Math.Min(m.NextScan,now+.2f);
            return;
        }
        bool hatch=m.UsingHatch||m.Stuart&&m.Assignment==null&&!Alive(m.Rear!.Seat)&&Ai(m.HatchSeat?.unitSet)&&m.DecisionStage!=2;
        m.DecisionStage=hatch?1:2;
        var mode=hatch?RoofAiPolicy.Mode.Hatch:RoofAiPolicy.Mode.ExternalCrew;
        if(!Select(m,mode,out var target,out bool entry)){m.NextScan=now;return;}
        m.DecisionStage=0;        SetTarget(m,target);
        if(hatch)
        {
            if(!Ai(m.HatchSeat?.unitSet))return;
            bool open=entry&&RoofAiPolicy.CanExpose(m.Suppression,now-m.LastShell,m.Hidden,m.Wounded);
            // Hull shell impacts gate a new opening, not a shooter already outside.
            // Aircraft exempt suppression only after the hatch has opened.
            if(m.HatchOpen)open=(target!=null||!IdleExpired(m,now))&&!m.Hidden&&!m.Wounded&&(m.Suppression<30||m.TargetAir);
            m.Expose(open);
            if(m.Stuart&&!open&&!m.UsingHatch){m.DecisionStage=2;m.NextScan=now;}
            return;
        }
        if(m.Rear?.ExternalEnabled!=true||m.Assignment!=null||Alive(m.Rear.Seat)){return;}
        if(!entry){return;}
        if(!m.Rear.HasOperatingPosition()){return;}
        bool safe=!m.Vehicle.vehicleDisabled&&RoofAiPolicy.CanExpose(m.Suppression,now-m.LastShell,m.CrewHidden,m.Wounded);
        var home=safe?FindCrew(m):null;
        if(home?.unitSet!=null){Assign(m,home.unitSet,home);}
        else {DispatchInfantry(m,now);}
    }
    // Check only the current target and cached geometry twice a second. Full
    // contact scans keep their normal budget; player choices are never changed.
    private static void ConsiderTransfer(Mount m,float now)
    {
        var inside=m.Rear?.Commander;
        if(inside==null||m.TransferTarget!=null||now<m.NextTransferAllowed||now<m.NextTransferCheck||
            !m.HasAmmo||m.Hidden||m.Wounded||m.Vehicle.vehicleDisabled||!Ai(m.Current))return;
        m.NextTransferCheck=now+.5f;
        if(!m.Inside&&m.Assignment?.Home?.Pointer!=inside.CommanderSeat.Pointer)return;
        if(m.Inside&&inside.Operator?.Pointer!=inside.CommanderSeat.unitSet?.Pointer)return;
        var point=m.Target!.GetCenterOfUnit();
        bool here=m.Inside?inside.CanAiAim(point):m.Rear!.CanAiAim(point);
        if(here)return;
        bool nextInside=!m.Inside;
        if(!nextInside && (m.Rear?.ExternalEnabled!=true||!RoofAiPolicy.CanExpose(m.Suppression,now-m.LastShell,m.Hidden,m.Wounded)))return;
        var mode=nextInside?RoofAiPolicy.Mode.Internal:RoofAiPolicy.Mode.ExternalCrew;
        float distance=(m.Target.GetPosition()-m.Gun.GetFirePos()).magnitude;
        if(!RoofAiPolicy.EntryTarget(mode,m.TargetKind,distance,m.Heavy,m.Stuart))return;
        bool there=nextInside?inside.CanAiAim(point):m.Rear!.CanAiAim(point);
        if(!there||!RoofAiVisibility.From(m.Gun,m.Target,RoofAiAim.Origin(m.Gun,point),point,m.Heavy||m.Stuart))return;
        m.TransferTarget=m.Target;m.TransferInside=nextInside;m.TransferDeadline=now+10;
        m.Search=null;m.DecisionStage=0;m.NextScan=now;
    }
    private static bool ContinueTransfer(Mount m,float now)
    {
        var target=m.TransferTarget;if(target==null)return false;
        var inside=m.Rear?.Commander;
        if(inside==null||now>m.TransferDeadline||m.Hidden||m.Wounded||!m.HasAmmo||!Valid(target)||m.Vehicle.vehicleDisabled
            ||!RoofAiPolicy.InRange(m.TargetKind,(target.GetPosition()-m.Gun.GetFirePos()).sqrMagnitude,m.TransferInside,m.Heavy,m.Stuart))
        {m.TransferTarget=null;return false;}
        m.Gun.StopFire();m.NextScan=now+.2f;
        if(m.TransferInside)
        {
            if(m.Assignment?.Home!=null){Return(m.Assignment);return true;}
            var actor=inside.CommanderSeat.unitSet;
            if(!Ai(actor)){m.TransferTarget=null;return false;}
            if(!RoofSeatTransitions.Ready(actor))return true;
            if(!inside.CanAiAim(target.GetCenterOfUnit())){m.TransferTarget=null;return false;}
            inside.SetAiOpen(true);
            if(!inside.Requested)return true;
        }
        else
        {
            inside.SetAiOpen(false);if(inside.Reserved)return true;
            var home=inside.CommanderSeat;var actor=home.unitSet;
            if(!Ai(actor)||Alive(m.Rear!.Seat)||!RoofAiPolicy.CanExpose(m.Suppression,now-m.LastShell,m.Hidden,m.Wounded))
            {m.TransferTarget=null;return false;}
            if(!RoofSeatTransitions.Ready(actor))return true;
            if(!m.Rear.CanAiAim(target.GetCenterOfUnit())){m.TransferTarget=null;return false;}
            Assign(m,actor!,home);
            if(m.Assignment?.Boarded!=true){m.TransferTarget=null;return false;}
        }
        SetTarget(m,target);m.TransferTarget=null;m.NextTransferAllowed=now+3;
        m.NextScan=now+RoofAiPolicy.ScanInterval;return true;
    }
    private static Seats? FindCrew(Mount m)
    {
        // Stock commander first, then an unarmed spare/loader. Never borrow the
        // driver or main gunner, nor move a player, repairer or another MG gunner.
        m.ResolveVitalSeats();
        if(!Alive(m.Driver)){return null;}
        if(!Alive(m.Main)){return null;}
        var commander=m.CommanderSeat;
        if(EligibleCrew(m,commander))return commander;
        foreach(var seat in m.CrewSeats)
            if(EligibleCrew(m,seat)&&seat.connectedTurret?.TryCast<TurretGun>()==null)return seat;
        return null;
    }
    private static bool EligibleCrew(Mount m,Seats? seat)
    {
        if(seat==null||seat.Pointer==m.Driver?.Pointer||seat.Pointer==m.Main?.Pointer||seat.Pointer==m.Rear?.Seat.Pointer)return false;
        var unit=seat.unitSet;
        // The requirement is the occupied VEHICLE ROLE, not the squad's type.
        // A replacement crewman or player-led squad can retain infantry type.
        // Original seats only; never steal a player, remote AI or a repairer.
        if(!Ai(unit))return false;
        if(!RoofSeatTransitions.Ready(unit))return false;
        if(!Occupies(unit,seat))return false;
        if(leases.ContainsKey(unit!.Pointer)||unit.targetDestination?.TryCast<VehicleRepairTask>()!=null)return false;
        return true;
    }
    private static void SetTarget(Mount m,Spottable? target)
    {
        m.Target=target;m.TargetAir=target!=null&&target.IsAirVehicle();
        UpdateIdle(m,target!=null,Time.time);
        m.TargetKind=KindOf(target);
        if(m.Ai!=null)
        {
            m.Ai.CurrentVisibleTarget=target;m.Ai.targetInWeaponRange=false;m.Ai.supportedSquad=null;
            if(target!=null)
            {
                m.Ai.targetAngleAdjust=BulletInstance.CalculateTrajectory(Vector3.Distance(m.Gun.transform.position,target.GetPosition()),
                    m.Gun.GetBulletSpeed(),m.Gun.GetBulletGravity(),out bool canReach);
                m.Ai.targetInWeaponRange=canReach;
            }
        }
    }
    private static void UpdateIdle(Mount m,bool target,float now)
    {
        if(target)m.NoTargetSince=-1;
        else if(m.NoTargetSince<0)m.NoTargetSince=now;
    }
    private static bool IdleExpired(Mount m,float now)=>m.NoTargetSince>=0&&now-m.NoTargetSince>=8;
    private static bool IsHeavy(TurretGun gun)
    {
        if(gun.weapons==null)return false;
        foreach(var w in gun.weapons)
        {
            var ammo=w?.ammos??w?.data?.ammos;
            if(ammo==null)continue;
            foreach(var slot in ammo)if(slot?.GetBulletData() is {} b&&RoofAiPolicy.HeavyCalibre(b.caliber))return true;
        }
        return false;
    }
    private static RoofAiPolicy.Kind KindOf(Spottable? target)
    {
        if(target==null)return RoofAiPolicy.Kind.Vehicle;
        var typed=RoofTargetTypes.Read(target);
        if(typed.Soldier!=null)return RoofAiPolicy.Kind.Infantry;
        var vehicle=typed.Vehicle;
        if(typed.Plane)return RoofAiPolicy.Kind.Aircraft;
        return vehicle!=null&&vehicle.IsStatic()?RoofAiPolicy.Kind.Emplacement:RoofAiPolicy.Kind.Vehicle;
    }
    internal static bool Valid(Spottable? target)
    {
        if(target==null)return false;
        try
        {
            var typed=RoofTargetTypes.Read(target);
            var c=typed.Component;if(c==null){RoofTargetTypes.Forget(target.Pointer);return false;}if(!c.gameObject.activeInHierarchy)return false;
            var s=typed.Soldier;if(s!=null)return s.IsAlive&&!s.IsInjured&&!s.IsOnVehicle();
            var v=typed.Vehicle;return v!=null&&!v.vehicleDisabled&&!v.IsEmpty();
        }
        catch{return false;}
    }
    private static void RefreshContacts(float now)
    {
        if(contactFrame==Time.frameCount)return;
        contactFrame=Time.frameCount;
        if(!refreshingContacts&&now<nextContacts)return;
        var units=Creature.aliveCreatures;var vehicles=Vehicle.allVehicles;
        if(!refreshingContacts)
        {
            refreshingContacts=true;creatureCursor=vehicleCursor=0;
            creatureLimit=units?.Count??0;vehicleLimit=vehicles?.Count??0;
            buildingContacts.Clear();buildingInfantry.Clear();buildingIndex.Clear();
        }
        try
        {
            for(int n=0;n<64;n++)
            {
                if(creatureCursor<creatureLimit)
                {
                    int i=creatureCursor++;
                    if(units==null||i>=units.Count){creatureCursor=creatureLimit;continue;}
                    var unit=units[i];
                    if(unit is null)continue;
                    var id=unit.Pointer;
                    var previous=Previous(id);
                    var s=previous.Object as Soldier??unit as Soldier??unit.TryCast<Soldier>();
                    if(s==null||!s.IsAlive||s.IsInjured||s.IsOnVehicle()||!buildingIndex.TryAdd(id,buildingContacts.Count))continue;
                    buildingInfantry.Add(s);buildingContacts.Add(new(previous.Target??s.Cast<Spottable>(),s,RoofAiPolicy.Kind.Infantry,s.faction,s.transform.position));
                }
                else if(vehicleCursor<vehicleLimit)
                {
                    int i=vehicleCursor++;
                    if(vehicles==null||i>=vehicles.Count){vehicleCursor=vehicleLimit;continue;}
                    var v=vehicles[i];
                    if(v==null||v.vehicleDisabled||!v.gameObject.activeInHierarchy||v.IsEmpty()||!buildingIndex.TryAdd(v.Pointer,buildingContacts.Count))continue;
                    var target=Previous(v.Pointer).Target??v.Cast<Spottable>();
                    buildingContacts.Add(new(target,v,KindOf(target),v.GetVehicleFaction(),v.transform.position));
                }
                else break;
            }
            if(creatureCursor<creatureLimit||vehicleCursor<vehicleLimit)return;
            (contacts,buildingContacts)=(buildingContacts,contacts);
            contactSnapshot=contacts.ToArray();
            (publishedIndex,buildingIndex)=(buildingIndex,publishedIndex); // Immutable snapshot shared by resumable searches.
            (infantry,buildingInfantry)=(buildingInfantry,infantry);
            buildingContacts.Clear();buildingInfantry.Clear();refreshingContacts=false;nextContacts=now+1.5f;
        }
        catch(Exception e)
        {
            refreshingContacts=false;buildingContacts.Clear();buildingInfantry.Clear();nextContacts=now+5;
            Compatibility.Error("RoofGunnerAI","contact snapshot deferred",e);
        }
    }
    private static bool Select(Mount m,RoofAiPolicy.Mode mode,out Spottable? result,out bool entry)
    {
        result=null;entry=false;
        var job=m.Search;
        if(job==null||job.Mode!=mode)
        {
            job=m.SearchBuffer;
            job.Begin(mode,contactSnapshot,m.Vehicle.GetVehicleFaction(),m.Gun.GetFirePos());
            m.Search=job;        }
        // Build the ranked heap incrementally too: sorting/filtering a full
        // contact list must not hide an unbudgeted spike before visibility checks.
        while(job.Cursor<job.Snapshot.Length)
        {
            if(!SearchTimeLeft())return false;
            int order=job.Cursor++;var c=job.Snapshot[order];
            if(!job.Relations.TryGetValue(c.Faction,out bool hostile))
                job.Relations[c.Faction]=hostile=ResourcesManager.IsEnemyFaction(job.Faction,c.Faction);
            if(!hostile){continue;}
            if(!Allowed(m,c.Target,c.Kind)){continue;}
            float distance=(c.Position-job.Origin).magnitude;
            int rank=RoofAiPolicy.Rank(c.Kind,distance,mode==RoofAiPolicy.Mode.Internal,m.Heavy,m.Stuart);
            if(rank==RoofAiPolicy.NotTarget)
            {
                if(!RoofAiPolicy.EntryTarget(mode,c.Kind,distance,m.Heavy,m.Stuart)){continue;}
                rank=int.MaxValue;
            }
            job.Candidates.Enqueue(new(c,distance,rank),(rank,distance,order));
        }
        while(job.Candidates.Count>0 && remainingChecks>0)
        {
            if(!SearchTimeLeft())return false;
            var candidate=job.Candidates.Dequeue();var c=candidate.Contact;
            bool eligible=RoofAiPolicy.EntryTarget(mode,c.Kind,candidate.Distance,m.Heavy,m.Stuart);
            if(job.Best!=null&&(!eligible||job.Entry))continue;
            if(c.Object==null)continue;
            remainingChecks--;if(!Valid(c.Target)||!Allowed(m,c.Target,c.Kind)){continue;}
            // Contacts/searches are staggered. Recheck live distance before any
            // prospective mount geometry or visibility work.
            float distance=(c.Target.GetPosition()-m.Gun.GetFirePos()).magnitude;
            int liveRank=RoofAiPolicy.Rank(c.Kind,distance,mode==RoofAiPolicy.Mode.Internal,m.Heavy,m.Stuart);
            bool attack=liveRank!=RoofAiPolicy.NotTarget;
            eligible=RoofAiPolicy.EntryTarget(mode,c.Kind,distance,m.Heavy,m.Stuart);
            if(!attack&&!eligible)continue;
            var point=c.Target.GetCenterOfUnit();
            bool arc=mode==RoofAiPolicy.Mode.Internal?m.Rear!.Commander!.CanAiAim(point):
                m.Stuart&&mode==RoofAiPolicy.Mode.Hatch?m.M4!.CanAiAimStuart(point):m.Rear!=null?m.Rear.CanAiAim(point):GunArc(m.Gun,point);
            if(!arc){continue;}
            // Every candidate is checked from its aimed muzzle, regardless of
            // occupancy, parked bearing or which station currently owns the gun.
            // Arc above is specific to the prospective operator (inside/outside).
            var origin=RoofAiAim.Origin(m.Gun,point);
            bool visible=RoofAiVisibility.From(m.Gun,c.Target,origin,point,m.Heavy||m.Stuart);
            if(!visible){continue;}
            if(attack){job.Best??=c.Target;}
            if(eligible)job.Entry=true;
            if(job.Best!=null&&job.Entry)break;
        }
        if(job.Candidates.Count>0&&!(job.Best!=null&&job.Entry))return false;
        result=job.Best;entry=job.Entry;job.Snapshot=Array.Empty<Contact>();job.Candidates.Clear();m.Search=null;return true;
    }
    private static bool Allowed(Mount mount,Spottable target,RoofAiPolicy.Kind kind)
    {
        if(!mount.FiltersArmour)return true;
        if(kind==RoofAiPolicy.Kind.Emplacement)return false;
        if(kind!=RoofAiPolicy.Kind.Vehicle)return true;
        var vehicle=RoofTargetTypes.Read(target).Vehicle;
        return vehicle!=null && GroundCombatAI.Kind(vehicle) is not ("tracked" or "armoured_wheeled" or "halftrack");
    }
    private static bool GunArc(Turret gun,Vector3 world)
    {
        RoofAiAim.Angles(gun,world,out float yaw,out float pitch);
        return (gun.yAxisBond>=180||Mathf.Abs(yaw)<=gun.yAxisBond) && pitch>=-gun.xAxisBond && pitch<=gun.xAxisBondDown
            &&OpenMountTraverse.WithinArc(gun,yaw,pitch)&&M4RoofGun.GermanArc(gun,yaw);
    }
    internal static bool Watched(Creature s)=>s!=null&&watched.ContainsKey(s.Pointer);
    internal static void Hurt(Soldier s,float damage)
    {
        if(damage<=0||s==null||!s.IsAlive||!watched.TryGetValue(s.Pointer,out var m))return;
        m.Wounded=true;m.WoundUntil=Time.time+RoofAiPolicy.ScanInterval;
        m.NextScan=Math.Max(m.NextScan,m.WoundUntil);
        // Fire is gated immediately; native animation/seat work runs on Tick,
        // outside the damage stack (which can also be destroying the vehicle).
    }
    internal static void Suppressed(Soldier s)
    {
        var v=s?.GetCurrentVehicle();if(v!=null&&mounts.TryGetValue(v.Pointer,out var m))
            m.Suppression=Math.Max(m.Suppression,s!.GetSuppressionValue());
    }
    internal static void ShellHit(VehicleDamagablePart p,BulletData b)
    {if(b!=null&&RoofAiPolicy.LargeShell(b.caliber)&&p.rootVeh!=null&&mounts.TryGetValue(p.rootVeh.Pointer,out var m))m.LastShell=Time.time;}
    internal static bool TargetRefresh(TurretAI ai)
    {
        var m=For(ai.turret);if(m==null||m.Disabled)return true;
        ai.CurrentVisibleTarget=Valid(m.Target)&&TargetWithinRange(m)?m.Target:null;if(ai.CurrentVisibleTarget==null)ai.targetInWeaponRange=false;ai.supportedSquad=null;
        return false;
    }
    private static bool TargetWithinRange(Mount m)=>m.Target!=null&&Allowed(m,m.Target,m.TargetKind)&&RoofAiPolicy.InRange(m.TargetKind,
        (m.Target.GetPosition()-m.Gun.GetFirePos()).sqrMagnitude,m.Mode==RoofAiPolicy.Mode.Internal,m.Heavy,m.Stuart);
    internal static bool Autopilot(TurretAI ai,Soldier user)
    {
        var m=For(ai.turret);if(m==null||m.Disabled)return true;
        string? blocked=!Ai(user)?"operator-unavailable":!m.Ready?"mount-not-ready":m.Hidden?"cover-order":
            m.Wounded&&m.Mode!=RoofAiPolicy.Mode.ExternalInfantry?"wounded":!Valid(m.Target)?"no-valid-target":!TargetWithinRange(m)?"target-out-of-range":null;
        if(blocked!=null)
        {m.Gun.SetGunTriggerPressed(false,user);return false;}
        // Validated above; do not resolve the mount and inspect the target twice.
        ai.CurrentVisibleTarget=m.Target;ai.supportedSquad=null;return true;
    }
    private static void Assign(Mount m,Soldier unit,Seats? home)
    {
        if(!Ai(unit)||!RoofSeatTransitions.Ready(unit)||!RoofAmmo.Available(m.Gun,m.Vehicle))return;
        if(home!=null&&(!Occupies(unit,home)||Alive(m.Rear?.Seat)))return;
        var l=new Lease(m,unit,home);leases.Add(unit.Pointer,l);m.Assignment=l;
        if(home!=null)m.CrewHomes[unit.Pointer]=home;
        bool previous=assigning;assigning=true;
        try
        {
            if(home!=null)
            {

                unit.SwitchSeat(m.Rear!.Seat);l.Boarded=Occupies(unit,m.Rear.Seat);
                if(!l.Boarded){Release(l,false);}
            }
            else
            {
                unit.dontLeaveVehicle=true;
                if(m.Rear!.AiApproachPoint(out var point))
                {l.Approach=new DestinationWithoutCover(point,SoldierPose.Idle);unit.CoverPosition(l.Approach.Cast<AiDestination>());}
                else Release(l,false);
            }
        }
        finally{assigning=previous;}
    }
    private static float Speed(Vehicle v)=>Math.Abs(v.GetCurrentSpeed())*3.6f;
    private static void Approach(Lease l,float now)
    {
        var m=l.Mount;
        if(Occupies(l.Unit,m.Rear!.Seat)){l.Boarded=true;return;}
        if(m.Hidden||!m.Rear.Intact||Alive(m.Rear.Seat)||RoofAiPolicy.AbortApproach(Speed(m.Vehicle))||now-l.Started>35||l.Unit.IsOnVehicle())
        {Release(l,true);return;}
        if(now<l.NextApproach)return;l.NextApproach=now+.35f;
        if(l.Squad!=null&&(l.Order!=l.Squad.order||l.Task!=(l.Squad.currentTask?.Pointer??IntPtr.Zero)||
            (l.OrderPosition-l.Squad.moveOrderPosition).sqrMagnitude>1)){Release(l,false);return;}
        if(now>=l.NextPath && l.Approach!=null)
        {
            l.NextPath=now+1;
            if(!m.Rear.AiApproachPoint(out var point)){Release(l,true);return;}
            if((l.Approach.targetPos-point).sqrMagnitude>1)
            {l.Approach.targetPos=point;l.Unit.GetComponent<SoldierAI>()?.OnDestinationChanged();}
        }
        if((l.Unit.transform.position-m.Vehicle.transform.position).sqrMagnitude<64 && m.Rear.CanBoard(l.Unit,false,false,true))BoardApproaching(l.Unit,m.Vehicle);
    }
    internal static bool BoardApproaching(Soldier unit,Vehicle v)
    {
        if(!leases.TryGetValue(unit.Pointer,out var l)||l.Mount.Vehicle.Pointer!=v.Pointer||l.Home!=null)return false;
        var rear=l.Mount.Rear!;
        if(RoofAiPolicy.AbortApproach(Speed(v))||!RoofAmmo.Available(l.Mount.Gun,v)||!rear.CanBoard(unit,false,false,true))return false;
        bool previous=assigning;assigning=true;
        try{v.GetOnVehicle(rear.ExternalIndex,unit);l.Boarded=Occupies(unit,rear.Seat);}
        finally{assigning=previous;}
        return l.Boarded;
    }
    private static void Return(Lease l)
    {
        var unit=l.Unit;var home=l.Home;var v=l.Mount.Vehicle;
        if(!Ai(unit)){Release(l,false);return;}
        if(l.Returning){FinishReturn(l);return;}
        if(!RoofSeatTransitions.Ready(unit))return;
        if(home!=null && Occupies(unit,l.Mount.Rear!.Seat))
        {
            if(home.unitSet!=null&&home.unitSet.IsAlive)
                home=l.Mount.CrewSeats.FirstOrDefault(s=>s.Pointer!=l.Mount.Rear.Seat.Pointer&&(s.unitSet==null||!s.unitSet.IsAlive));
            if(home!=null)
            {
                l.Returning=true;l.ReturnSeat=home;
                l.Mount.Gun.StopFire();
                bool previous=assigning;assigning=true;
                try{unit.SwitchSeat(home);}finally{assigning=previous;}
                if(unit.GetCurrentVehicleSeat()?.Pointer==l.Mount.Rear.Seat.Pointer)
                {l.Returning=false;l.ReturnSeat=null;return;}
                // GetOnVehicle changes seat references immediately, whereas its
                // coroutine still owns controller/pose changes. Keep the lease
                // until both have settled, including native AI seat enforcement.
                return;
            }
            else {l.Mount.Rear.SetAiDuck(true);return;}
        }
        Release(l,false);
    }
    private static void FinishReturn(Lease l)
    {
        if(!Ai(l.Unit)){Release(l,false);return;}
        if(!RoofSeatTransitions.Ready(l.Unit))return;
        if(Occupies(l.Unit,l.ReturnSeat)||!l.Unit.IsOnVehicle())
        {Release(l,false);l.Mount.NextScan=Math.Min(l.Mount.NextScan,Time.time+.2f);return;}
        // A player or native seat swap can supersede our destination. Do not
        // issue another move or turn that already-seated crewman into infantry.
        if(!Occupies(l.Unit,l.Mount.Rear?.Seat)){Release(l,false);return;}
        l.Returning=false;l.ReturnSeat=null;
    }
    internal static void RememberCrewHome(Soldier unit,Seats? destination)
    {
        var m=For(destination?.seatVehicle);var old=unit.GetCurrentVehicleSeat();
        if(m?.Rear==null||destination?.Pointer!=m.Rear.Seat.Pointer||old==null||
            old.Pointer==destination.Pointer||old.seatVehicle?.Pointer!=m.Vehicle.Pointer)return;
        if(m.CrewSeats.Any(s=>s.Pointer==old.Pointer))m.CrewHomes[unit.Pointer]=old;
    }
    // Called before a forced deck exit, never for the player's explicit dismount.
    // Keep the native seat-switch coroutine and its lease; do not dismount/reboard.
    internal static bool ReturnDisplaced(RearDeckGun rear,Soldier unit,bool lostM10Station)
    {
        var m=For(rear.Vehicle);
        if(m==null||rear.Vehicle.vehicleDisabled||unit.GetSyncher()?.OwnSyncher!=true)return false;
        var pc=lostM10Station?PlayerController.currentController:null;
        bool player=pc?.ControlledCharacter?.Pointer==unit.Pointer && pc.ControlledVehicle?.Pointer==rear.Vehicle.Pointer;
        if(!player&&!Ai(unit))return false;
        var lease=m.Assignment?.Unit.Pointer==unit.Pointer?m.Assignment:null;
        var home=lease?.Home??m.CrewHomes.GetValueOrDefault(unit.Pointer);
        bool crew=home!=null||VehicleCrewMembership.Belongs(rear.Vehicle,unit);
        if(!crew)return false;
        if(home==null||Alive(home))home=m.CrewSeats.FirstOrDefault(s=>s.Pointer!=rear.Seat.Pointer&&!Alive(s));
        if(home==null)return false;
        if(player)
        {
            // Use the native player path so the controller and seat UI follow
            // the same empty home seat that an AI crewman would use.
            if(!RoofSeatTransitions.Ready(unit))return true;
            int index=Array.FindIndex(m.CrewSeats,s=>s?.Pointer==home.Pointer);
            if(index<0 || rear.Vehicle.seats==null || index>=rear.Vehicle.seats.Length ||
               rear.Vehicle.seats[index]?.Pointer!=home.Pointer)return false;
            bool switched=pc!.SwitchSeat(index);
            if(unit.GetCurrentVehicleSeat()?.Pointer==rear.Seat.Pointer)return switched;
            rear.Left();rear.Commander?.ExternalReleased(unit);
            return true;
        }
        if(lease==null)
        {
            lease=new Lease(m,unit,home){Boarded=true};
            leases[unit.Pointer]=lease;m.Assignment=lease;
        }
        Return(lease);
        if(unit.GetCurrentVehicleSeat()?.Pointer!=rear.Seat.Pointer)
        {rear.Left();rear.Commander?.ExternalReleased(unit);}
        // A seating operation already in progress gets another chance next tick.
        return true;
    }
    
    internal static bool PrepareInternal(RearDeckGun rear)
    {
        var m=For(rear.Vehicle);var external=rear.Seat.unitSet;
        if(m?.Assignment is {Home:not null} lease){Return(lease);return false;}
        if(external==null||!external.IsAlive)return true;
        if(!Ai(external)||!RoofSeatTransitions.Ready(external))return false;
        var home=m?.CrewHomes.GetValueOrDefault(external.Pointer);
        if(home==null&&m!=null&&VehicleCrewMembership.Belongs(m.Vehicle,external))
            home=m.CrewSeats.FirstOrDefault(s=>s.Pointer!=rear.Seat.Pointer&&!Alive(s));
        if(home!=null&&m!=null)
        {
            var l=new Lease(m,external,home){Boarded=true};leases[external.Pointer]=l;m.Assignment=l;
            Return(l);return false;
        }
        // Infantry may still be preempted by the internal crew as requested.
        return true;
    }
    private static void Release(Lease l,bool block)
    {
        leases.Remove(l.Unit.Pointer);if(l.Mount.Assignment==l)l.Mount.Assignment=null;
        if(l.Unit==null)return;
        l.Unit.dontLeaveVehicle=l.DontLeave;
        if(block&&l.Home==null&&l.Squad!=null)
            refused[l.Unit.Pointer]=new(l.Mount.Vehicle.Pointer,l.Squad.Pointer,l.Order,l.Task,l.OrderPosition);
        if(l.Home==null&&!l.Unit.IsOnVehicle())
        {
            bool previous=assigning;assigning=true;
            try{l.Unit.CoverPosition(null!);}finally{assigning=previous;}
        }
    }
    private static void DispatchInfantry(Mount m,float now)
    {
        var rear=m.Rear;
        if(m.Disabled||m.Hidden||rear?.ExternalEnabled!=true||m.Assignment!=null||Alive(rear.Seat)||rear.Commander?.Reserved==true||
            Speed(m.Vehicle)>=10||!rear.Intact||!RoofAmmo.Available(m.Gun,m.Vehicle))return;
        Soldier? pick=null;float nearest=900;
        string faction=m.Vehicle.GetVehicleFaction();var seen=new HashSet<IntPtr>();
        foreach(var unit in infantry)
        {
            if(unit==null)continue;
            var squad=unit.joinedSquad;
            if(squad==null||squad.IsVehicleCrew||!seen.Add(squad.Pointer)||squad.Leader==null||!squad.Leader.IsAlive||
                !ResourcesManager.IsSameFactionOrCivilian(unit.faction,faction))continue;
            float d=(squad.Leader.transform.position-m.Vehicle.transform.position).sqrMagnitude;
            if(d>nearest)continue;
            var members=squad.units;Soldier? last=null;
            for(int i=members.Count-1;i>=0;i--)
            {
                var soldier=members[i];
                if(soldier!=null&&soldier.Pointer!=squad.Leader.Pointer&&Ai(soldier)&&!soldier.IsOnVehicle()&&
                    !leases.ContainsKey(soldier.Pointer)&&soldier.targetDestination?.TryCast<VehicleRepairTask>()==null){last=soldier;break;}
            }
            if(last==null||(last.transform.position-m.Vehicle.transform.position).sqrMagnitude>900)continue;
            if(refused.TryGetValue(last.Pointer,out var no)&&no.Vehicle==m.Vehicle.Pointer&&no.Squad==squad.Pointer&&no.Order==squad.order&&
                no.Task==(squad.currentTask?.Pointer??IntPtr.Zero)&&(no.Destination-squad.moveOrderPosition).sqrMagnitude<1)continue;
            pick=last;nearest=d;
        }
        if(pick!=null)Assign(m,pick,null);
    }
    internal static bool PermittedSwitch(Soldier unit,Seats destination)=>assigning && leases.ContainsKey(unit.Pointer);
    internal static bool SeatSwitch(Soldier unit,Seats destination)
    {
        if(unit==null||!Ai(unit))return true;
        if(!RoofSeatTransitions.CanAiSwitch(unit,destination))return false;
        if(assigning)return true;
        if(leases.ContainsKey(unit.Pointer))return false;
        var m=For(destination?.seatVehicle);
        return !ReservedHome(m,destination,unit);
    }
    private static bool ReservedHome(Mount? m,Seats? seat,Soldier visitor)
    {
        if(m==null||seat==null||seat.Pointer==m.Driver?.Pointer||seat.Pointer==m.Main?.Pointer)return false;
        var outside=m.Rear?.Seat.unitSet;
        if(outside==null||!outside.IsAlive||outside.Pointer==visitor.Pointer||!Occupies(outside,m.Rear?.Seat))return false;
        var home=m.Assignment?.Unit.Pointer==outside.Pointer?m.Assignment.Home:null;
        home??=m.CrewHomes.GetValueOrDefault(outside.Pointer);
        return home?.Pointer==seat.Pointer;
    }
    internal static bool BoardSeat(Vehicle v,int index,Soldier unit)
    {
        if(assigning||!Ai(unit)||v.seats==null||index<0||index>=v.seats.Length)return true;
        if(RoofSeatTransitions.CompletingPlayerSwap(v,index,unit))return true;
        return !HasLease(unit)&&!ReservedHome(For(v),v.seats[index],unit);
    }
    internal static bool HasLease(Soldier s)=>s!=null&&leases.ContainsKey(s.Pointer);
    internal static void ReleaseForRepair(Soldier unit,Vehicle vehicle)
    {
        if(unit==null||unit.IsOnVehicle()||!leases.TryGetValue(unit.Pointer,out var lease)
            ||lease.Mount.Vehicle.Pointer!=vehicle.Pointer)return;
        var destination=unit.targetDestination;
        Release(lease,false);
        if(destination!=null&&unit.targetDestination?.Pointer!=destination.Pointer)unit.CoverPosition(destination);
    }
    internal static bool Approaching(Soldier s)=>s!=null&&leases.TryGetValue(s.Pointer,out var l)&&!l.Boarded;
    internal static void Hidden(Vehicle v,bool value)
    {
        // Free-fire requests also refresh every independent native station,
        // including both MGs on an LVT. Scans still use the shared frame budget.
        if(!value)foreach(var state in active)
            if(state.NativeSeat!=null&&state.Vehicle.Pointer==v.Pointer){state.Search=null;state.NextScan=Time.time;}
        var m=For(v);if(m==null)return;float now=Time.time;
        m.CrewCoverUntil=value?CoverOrderSettings.Until(now):0;m.InfantryCoverUntil=m.CrewCoverUntil;
        m.Search=null;m.DecisionStage=0;m.NextScan=now;m.TransferTarget=null;
        try
        {
            if(value)
            {
                m.InfantryAwaitTarget=true;m.InternalTarget=null;m.ClearTarget();m.Gun.StopFire();
                Safety(m,now);
            }
            else if(!m.Disabled)
            {
                RefreshContacts(now);Decide(m,now);
                // Resume immediately if the new decision found a safe target.
                Safety(m,now);
            }
        }
        catch(Exception e){Fail(m,e);}
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class RoofAiSpawn{[HarmonyPriority(Priority.Last)]private static void Postfix(Vehicle __instance)=>RoofGunnerAI.Queue(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class RoofAiDestroy{private static void Prefix(Vehicle __instance)=>RoofGunnerAI.Forget(__instance);}
[HarmonyPatch(typeof(Creature),nameof(Creature.Damage))]
internal static class RoofAiWounded
{
    private static void Prefix(Creature __instance,out int __state)=>__state=RoofGunnerAI.Watched(__instance)?__instance.life_total.Value:-1;
    private static void Postfix(Creature __instance,int __state)
    {if(__state>=0&&__instance!=null&&__instance.life_total.Value<__state&&__instance.TryCast<Soldier>() is {} s)RoofGunnerAI.Hurt(s,__state-__instance.life_total.Value);}
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.Suppress))]
internal static class RoofAiSuppressed{private static void Postfix(Soldier __instance)=>RoofGunnerAI.Suppressed(__instance);}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryPenetrateArmor))]
internal static class RoofAiShellHit{private static void Prefix(VehicleDamagablePart __instance,BulletData __0)=>RoofGunnerAI.ShellHit(__instance,__0);}
[HarmonyPatch(typeof(TurretAI),nameof(TurretAI.FindBestTarget))]
internal static class RoofAiSelect{private static bool Prefix(TurretAI __instance)=>RoofGunnerAI.TargetRefresh(__instance);}
[HarmonyPatch(typeof(TurretAI),nameof(TurretAI.AutoPilot))]
internal static class RoofAiPilot{private static bool Prefix(TurretAI __instance,Soldier __0)=>NativeRoofCover.Autopilot(__instance,__0)&&RoofGunnerAI.Autopilot(__instance,__0);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SwitchSeat))]
internal static class RoofAiReserveSeat{[HarmonyPriority(Priority.First)]private static bool Prefix(Soldier __instance,Seats __0)=>RoofGunnerAI.SeatSwitch(__instance,__0);}
[HarmonyPatch(typeof(SoldierAI),nameof(SoldierAI.MakeSureInRightVehicle))]
internal static class RoofAiKeepStation{private static bool Prefix(SoldierAI __instance)=>!RoofGunnerAI.HasLease(__instance.character);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.CoverPosition))]
internal static class RoofAiApproachOrder{private static bool Prefix(Soldier __instance)=>RoofGunnerAI.Assigning||!RoofGunnerAI.HasLease(__instance);}
[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.GetOnVehicleBestPos))]
internal static class RoofAiBoardExact
{
    [HarmonyPriority(Priority.First)]private static bool Prefix(VehicleWithWheels __instance,Soldier __0,ref bool __result)
    {if(!RoofGunnerAI.Approaching(__0))return true;__result=RoofGunnerAI.BoardApproaching(__0,__instance);return false;}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetOnVehicle))]
internal static class RoofAiReservedBoard
{[HarmonyPriority(Priority.First)]private static bool Prefix(Vehicle __instance,int __0,Soldier __1)=>RoofGunnerAI.BoardSeat(__instance,__0,__1);}
