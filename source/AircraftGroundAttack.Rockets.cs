using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using V=System.Numerics.Vector3;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    private static bool installed;
    private static bool Diving(AIPlane ai)=>ai.planeState is FlightState.preparingDive or FlightState.doingDive;
    private static V N(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 U(V v)=>new(v.X,v.Y,v.Z);
    private static bool Local(VehiclePlane plane)=>plane!=null && plane.OwnDriverOrVehicle() && !plane.PlayerIsDriving();

    // Vanilla Update passes the search result directly into DoAttackTarget.
    // TargetIsPlane receives the current vehicle of each candidate crew member
    // after the native life and faction checks. Reuse those contacts only for
    // this search; never walk allVehicles or disturb the native air decision.
    private struct Search
    {
        internal IntPtr Owner;
        internal bool Ready;
        internal Vector3 Origin;
        internal string Side;
        internal float Best;
        internal Vehicle? Vehicle;
        internal Spottable? Foot;
        internal Search(AIPlane ai)
        {
            Ready=true;Owner=ai.Pointer;Origin=ai.veh.transform.position;Side=ai.veh.GetVehicleFaction();
            Best=AIPlane.diveAlignDistance*AIPlane.diveAlignDistance;
            Vehicle=null;Foot=null;
        }
        internal void Consider(Spottable? contact,bool allowFoot)
        {
            if(contact==null)return;
            var v=GroundUnit(contact);
            if(v==null)
            {
                if(allowFoot && Foot==null && Hostile(Side,contact,null)
                    && (contact.GetCenterOfUnit()-Origin).sqrMagnitude<Best)Foot=contact;
                return;
            }
            if(v.Pointer==Vehicle?.Pointer || !v.gameObject.activeInHierarchy)return;
            float d=(v.GetCenterOfUnit()-Origin).sqrMagnitude;
            if(d<Best && Hostile(Side,contact,v) && !v.IsEmpty()){Best=d;Vehicle=v;}
        }
    }
    [ThreadStatic] private static Search search;

    private static bool HasRockets(AIPlane ai)
    {
        var gun=ai.GetPilotGun();
        if(gun==null)return false;
        foreach(var rack in P51Volley.ForGun(gun))
            if(rack.IsRocket && rack.Weapon.loadedAmmoCount>0)return true;
        var weapons=gun.weapons;
        if(weapons!=null)foreach(var w in weapons)
            if(w!=null && w.loadedAmmoCount>0 && w.BulletData?.shellType==ShellType.Rocket)return true;
        return false;
    }
    private static void BeginSearch(AIPlane __instance)
    {
        search=default;
        try
        {
            if(current?.Pointer!=__instance.Pointer || WorkshopAiIsolation.Active)return;
            search.Owner=__instance.Pointer;
            if(Local(__instance.veh) && HasRockets(__instance))search=new Search(__instance);
        }
        catch(Exception e){Warning(e);}
    }
    private static void SearchCandidate(AIPlane __instance,Spottable? __0,bool __result)
    {
        if(__result || !search.Ready || search.Owner!=__instance.Pointer)return;
        try{search.Consider(__0,false);}catch(Exception e){Warning(e);}
    }

    private static bool Parachute(Spottable target,Vehicle? v)
        => v!=null ? NativeVehicleViews.Is<VehicleParachute>(v)
            : target.TryCast<Soldier>() is {} s && s!=null && s.FallingWithParachute();

    private static void PreferRocketTarget(AIPlane __instance,ref Spottable? __0)
    {
        var choices=search;
        search=default;
        try
        {
            var ai=__instance;
            if(WorkshopAiIsolation.Active || !ai.HasAIDriver || !Local(ai.veh))return;
            var plane=ai.veh;
            var selected=__0==null?null:GroundUnit(__0);
            if(__0!=null && Parachute(__0,selected)){__0=null;selected=null;}
            // Let the stock pilot fight aircraft with guns only.
            if(__0!=null && (__0.IsAirVehicle() || (selected!=null && selected.IsAirVehicle())))return;
            if(choices.Owner!=ai.Pointer)
            {
                if(!HasRockets(ai))return;
                choices=new Search(ai);
            }
            if(!choices.Ready)return;
            if(__0!=null && Hostile(choices.Side,__0,selected))
            {
                if(selected!=null)
                {
                    // Equal priority: keep a valid stock vehicle or gunner lock.
                    __0=selected.Cast<Spottable>();
                    return;
                }
                choices.Foot=__0;
            }
            choices.Consider(plane.CurrentVisibleTarget,true);
            choices.Consider(plane.GetDriver()?.CurrentVisibleTarget,true);
            foreach(var p in passes.Values)
                if(p.Vehicle!=plane.Pointer && p.Run is {} run && run.ActiveContact(choices.Side))
                    choices.Consider(p.Target,false);
            __0=choices.Vehicle!=null?choices.Vehicle.Cast<Spottable>():choices.Foot;
        }
        catch(Exception error){Warning(error);}
    }

    // DoAttackTarget can reject a target. Replace the accepted staging point
    // before the first preparingDive rotation, without changing the prefab.
    private static void Accepted(AIPlane __instance)
    {
        var ai=__instance;
        Reset(ai);
        try
        {
            if(ai.planeState!=FlightState.preparingDive||!ai.HasAIDriver||!Local(ai.veh))
            {Observe(ai,"native-selection");return;}
            var target=ai.targetToAttack;
            if(target==null)return;
            var pass=MakePass(ai,target,true);
            Observe(ai,"selected",pass);
            if(pass.Mode==DiveMode.BreakOff){ai.CancelAttackingTarget();return;}
            passes[ai.Pointer]=pass;
        }
        catch(Exception e){Warning(e);}
    }

    private static void DiveAngle(AIPlane __instance,ref float __result)
    {
        if(passes.TryGetValue(__instance.Pointer,out var p)&&p.Run is {} run && Diving(__instance))
            __result=run.Plan.Angle;
    }

    private static bool AllowBombs(VehiclePlane __instance)
    {
        if(current==null||!passes.TryGetValue(current.Pointer,out var p)||p.Vehicle!=__instance.Pointer)return true;
        Observe(current,p.Mode==DiveMode.Bomb?"bomb-request":"bomb-blocked",p);
        return p.Mode==DiveMode.Bomb;
    }

    private static Vehicle? GroundUnit(Spottable target)
    {
        if(target.TryCast<Vehicle>() is {} v)return v;
        return target.TryCast<Soldier>() is {} s && s!=null && s.IsOnVehicle()?s.GetCurrentVehicle():null;
    }

    private static bool Armor(Vehicle? v)=>v!=null && GroundCombatAI.Kind(v) is "tracked" or "armoured_wheeled" or "halftrack";
    // Use the fixed weapon rosters, not IsStatic (also true for unrelated props).
    // The ship itself is not a gun emplacement.
    private static bool FixedWeapon(string? name)
    {
        if(string.IsNullOrEmpty(name))return false;
        var id=ArmorThicknessPolicy.Normalize(name);
        return ArmorThicknessPolicy.FixedGuns.Contains(id)
            || (id!="Battleship USA 1" && ArtilleryDamagePolicy.Protected(id));
    }
    private static bool Hostile(string faction,Spottable target,Vehicle? v)
    {
        if(v is not null)return v!=null && v.life>0 && !v.IsDisabled() && !v.IsAirVehicle()
            && !NativeVehicleViews.Is<VehicleParachute>(v)
            && ResourcesManager.IsEnemyFaction(faction,v.GetVehicleFaction());
        var soldier=target.TryCast<Soldier>();
        return soldier!=null && soldier.IsAlive && !soldier.IsOnVehicle() && !soldier.FallingWithParachute()
            && ResourcesManager.IsEnemyFaction(faction,soldier.faction);
    }

    private static Pass MakePass(AIPlane ai,Spottable target,bool staging)
    {
        var plane=ai.veh;
        bool bombs=ai.HasBombsToDeliver();
        var gun=ai.GetPilotGun();
        if(gun!=null && Local(plane))
        {
            foreach(var rack in P51Volley.ForGun(gun))
            {
                if(!rack.IsRocket || rack.Weapon.loadedAmmoCount<=0)continue;
                var unit=GroundUnit(target);
                var faction=plane.GetVehicleFaction();
                var profile=Profile(rack);
                if(!Hostile(faction,target,unit))return new(target,plane.Pointer,DiveMode.BreakOff);
                var mode=AirDivePolicy.Choose(bombs,true,bombs?UnityEngine.Random.value:1f);
                if(mode==DiveMode.Bomb)return new(target,plane.Pointer,mode);
                if(mode==DiveMode.Rocket && profile!=null && RebuiltBallistics.Enabled)
                {
                    var run=RocketRun.Create(ai,target,unit,faction,rack,profile,staging);
                    if(run!=null)return new(target,plane.Pointer,mode,run);
                }
                Observe(ai,profile==null?"unknown-profile":
                    !RebuiltBallistics.Enabled?"ballistics-off":"no-plan");
                return new(target,plane.Pointer,bombs?DiveMode.Bomb:DiveMode.BreakOff);
            }
        }
        return new(target,plane.Pointer,bombs?DiveMode.Bomb:DiveMode.Strafe);
    }

    private static AirRocketProfile? Profile(P51VolleyState rack)
    {
        var data=rack.Weapon.BulletData;
        if(data==null||AircraftRocketData.AmmoName(data)==null)return null;
        return AirRocketProfile.For(FinalAmmoTables.BoundAmmoId(data));
    }

    private static int GunSlot(TurretGun gun,bool machineOnly)
    {
        var weapons=gun.weapons;
        int cannon=-1;
        for(int i=0;i<weapons.Length;i++)
        {
            var w=weapons[i];
            if(w==null||w.loadedAmmoCount<=0||P51Volley.ForWeapon(w)?.IsRocket==true)continue;
            var round=w.BulletData;
            if(round==null||round.shellType==ShellType.Rocket||AircraftRocketData.AmmoName(round)!=null)continue;
            if(round.caliber<20)return i;
            if(!machineOnly&&cannon<0)cannon=i;
        }
        return cannon;
    }

    private static void Select(TurretGun gun,int index)
    {
        if(!gun.combinedFireActive && gun.selectedWeapon_id==index)return;
        gun.pressTriggerRequest=false;
        gun.StopFire();
        gun.combinedFireActive=false;
        gun.selectedWeapon_id=(short)index;
        gun.selectedAmmo_id=gun.weapons[index].loadedAmmo_id;
    }

    private static void SelectGuns(TurretGun gun,ref bool pressed,bool ground=false)
    {
        var weapon=gun.selectedWeapon;
        if(!gun.combinedFireActive && weapon!=null && P51Volley.ForWeapon(weapon)?.IsRocket!=true
            && weapon.loadedAmmoCount>0 && (ground || weapon.BulletData?.shellType!=ShellType.Rocket))return;
        if(gun.combinedFireActive && !P51Volley.ForGun(gun).Any(w=>w.IsRocket))
        {
            if(ground)return;
            bool rocket=false;
            foreach(var w in gun.weapons)if(w!=null && w.BulletData?.shellType==ShellType.Rocket){rocket=true;break;}
            if(!rocket)return;
        }
        int index=GunSlot(gun,false);
        if(index>=0)Select(gun,index);else pressed=false;
    }

    // A stock launcher can survive a profile mismatch. Permit the stock selection
    // only during a live ground pass, even if the gun fires after AIPlane.Update.
    internal static bool AllowStockShot(TurretGun gun,TurretWeapon weapon,Soldier? shooter,bool fake)
    {
        if(fake || !installed || WorkshopAiIsolation.Active)return true;
        bool rocket=false;
        try
        {
            var root=gun.rootVehicle ?? gun.GetRootVehicle();
            if(root==null || !NativeVehicleViews.Is<VehiclePlane>(root))return true;
            var data=weapon.BulletData;
            if(data==null || (data.shellType!=ShellType.Rocket && AircraftRocketData.AmmoName(data)==null))
                return pursuits.Count==0 || AllowAirShot(root.Pointer,gun,weapon,shooter,Time.time);
            rocket=true;
            if(WorkshopAiIsolation.Exempt(root) || (shooter!=null && !shooter.IsAI()))return true;
            var plane=NativeVehicleViews.As<VehiclePlane>(root);
            if(plane==null || !Local(plane))return true;
            foreach(var pass in passes.Values)
                if(pass.Vehicle==root.Pointer && pass.Mode==DiveMode.Strafe && pass.Target!=null)
                    return Hostile(root.GetVehicleFaction(),pass.Target,GroundUnit(pass.Target));
            return false;
        }
        catch(Exception e){Warning(e);return !rocket;}
    }

    // TurretGun.Update may dispatch after AIPlane.Update returns. Check the
    // actual controlling soldier, live target, rail and salvo at that boundary.
    internal static bool Authorize(P51VolleyState rack,Soldier? pilot,int[] active,out RocketRun? authorized)
    {
        authorized=null;
        if(!installed||WorkshopAiIsolation.Active)return true;
        try
        {
            if(WorkshopAiIsolation.Exempt(rack.Vehicle))return true;
            if(pilot==null)return rack.Vehicle==null || !rack.Vehicle.IsLocalAIDriving();
            if(!pilot.IsAI())return true;
            foreach(var p in passes.Values)
                if(p.Run is {} run && run.Rack==rack && run.CanLaunch(pilot,active))
                {authorized=run;return true;}
        }
        catch(Exception e){Warning(e);}
        return false;
    }

    internal sealed partial class RocketRun
    {
        partial void Gate(string reason);
        private readonly AIPlane ai;
        private readonly VehiclePlane plane;
        private readonly Soldier pilot;
        private readonly Spottable target;
        private readonly Vehicle? unit;
        private readonly bool armor,precision;
        private readonly string faction;
        internal readonly P51VolleyState Rack;
        private readonly AirRocketProfile profile;
        private readonly int slot;
        private readonly AirDivePolicy.Salvo salvo=new();
        internal readonly AirDivePolicy.Plan Plan;
        private readonly float radius;
        private readonly Vector3 locked;
        internal bool ActiveContact(string side)=>side==faction && !abort && !salvo.Done
            && ai!=null && plane!=null && Diving(ai) && unit!=null && ai.targetToAttack?.Pointer==target.Pointer;
        private float nextGuide,started=-1,firstTime;
        private int firingGun=-1;
        private bool rocketRequested,stop,abort;
        private int request=-1,rail=-1,ammo;
        private Vector3 correction;
        private float miss=float.PositiveInfinity;
        private static Il2CppReferenceArray<Collider>? nearby;
        private static Il2CppStructArray<RaycastHit>? hits;

        private RocketRun(AIPlane ai,Spottable target,Vehicle? unit,string faction,P51VolleyState rack,
            AirRocketProfile profile,AirDivePolicy.Plan plan,int slot,Soldier pilot)
        {
            this.ai=ai;plane=ai.veh;this.pilot=pilot;this.target=target;this.unit=unit;
            armor=Armor(unit);
            precision=armor || (profile==AirRocketProfile.Rbs && unit!=null && FixedWeapon(
                string.IsNullOrEmpty(unit.name_id)?unit.gameObject.name:unit.name_id));
            this.faction=faction;Rack=rack;this.profile=profile;Plan=plan;this.slot=slot;
            locked=unit!=null?unit.GetCenterOfUnit():target.GetCenterOfUnit();
            radius=FinalAmmoTables.Definition(profile.Id).Radius;
            ammo=rack.Weapon.loadedAmmoCount;
        }

        internal static RocketRun? Create(AIPlane ai,Spottable target,Vehicle? unit,string faction,
            P51VolleyState rack,AirRocketProfile profile,bool staging)
        {
            var plane=ai.veh;
            var pilot=plane.GetDriver();
            var body=plane.GetRigidbody();
            if(pilot==null||!pilot.IsAI()||body==null){Observe(ai,"pilot-or-body-missing");return null;}
            var active=rack.Available(false);
            int first=AirDivePolicy.Peek(rack.Spec.Barrels,active,rack.NextBarrel);
            if(first<0){Observe(ai,"no-loaded-rail");return null;}
            int other=AirDivePolicy.Peek(rack.Spec.Barrels,active,first+1);
            int slot=-1;
            var weapons=rack.Gun.weapons;
            for(int i=0;i<weapons.Length;i++)if(weapons[i].Pointer==rack.Weapon.Pointer){slot=i;break;}
            if(slot<0){Observe(ai,"slot-missing");return null;}
            var tr=plane.transform;
            AirDivePolicy.Rail LocalRail(int index)
            {
                var rail=rack.Barrels[index];
                return new(N(tr.InverseTransformDirection(rail.position-tr.position)),N(tr.InverseTransformDirection(rail.forward)));
            }
            var plan=AirDivePolicy.Prepare(profile,LocalRail(first),LocalRail(other),
                body.GetPointVelocity(body.worldCenterOfMass).magnitude,plane.rotationSpeed,plane.diveAlignAnge,
                rack.Weapon.BulletData.ActualSpeed,(float)RebuiltBallistics.Gravity(),
                Armor(unit)?UnityEngine.Random.value:null);
            if(plan==null){Observe(ai,"no-ballistic-solution");return null;}
            var run=new RocketRun(ai,target,unit,faction,rack,profile,plan.Value,slot,pilot);
            if(staging)
            {
                var offset=ai.flyTargetPosition-run.locked;
                offset.y=0;
                if(offset.sqrMagnitude<1){Observe(ai,"no-staging-direction");return null;}
                Observe(ai,"native-waypoint");
                float angle=plan.Value.Angle*Mathf.Deg2Rad;
                ai.flyTargetPosition=run.locked+(offset.normalized*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle))*AIPlane.diveAlignDistance;
            }
            return run;
        }
        internal void BeginFrame()
        {
            request=-1;
            rocketRequested=false;
            if(!stop)return;
            stop=false;
            if(plane==null || pilot==null || plane.GetDriver()?.Pointer!=pilot.Pointer||!pilot.IsAI())return;
            Rack.Gun.pressTriggerRequest=false;
            Rack.Gun.StopFire();
        }

        private bool Valid()=>!abort && !salvo.Done && ai!=null && plane!=null && pilot!=null &&
            ai.planeState==FlightState.doingDive && ai.veh?.Pointer==plane.Pointer && Local(plane) &&
            plane.GetDriver()?.Pointer==pilot.Pointer && pilot.IsAI() &&
            (attackTarget.Matches(ai,target,static a=>a.targetToAttack) || ai.targetToAttack?.Pointer==target.Pointer) &&
            Hostile(faction,target,unit) && plane.GetVehicleFaction()==faction &&
            ammo>0 && ammo==Rack.Weapon.loadedAmmoCount &&
            Rack.Gun!=null && P51Volley.ForWeapon(Rack.Weapon)==Rack && Profile(Rack)==profile && RebuiltBallistics.Enabled;

        private Vector3 Point()=>armor?unit!.GetCenterOfUnit():locked;

        private bool Solve(int barrel,Vector3 goal,out AirDivePolicy.Solution solution,out Vector3 origin,out Vector3 dir)
        {
            var muzzle=Rack.Barrels[barrel];
            origin=muzzle.position;dir=muzzle.forward;
            AircraftLaunchSafety.CorrectLaunch(plane,ref origin,ref dir);
            var carrier=plane.GetRigidbody().GetPointVelocity(origin);
            var velocity=Vector3.zero;
            if(armor && unit!.GetRigidbody() is {} body && body!=null)velocity=body.GetPointVelocity(goal);
            return AirDivePolicy.Predict(profile,N(dir)*Rack.Weapon.BulletData.ActualSpeed,N(carrier),
                (float)RebuiltBallistics.Gravity(),N(goal-origin),N(velocity),out solution);
        }

        internal void Abort(ref Quaternion rotation)
        {
            abort=true;
            rotation=ai.RotationParallelToground(rotation);
            if(ai.planeState==FlightState.doingDive)ExitAndStop(ai,"rocket abort");
        }

        // Fixed emplacements use the same RBS aim tolerance, with no moving-body lead.
        private float Tolerance=>precision?3.5f:Math.Clamp(radius*.65f,4,6);

        internal void Guide(ref Quaternion rotation)
        {
            float now=Time.time;
            if(started<0)started=now;
            if(!Valid()||now-started>24 || (salvo.Fired>0 && now-firstTime>1.1f))
            {Gate(now-started>24?"dive-timeout":salvo.Fired>0&&now-firstTime>1.1f?"pair-timeout":"invalid-run");Abort(ref rotation);return;}
            var tr=plane.transform;
            var goal=Point();
            var delta=goal-tr.position;
            var rb=plane.GetRigidbody();
            var v=rb.GetPointVelocity(rb.worldCenterOfMass);
            float descent=-v.y;
            float height=-delta.y;
            float range=delta.magnitude;
            float floor=Plan.Floor+Math.Max(15,descent*.45f);
            if(height<=floor||range<150||!float.IsFinite(range))
            {Gate(height<=floor?"pullout-height":"too-close");Abort(ref rotation);return;}
            plane.SetMoveDir(new Vector2(0,Math.Clamp(Plan.Throttle+(Plan.Speed-v.magnitude)*.002f,.85f,1)));
            float until=descent>1?(height-Plan.Height)/descent:float.PositiveInfinity;
            if(now>=nextGuide)
            {
                nextGuide=now+(until>2?.12f:.04f);
                rail=AirDivePolicy.Peek(Rack.Spec.Barrels,Rack.Available(false),Rack.NextBarrel);
                if(rail<0){Gate("no-rail");Abort(ref rotation);return;}
                if(Solve(rail,goal,out var sol,out var origin,out var axis))
                {
                    miss=sol.Miss.Length();
                    // Aim by rotating the airframe. Subtract the inherited motion from
                    // the lever arm, since the velocity vector lags the nose in a turn.
                    float lever=Math.Max(range*.5f,range-Vector3.Dot(v,axis)*sol.Time);
                    var turn=Quaternion.FromToRotation(axis,axis+U(sol.Miss)/lever);
                    correction=turn*tr.forward-delta.normalized;
                    if(correction.sqrMagnitude>.04f)correction=correction.normalized*.2f;
                }
                else{miss=float.PositiveInfinity;correction=default;}
            }
            rotation=ai.RotationTo(goal+correction*range);
            if(until>0)
            {
                if(salvo.Fired==0 && Vector3.Dot(tr.forward,delta.normalized)>.996f && salvo.Guns(now,until))
                    request=GunSlot(Rack.Gun,true);
                Gate(descent<=1?"not-descending":request>=0?"guns":until>1.5f?"approach":"pre-release");
                return;
            }
            Gate(now<salvo.Next||now<Rack.Weapon.nextAvailableShot?"cooldown":range>Plan.Range*1.25f?"range":
                !float.IsFinite(miss)?"no-solution":miss>Tolerance?"aim-error":"waiting-rack");
            if(!float.IsFinite(until)||now<salvo.Next||now<Rack.Weapon.nextAvailableShot||
                range>Plan.Range*1.25f||miss>Tolerance||Rack.Weapon.IsReloading())return;
            request=slot;
            Gate("request");
        }

        // The stock controller clears the trigger at the beginning of Update.
        // Make one positive request at its end, even when the stock center-ray
        // angle test never requested fire. Native gun update still owns the shot.
        internal void Request()
        {
            var gun=Rack.Gun;
            if(firingGun>=0 && firingGun!=request)
            {
                // Stop the pending stagger wave at the end of the 1.5 s window.
                if(P51Volley.ForWeapon(gun.weapons[firingGun]) is {} firing)
                    P51Volley.CancelStagger(firing);
                firingGun=-1;
            }
            if(request<0||abort||salvo.Done)return;
            if(request!=slot)firingGun=request;
            Select(gun,request);
            rocketRequested=request==slot;
            gun.SetGunTriggerPressed(true,pilot);
        }

        internal bool CanLaunch(Soldier who,int[] active)
        {
            if(!rocketRequested || who.Pointer!=pilot.Pointer || !Valid() || Time.time<salvo.Next ||
               AirDivePolicy.Peek(Rack.Spec.Barrels,active,Rack.NextBarrel)!=rail || Rack.Gun.combinedFireActive ||
               Rack.Gun.selectedWeapon_id!=slot){Gate("dispatch-mismatch");return false;}
            rocketRequested=false;
            var goal=Point();
            if(!Solve(rail,goal,out var sol,out var origin,out _)||sol.Miss.Length()>Tolerance)
            {Observe(ai,"release-aim-error");return false;}
            if(origin.y-goal.y<=Plan.Floor+12){Observe(ai,"release-too-low");return false;}
            if(!Safe(origin,sol)){Observe(ai,"unsafe");abort=true;return false;}
            return true;
        }

        private static Vehicle? Owner(Collider c)
        {
            var part=c.GetComponent<VehicleDamagablePart>();
            return part!=null && part.rootVeh!=null?part.rootVeh:c.GetComponentInParent<Vehicle>();
        }

        private bool Friendly(Collider c)
        {
            var soldier=c.GetComponentInParent<Soldier>()??c.GetComponentInParent<BodyPart>()?.unit?.TryCast<Soldier>();
            if(soldier!=null)return soldier.IsAlive&&!ResourcesManager.IsEnemyFaction(faction,soldier.faction);
            var vehicle=Owner(c);
            return vehicle!=null && vehicle.life>0 && !ResourcesManager.IsEnemyFaction(faction,vehicle.GetVehicleFaction());
        }

        // Only at a real release. A single center ray misses hills beneath a
        // curved path. Include the short distance from aim height to ground.
        private bool Safe(Vector3 origin,AirDivePolicy.Solution solution)
        {
            int mask=ResourcesManager.bulletMask;
            var buffer=hits??=new Il2CppStructArray<RaycastHit>(48);
            float end=solution.Time+.05f;
            int steps=Math.Clamp((int)Math.Ceiling(end/.16f),4,24);
            var impact=origin+U(solution.Impact);
            var from=origin;
            bool contact=false;
            for(int i=1;i<=steps&&!contact;i++)
            {
                var to=origin+U(AirDivePolicy.PathPoint(end*i/steps));
                var segment=to-from;
                float length=segment.magnitude;
                int count=Physics.RaycastNonAlloc(new Ray(from,segment.normalized),buffer,length,mask,QueryTriggerInteraction.Ignore);
                if(count==buffer.Length){Gate("ray-overflow");return false;}
                float nearest=float.PositiveInfinity;
                Vector3 point=default;
                for(int j=0;j<count;j++)
                {
                    var hit=buffer[j];var c=hit.collider;
                    if(c==null||hit.distance>=nearest||Owner(c)?.Pointer==plane.Pointer)continue;
                    nearest=hit.distance;point=hit.point;
                }
                if(float.IsFinite(nearest))
                {
                    if((point-impact).magnitude>Math.Max(radius,8)){Gate("path-obstructed");return false;}
                    impact=point;contact=true;
                }
                from=to;
            }
            var all=nearby??=new Il2CppReferenceArray<Collider>(256);
            int n=Physics.OverlapSphereNonAlloc(impact,radius,all,mask,QueryTriggerInteraction.Ignore);
            if(n==all.Length){Gate("overlap-overflow");return false;}
            for(int i=0;i<n;i++)
            {
                var c=all[i];
                if(c!=null&&Friendly(c)){Gate("friendly-near-impact");return false;}
            }
            return true;
        }

        internal void Dispatched(int before,int cursor)
        {
            try
            {
                float now=Time.time;
                int left=Rack.Weapon.loadedAmmoCount;
                stop=true;
                Rack.Gun.pressTriggerRequest=false;
                if(!salvo.Confirm(now,before,left,Rack.Spec.Period,Rack.Weapon.nextAvailableShot))
                {
                    Observe(ai,"unconfirmed-shot");
                    if(left==before)Rack.NextBarrel=cursor;
                    else abort=true;
                    return;
                }
                ammo=left;
                nextGuide=0;
                if(salvo.Fired==1)firstTime=now;
                Observe(ai,salvo.Done?"last-shot":"first-shot");
                if(salvo.Done && ai!=null && ai.planeState==FlightState.doingDive)
                {
                    ai.ExitDive();
                    plane.Rotate(ai.RotationParallelToground(plane.transform.rotation));
                }
            }
            catch(Exception e){abort=true;Warning(e);}
        }
    }
}
