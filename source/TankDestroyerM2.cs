using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// One real weapon: commander, gunner and rear-deck operator are mutually exclusive.
internal sealed class TankDestroyerM2
{
    private static readonly Dictionary<IntPtr,TankDestroyerM2> seats=new();
    private static readonly Dictionary<IntPtr,TankDestroyerM2> operators=new();
    private static readonly List<TankDestroyerM2> active=new();
    private readonly RearDeckGun mount;
    private sealed class Role
    {
        internal readonly Seats Seat;
        internal readonly VehicleSeat Original;
        internal readonly Turret Turret;
        internal readonly Transform? Left,Right;
        internal readonly bool Show,Hide;
        internal readonly float Max;
        internal readonly Vector3 Origin,Foot;
        internal readonly Quaternion Facing;
        internal Role(RearDeckGun mount,Seats slot)
        {
            Seat=slot;Original=slot.seat;Turret=slot.connectedTurret;
            if(Original==null||Turret==null||slot.visionPort!=null)
                throw new InvalidDataException("Expected original open-top crew seat");
            Left=slot.lefthandIsIK;Right=slot.rightHandIK;
            Show=slot.showUnitSet;Hide=slot.forceHideWeaponWhenHere;Max=slot.maxLookY;
            Origin=SeatOrigin(mount.Tower,Original.transform);
            if(Mathf.Abs(Origin.x)<.35f||Mathf.Abs(Origin.x)>.8f||Origin.z>-.2f||Origin.z<-.8f)
                throw new InvalidDataException("TD crew position changed; mounting skipped");
            // Behind the moving breech, rather than outside the fixed guards.
            Foot=new Vector3(Mathf.Sign(Origin.x)*.38f,Origin.y+.10f,
                mount.Layout==RearDeckGeometry.Layout.M36?-.64f:-.43f);
            Facing=Quaternion.Inverse(mount.Tower.rotation)*Original.transform.rotation;
        }
    }
    private readonly Role[] roles;
    private Role role;
    internal Seats Seat=>role.Seat;
    private VehicleSeat original=>role.Original;
    private Turret originalTurret=>role.Turret;
    private Vector3 origin=>role.Origin;
    private Vector3 foot=>role.Foot;
    private Quaternion originalFacing=>role.Facing;
    private readonly VehicleSeat standing;
    private readonly RearDeckOperatingPose pose=new();
    private readonly DestroyerGunReach reach=new();
    private Soldier? owner,evicted;
    private SoldierAI? evictedAI;
    private Vector3 initialHip,initialLeftFoot,initialRightFoot;
    private Quaternion initialBody;
    private RearDeckGunnerIK? ik;
    private bool requested,failed,measured,externalReleased;
    private float travel,requestTime,nextPose,crouchUntil,exitReadyTime,originalReloadEnd;
    internal bool Bound {get;private set;}
    internal bool Reserved=>requested||Bound;
    internal bool CanYieldToExternal=>Reserved&&owner!=null&&RoofGunnerAI.Ai(owner)&&RoofSeatTransitions.Ready(owner);
    internal bool Ready=>Bound&&requested&&travel>=.999f&&grasp>=.999f&&!mount.Transferring&&Time.unscaledTime>=exitReadyTime;
    internal Transform Chair=>standing.transform;
    internal const float ChangeSeconds=.65f;
    private float grasp;
    internal float Grasp=>grasp;
    internal float Lift=>M4CommanderMotion.Ease(.04f,.68f,travel);
    internal static float TurnAt(float t)=>M4CommanderMotion.Ease(.02f,.94f,t);
    private float Turn=>TurnAt(travel);
    internal float Crouch=>reach.Crouch(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown)+.42f*(1-Mathf.SmoothStep(0,1,travel));
    internal static TankDestroyerM2? For(Seats? slot)=>slot!=null&&seats.TryGetValue(slot.Pointer,out var s)?s:null;
    internal static TankDestroyerM2? For(IntPtr seat)=>seats.GetValueOrDefault(seat);
    internal static TankDestroyerM2? Changing(Soldier unit)
        =>operators.TryGetValue(unit.Pointer,out var s)&&s.Bound?s:null;
    internal Seats CommanderSeat=>roles[0].Seat;
    internal Seats GunnerSeat=>roles[1].Seat;
    internal Soldier? Operator=>owner;
    internal bool Requested=>requested;
    internal void SetAiOpen(bool value)
    {
        var unit=CommanderSeat.unitSet;
        if(!RoofGunnerAI.Ai(unit)||owner!=null&&!RoofGunnerAI.Ai(owner))return;
        // AI crew must finish returning to a native seat before using the
        // manual takeover path, which intentionally ejects a rear operator.
        if(value){if(!requested&&RoofGunnerAI.PrepareInternal(mount))Toggle(unit);}
        else if(requested && owner?.Pointer==unit.Pointer)Toggle(unit);
    }
    internal bool CanAiAim(Vector3 world)
    {
        if(role!=roles[0] && Reserved)return false;
        if(role!=roles[0]){role=roles[0];ConfigureReach();}
        RoofAiAim.Angles(mount.Gun,world,out float yaw,out float pitch);
        // The settled commander envelope is built once, not rebuilt for every target.
        return reach.Clamp(yaw,pitch,out var y,out var p)&&Mathf.Abs(Mathf.DeltaAngle(yaw,y))<1&&Mathf.Abs(p-pitch)<1;
    }
    internal bool IsOtherWeapon(TurretGun? gun)=>gun!=null&&gun.Pointer!=mount.Gun.Pointer;
    internal void RememberReload(float duration)
    {
        originalReloadEnd=Mathf.Max(originalReloadEnd,Time.time+duration);
        owner?.m_Animator?.ResetTrigger("ReloadTurret");
    }
    internal bool Owns(Seats? slot)=>Bound&&slot?.Pointer==Seat.Pointer;
    private static System.Numerics.Vector3 N(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 SeatOrigin(Transform tower,Transform seat)
    {
        // Avoid rounding in large world coordinates for seats below the turret.
        Vector3 p=Vector3.zero;
        for(var node=seat;node!=null;node=node.parent)
        {
            if(node.Pointer==tower.Pointer)return p;
            p=node.localPosition+node.localRotation*Vector3.Scale(node.localScale,p);
        }
        return tower.InverseTransformPoint(seat.position);
    }
    private static void SetMount(DestroyerGunReach r,RearDeckGeometry.Layout layout,Vector3 offset,Vector3 left,Vector3 right)
    {
        var pivot=RearDeckGeometry.Pivot(layout);
        r.Pivot=new(pivot.X,RearDeckGeometry.MountHeight(layout),pivot.Z);
        r.Jackson=layout==RearDeckGeometry.Layout.M36;
        r.PitchOffset=N(offset);r.LeftGrip=N(left);r.RightGrip=N(right);
    }
    internal static IEnumerable<Action> ReachJobs(string id,Func<GameObject?> vehicle,Func<GameObject?> donor)
    {
        // Snapshot only immutable coordinates. No crew, gun or transform is
        // retained by the tables, and no prefab is instantiated or modified.
        DestroyerGunReach[]? roles=null;
        yield return ()=>
        {
            var v=vehicle()?.GetComponent<Vehicle>();
            var tower=v?.transform.Find("TurretData/TurretY");
            var gun=donor()?.transform.Find("TurretPivot/Turret1/TopMG")?.GetComponent<TurretGun>();
            var pitch=gun?.xAxis?.transform;
            var left=pitch?.Find("IkLeft");var right=pitch?.Find("IkRight");
            if(v==null||tower==null||left==null||right==null)return;
            var layout=RearDeckGeometry.For(id);
            var list=new List<DestroyerGunReach>(2);
            foreach(int index in new[]{3,1})
            {
                var seat=RoofCrewOrder.Original(v,index)?.seat;
                if(seat==null)continue;
                var r=new DestroyerGunReach();
                SetMount(r,layout,RearDeckGun.CradleOffset,left.localPosition,right.localPosition);
                r.Foot=new(0,SeatOrigin(tower,seat.transform).y+.10f,0);
                list.Add(r);
            }
            roles=list.ToArray();
        };
        for(int i=0;i<=DestroyerGunReach.Up+DestroyerGunReach.Down;i+=DestroyerGunReach.Slice)
        {
            int first=i;
            yield return ()=>{if(roles!=null)foreach(var r in roles)r.PrepareRows(first);};
        }
    }
    internal TankDestroyerM2(RearDeckGun mounting,Seats commander,Seats gunner)
    {
        foreach(string hook in new[]{nameof(DestroyerM2ReloadScope),nameof(DestroyerM2ReloadSeat),nameof(DestroyerM2ReloadProp)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("TD M2 animation dependency unavailable: "+hook);
        mount=mounting;roles=new[]{new Role(mount,commander),new Role(mount,gunner)};role=roles[0];
        var tower=mount.Tower;
        var root=M4SplitHatch.Child("ERRFO TD commander M2 station",tower);
        standing=root.AddComponent<VehicleSeat>();standing.onSeatAnimator_id="OnVehicleSeat_M2_Browning";standing.canCrouch=false;
        var pitch=mount.Gun.xAxis.transform;
        Vector3 Grip(Transform t)=>t.parent?.Pointer==pitch.Pointer?t.localPosition:pitch.InverseTransformPoint(t.position);
        SetMount(reach,mount.Layout,pitch.localPosition,Grip(mount.Seat.lefthandIsIK),Grip(mount.Seat.rightHandIK));
        ConfigureReach();
        root.transform.localPosition=origin;root.transform.localRotation=originalFacing;
        foreach(var r in roles)seats.Add(r.Seat.Pointer,this);
    }
    private void ConfigureReach()
    {
        reach.Jackson=mount.Layout==RearDeckGeometry.Layout.M36;reach.Foot=N(foot);reach.LeftArm=reach.RightArm=.52f;reach.ShoulderRise=.43f;reach.HalfShoulders=.18f;
        if(!reach.Build())throw new InvalidDataException("No hand-reachable TD crew arc");
    }
    internal bool CanFire=>Ready && owner!=null && owner.IsAlive &&
        owner.GetCurrentVehicleSeat()?.Pointer==Seat.Pointer;
    internal void Toggle(Soldier player)
    {
        var selected=player.GetCurrentVehicleSeat();
        var next=roles.FirstOrDefault(r=>r.Seat.Pointer==selected?.Pointer && r.Seat.unitSet?.Pointer==player.Pointer);
        if(failed||!mount.Intact||next==null)return;
        if(next==role && owner?.Pointer==player.Pointer)
        {
            if(Bound)
            {
                requested=!requested;var direction=mount.Tower.forward;
                if(requested && reach.Clamp(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown,out var y,out var p))
                {mount.BeginHandoff(y,p);direction=mount.Tower.TransformDirection(Quaternion.Euler(0,y,0)*Vector3.forward);}
                DestroyerM2View.Face(player,Seat,mount.Vehicle,direction,ChangeSeconds*(requested?1-travel:travel));return;
            }
            if(requested){Cancel();return;}
        }
        // Internal roles preempt each other. The previous operator stays in their
        // native seat; only a rear-deck operator dismounts as crouched infantry.
        if(Reserved)Cancel();
        role=next;ConfigureReach();
        owner=player;requested=true;requestTime=Time.unscaledTime;measured=false;
        var actor=player.m_Animator;
        initialHip=mount.Tower.InverseTransformPoint(actor!=null?actor.bodyPosition:original.transform.position+mount.Vehicle.transform.up*.6f);
        initialBody=actor!=null?Quaternion.Inverse(mount.Tower.rotation)*actor.bodyRotation:originalFacing;
        initialLeftFoot=mount.Tower.InverseTransformPoint(actor?.GetBoneTransform(HumanBodyBones.LeftFoot)?.position??original.transform.position);
        initialRightFoot=mount.Tower.InverseTransformPoint(actor?.GetBoneTransform(HumanBodyBones.RightFoot)?.position??original.transform.position);
        mount.Gun.StopFire();
        if(!active.Contains(this))active.Add(this);
        var external=mount.Seat.unitSet;
        if(external!=null&&external.IsAlive&&external.GetCurrentVehicleSeat()?.Pointer==mount.Seat.Pointer)
        {
            evicted=external;evictedAI=external.GetComponent<SoldierAI>();
            externalReleased=false;crouchUntil=exitReadyTime=0;
            // The existing external exit coroutine retains feet position and velocity.
            mount.LeaveStation("takeover");
        }
        else if(evicted==null||!evicted.IsAlive)
        {evicted=null;externalReleased=true;crouchUntil=exitReadyTime=0;}
        // An internal takeover during an external exit must not discard that
        // soldier's pending crouch/clearance gate.
    }
    internal void ExternalReleased(Soldier unit)
    {
        if(evicted?.Pointer!=unit.Pointer)return;
        externalReleased=true;
        if(unit.GetCurrentVehicleSeat()?.seatVehicle?.Pointer==mount.Vehicle.Pointer &&
            unit.GetCurrentVehicleSeat()?.Pointer!=mount.Seat.Pointer)
        {evicted=null;evictedAI=null;crouchUntil=exitReadyTime=0;}
    }
    private void Attach()
    {
        var gun=mount.Gun;
        mount.Supply();
        gun.xAxisBond=RearDeckGeometry.InternalElevation;gun.xAxisBondDown=RearDeckGeometry.InternalDepression;
        mount.InitializeBearing();
        float oldYaw=gun.currentRotation.leftRight,oldPitch=gun.currentRotation.upDown;
        originalTurret.TryCast<TurretGun>()?.StopFire();
        RearDeckAim.HoldAtCurrent(originalTurret);originalTurret.ForceDisableTurretSound();
        if(!reach.Clamp(oldYaw,oldPitch,out float yaw,out float pitch))throw new InvalidOperationException("No commander operating angle");
        originalReloadEnd=Seat.reloadEndTime;Seat.reloadEndTime=0;
        owner?.m_Animator?.ResetTrigger("ReloadTurret");
        Bound=true;travel=grasp=0;Chair.localPosition=origin;Chair.localRotation=originalFacing;
        ownerPtr=owner!.Pointer;
        operators[ownerPtr]=this;
        // Unlink the empty external slot while the commander owns the same gun.
        mount.Seat.connectedTurret=null!;Seat.connectedTurret=gun;
        Seat.seat=standing;Seat.visionPort=null!;Seat.showUnitSet=true;
        Seat.forceHideWeaponWhenHere=true;Seat.maxLookY=RearDeckGeometry.InternalElevation;
        Seat.lefthandIsIK=mount.Seat.lefthandIsIK;Seat.rightHandIK=mount.Seat.rightHandIK;
        gun.SetTurretSeatIdOnvehicle(Seat.seatID);
        gun.enabled=true;
        Refresh(owner);
        gun.OnUnitEntersTurret();owner!.SetPoseVehicle(true);
        // Seat binding may change target state; restore the actual old bearing
        // once, then let native slew travel to the nearest reachable angle.
        mount.ApplyYaw(oldYaw);gun.currentRotation.upDown=gun.targetRotation.upDown=oldPitch;
        gun.xAxis.transform.localRotation=Quaternion.Euler(oldPitch,0,0);
        mount.BeginHandoff(yaw,pitch);
        DestroyerM2View.Face(owner!,Seat,mount.Vehicle,mount.Tower.TransformDirection(Quaternion.Euler(0,yaw,0)*Vector3.forward),ChangeSeconds);
        BindPose(owner);
        pose.Apply(owner!,true);
    }
    private void Refresh(Soldier? player)
    {
        if(player==null||!player.IsAlive||Seat.unitSet?.Pointer!=player.Pointer||player.GetCurrentVehicleSeat()?.Pointer!=Seat.Pointer)return;
        player.SetOnVehicle(Seat,null!);
        var pc=PlayerController.currentController;
        if(pc?.ControlledCharacter?.Pointer==player.Pointer)
        {
            pc.selectedVehicleTurret=Seat.seatID;
            if(VehicleGUI.instance!=null)VehicleGUI.SetVehicleGUIEnabled(Seat,mount.Vehicle.name_id);
        }
    }
    internal void BindPose(Soldier unit)
    {
        if(!Bound||unit.m_Animator==null)return;
        ik=unit.m_Animator.GetComponent<RearDeckGunnerIK>()??unit.m_Animator.gameObject.AddComponent<RearDeckGunnerIK>();
        ik.Bind(unit,mount);
    }
    internal Vector3 Body()
    {
        var hip=reach.Hip(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown);
        var pos=Vector3.Lerp(initialHip,new Vector3(hip.X,hip.Y,hip.Z),Mathf.SmoothStep(0,1,travel));
        if(reach.Jackson && travel>0)
        {
            // Ease away from the side before the shoulders sweep across the rim.
            var safe=reach.ConstrainBody(N(pos));
            pos.x=Mathf.Lerp(pos.x,safe.X,M4CommanderMotion.Ease(0,.3f,travel));
        }
        return mount.Tower.TransformPoint(pos);
    }
    internal Quaternion BodyRotation=>Quaternion.Slerp(mount.Tower.rotation*initialBody,
        mount.Tower.rotation*Quaternion.Euler(0,reach.FacingAt(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown),0),Turn);
    internal Vector3 ConstrainBody(Vector3 body)
    {
        if(!reach.Jackson && travel<.999f)return body;
        var p=reach.ConstrainBody(N(mount.Tower.InverseTransformPoint(body)));
        return mount.Tower.TransformPoint(new Vector3(p.X,p.Y,p.Z));
    }
    internal Vector3 Foot(bool left,Vector3 target)=>Vector3.Lerp(mount.Tower.TransformPoint(left?initialLeftFoot:initialRightFoot),target,Mathf.SmoothStep(0,1,travel));
    internal void Measure(float left,float right,float shoulderRise,float shoulderWidth)
    {
        if(measured)return;measured=true;
        reach.LeftArm=left;reach.RightArm=right;
        reach.ShoulderRise=Mathf.Clamp(shoulderRise,.32f,.55f);reach.HalfShoulders=Mathf.Clamp(shoulderWidth*.5f,.12f,.23f);
        if(!reach.Build()){requested=false;return;}
        if(mount.Transferring && reach.Clamp(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown,out var refinedYaw,out var refinedPitch))
            mount.BeginHandoff(refinedYaw,refinedPitch);
        reach.Clamp(180,0,out float y,out float p);
    }
    internal bool LimitYaw(float desired,out float limited)=>reach.Clamp(desired,mount.Gun.currentRotation.upDown,out limited,out _);
    internal void ConstrainRecoil()
    {
        var gun=mount.Gun;
        if(reach.Clamp(gun.currentRotation.leftRight,gun.currentRotation.upDown,out var y,out var p))
        {gun.currentRotation.leftRight=y;gun.currentRotation.upDown=p;}
        if(reach.Clamp(gun.targetRotation.leftRight,gun.targetRotation.upDown,out y,out p))
        {gun.targetRotation.leftRight=gun.currentRotation.leftRight+Mathf.DeltaAngle(gun.currentRotation.leftRight,y);gun.targetRotation.upDown=p;}
    }
    internal void ClampAim()
    {
        var gun=mount.Gun;
        if(!Ready){RearDeckAim.HoldAtCurrent(gun);return;}
        if(reach.Clamp(gun.targetRotation.leftRight,gun.targetRotation.upDown,out var yaw,out var pitch))
        {gun.targetRotation.leftRight=gun.currentRotation.leftRight+Mathf.DeltaAngle(gun.currentRotation.leftRight,yaw);gun.targetRotation.upDown=pitch;}
        else RearDeckAim.HoldAtCurrent(gun);
    }
    private void CrouchEvicted()
    {
        if(!externalReleased||evicted==null||!evicted.IsAlive||evicted.IsOnVehicle())return;
        if(crouchUntil==0){crouchUntil=Time.unscaledTime+.8f;exitReadyTime=Time.unscaledTime+.8f;}
        if(Time.unscaledTime>crouchUntil)return;
        if(evicted.Pose!=SoldierPose.Crouch)evicted.SetPose(SoldierPose.Crouch,true,false,.15f);
        if(PlayerController.currentController?.ControlledCharacter?.Pointer==evicted.Pointer)
            PlayerController.currentController.pose=SoldierPose.Crouch;
        if(evictedAI!=null)evictedAI.pose=SoldierPose.Crouch;
    }
    private IntPtr ownerPtr;
    private bool IsFinishingExit()=>evicted!=null&&evicted.IsAlive&&Time.unscaledTime<requestTime+4 &&
        (!externalReleased||evicted.IsOnVehicle()||crouchUntil==0||Time.unscaledTime<crouchUntil);
    private void Update()
    {
        CrouchEvicted();
        if(!requested&&!Bound&&owner==null)
        {
            if(!IsFinishingExit()){active.Remove(this);}
            return;
        }
        if(!mount.Intact||owner==null||!owner.IsAlive||owner.GetCurrentVehicleSeat()?.Pointer!=Seat.Pointer){Cancel();return;}
        if(!Bound)
        {
            if(!requested){Cancel();return;}
            if(evicted!=null&&evicted.IsAlive&&(!externalReleased||evicted.IsOnVehicle()))
            {
                if(Time.unscaledTime-requestTime>3){Cancel();Plugin.Logger.LogWarning("TD M2 takeover cancelled: previous operator did not finish dismount");}
                return;
            }
            if(mount.Seat.unitSet!=null&&mount.Seat.unitSet.IsOnVehicle())return;
            if(!RoofSeatTransitions.Ready(owner))return;
            if(Seat.unitSet?.Pointer!=owner.Pointer){Cancel(false);return;}
            mount.Seat.unitSet=null!;Attach();
        }
        if(requested)mount.TickHandoff();
        else if(mount.Transferring)mount.EndHandoff();
        travel=Mathf.MoveTowards(travel,requested?1:0,Time.deltaTime/ChangeSeconds);
        // Raise both hands while turning. A slewing gun delays wrist contact only.
        float desiredGrip=Mathf.Min(M4CommanderMotion.Ease(.28f,1,travel),
            M4CommanderMotion.Ease(.28f,1,mount.HandoffProgress));
        if(!requested)desiredGrip=Mathf.Min(grasp,desiredGrip);
        grasp=Mathf.MoveTowards(grasp,desiredGrip,Time.deltaTime*5f);
        float t=Mathf.SmoothStep(0,1,travel);
        var feet=reach.FeetAt(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown);
        Chair.localPosition=Vector3.Lerp(origin,new Vector3(feet.X,feet.Y,feet.Z),t);
        var facing=reach.FacingAt(mount.Gun.currentRotation.leftRight,mount.Gun.currentRotation.upDown);
        Chair.localRotation=Quaternion.Slerp(originalFacing,Quaternion.Euler(0,facing,0),Turn);
        if(Time.unscaledTime>=nextPose){nextPose=Time.unscaledTime+.2f;pose.Apply(owner,true);BindPose(owner);}
        if(!CanFire)mount.Gun.StopFire();
        if(!requested&&travel<=0)Cancel();
    }
    internal void Cancel(bool refresh=true)
    {
        requested=false;if(mount.Gun!=null){mount.Gun.StopFire();mount.EndHandoff();}pose.Release();if(ik!=null)ik.enabled=false;
        bool was=Bound;Bound=false;travel=0;
        if(ownerPtr!=IntPtr.Zero){operators.Remove(ownerPtr);ownerPtr=IntPtr.Zero;}
        else if(owner!=null)operators.Remove(owner.Pointer);
        if(was && original!=null && originalTurret!=null && mount.Vehicle!=null)
        {
            Seat.seat=original;Seat.connectedTurret=originalTurret;
            Seat.lefthandIsIK=role.Left!;Seat.rightHandIK=role.Right!;
            Seat.showUnitSet=role.Show;Seat.forceHideWeaponWhenHere=role.Hide;Seat.maxLookY=role.Max;
            Seat.reloadEndTime=originalReloadEnd>Time.time?originalReloadEnd:0;
            mount.Seat.connectedTurret=mount.Gun;
            if(mount.Gun!=null)
            {
                mount.Gun.xAxisBond=RearDeckGeometry.ExternalElevation;mount.Gun.xAxisBondDown=RearDeckGeometry.DestroyerDepression;
                mount.Gun.SetTurretSeatIdOnvehicle(mount.IdleSeatIndex);
                if(!mount.ExternalEnabled)mount.Gun.enabled=false;
            }
            if(refresh)Refresh(owner);
        }
        owner=null;
        // Complete an already requested exit even if the commander cancels or
        // leaves during its coroutine; the expelled soldier still crouches.
        bool finishingExit=IsFinishingExit();
        if(!finishingExit)active.Remove(this);
    }
    internal void Dispose()
    {
        // Destruction may run after native turret/seat teardown. Drop managed
        // registrations without starting another native seating coroutine.
        requested=false;Bound=false;
        if(ownerPtr!=IntPtr.Zero){operators.Remove(ownerPtr);ownerPtr=IntPtr.Zero;}
        else if(owner!=null)operators.Remove(owner.Pointer);
        owner=null;pose.Release();if(ik!=null)ik.enabled=false;
        active.Remove(this);foreach(var r in roles)seats.Remove(r.Seat.Pointer);if(standing!=null)Object.Destroy(standing.gameObject);
    }
    internal static void Tick()
    {
        if(Time.timeScale<=0)return;
        for(int i=active.Count-1;i>=0;i--)
        {
            var s=active[i];
            try{s.Update();}
            catch(Exception e){s.failed=true;try{s.Cancel();}catch{}Compatibility.Error("TD M2","commander control",e);}
        }
    }
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.PlayEnterVehicleAnim))]
internal static class DestroyerM2EntryPose
{
    private static bool Prefix(Soldier __instance)
    {var s=TankDestroyerM2.Changing(__instance);if(s==null)return true;s.BindPose(__instance);return false;}
}
[HarmonyPatch(typeof(Seats),nameof(Seats.CanAim))]
internal static class DestroyerM2Scope
{
    private static bool Prefix(Seats __instance,ref bool __result)
    {var s=TankDestroyerM2.For(__instance);if(s?.Owns(__instance)!=true||s.Ready)return true;__result=false;return false;}
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.SwitchSeat))]
internal static class DestroyerM2SeatSwitch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Soldier __instance,Seats __0,bool __runOriginal)
    {
        if(!__runOriginal||!RoofGunnerAI.SeatSwitch(__instance,__0))return;
        var old=__instance.GetCurrentVehicleSeat();
        if(old?.Pointer==__0?.Pointer)return;
        var leaving=TankDestroyerM2.For(old);
        if(leaving!=null && old?.connectedTurret!=null)
        {RearDeckAim.HoldAtCurrent(old.connectedTurret);old.connectedTurret.ForceDisableTurretSound();}
        if(leaving?.Owns(old)==true)leaving.Cancel(false);
        var arriving=TankDestroyerM2.For(__0);
        if(arriving?.Owns(__0)==true)arriving.Cancel(false);
    }
}
