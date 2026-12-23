using HarmonyLib;
using UnityEngine;
using N=System.Numerics;

namespace ERRFO;

internal sealed class OpenMountTraverse
{
    private static readonly Dictionary<IntPtr,OpenMountTraverse> guns=new(),seats=new(),actors=new();
    // The native yaw field is symmetric. Share the existing rotation callbacks
    // (including the native fast path), but never register a casemate as an MG seat.
    private static readonly Dictionary<IntPtr,(IntPtr Owner,int Up)> isu=new();
    internal static bool Has(IntPtr id)=>guns.ContainsKey(id)||(isu.Count!=0&&isu.ContainsKey(id));
    private static bool enabled;
    internal static void Initialize()
    {
        foreach(string hook in new[]{nameof(OpenMountTraverseSpawn),nameof(OpenMountTraverseRotation),nameof(OpenMountTraverseDirection),nameof(OpenMountTraverseDestroy),nameof(RearDeckFinalIK),nameof(GroundRoofGunnerEnter),nameof(GroundRoofGunnerSeatReady)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("Open MG mount dependency: "+hook);
        enabled=true;
    }
    internal static void Clear(){enabled=false;guns.Clear();seats.Clear();actors.Clear();isu.Clear();}
    internal static int IsuElevation(string id)=>id switch
    {
        "ISU122" or "ISU122DSHK"=>22,
        "ISU122S" or "ISU122SDSHK" or "ISU152" or "ISU152DSHK"=>20,
        _=>0
    };
    internal static float IsuYaw(float angle)=>Math.Clamp(MathF.IEEERemainder(angle,360f),-3f,7f);
    private static void LimitIsu(Turret gun,int up)
    {
        var target=gun.targetRotation;
        if(target!=null)
        {
            target.leftRight=IsuYaw(target.leftRight);
            target.upDown=Math.Clamp(target.upDown,-up,3);
        }
        var current=gun.currentRotation;
        if(current!=null)
        {
            current.leftRight=IsuYaw(current.leftRight);
            current.upDown=Math.Clamp(current.upDown,-up,3);
        }
    }
    internal static void Bind(Soldier unit,Seats? slot)
    {
        if(slot!=null&&seats.TryGetValue(slot.Pointer,out var state)&&!state.failed)actors[unit.Pointer]=state;
        else actors.Remove(unit.Pointer);
    }
    private readonly Vehicle vehicle;
    private readonly TurretGun gun;
    private readonly Seats seat;
    private readonly Transform frame,chair,oldParent;
    private readonly Vector3 oldPosition;
    private readonly Quaternion oldRotation;
    private readonly string oldAnimation;
    private readonly int oldLimit;
    private readonly OpenMountSpace.Room room;
    private readonly OpenMountSpace.Geometry geometry;
    private readonly (float Min,float Max)[] limits=new (float,float)[101];
    private bool failed;
    private readonly bool landing;
    private int occupantFrame=-1;
    private IntPtr occupant;
    private static readonly int Crouch=Animator.StringToHash("Crouch");
    private static N.Vector3 V(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 V(N.Vector3 v)=>new(v.X,v.Y,v.Z);

    internal static bool Owns(Seats slot)=>seats.TryGetValue(slot.Pointer,out var s)&&!s.failed;
    internal static void Add(Vehicle v,bool landingReady=false)
    {
        if(!enabled||v==null||v.seats==null||!v.gameObject.scene.IsValid())return;
        string id=GroundWeaponPolicy.Normalize(v.gameObject.name);
        // LandingCraft hides Vehicle.Start. If both run, wait for the deck to be initialized.
        if(!landingReady && id is ("LVT2MGS" or "LVT4MGS") && Compatibility.HasHook(nameof(LandingMountSpawn)) && Compatibility.HasHook(nameof(LandingMountDestroy))
            && v.TryCast<LandingCraft>()!=null)return;
        int up=IsuElevation(Isu122Dshk.IsConverted(v)?"ISU122DSHK":id);
        if(up!=0)
        {
            var main=v.transform.Find("MainTurret")?.GetComponent<TurretGun>();
            if(main==null||main.yAxis==null||main.xAxis==null)return;
            main.yAxisBond=7;
            main.xAxisBond=up;
            main.xAxisBondDown=3;
            isu[main.Pointer]=(v.Pointer,up);
            LimitIsu(main,up);
            return;
        }
        var ordinary=OpenMountSpace.For(id);
        if(ordinary==null && id is not ("LVT2MGS" or "LVT4MGS" or "LVT2MGSDRIVABLE" or "LVT4MGSDRIVABLE"))return;
        foreach(var slot in v.seats)
        {
            var gun=slot?.connectedTurret?.TryCast<TurretGun>();
            if(gun==null||guns.ContainsKey(gun.Pointer))continue;
            var deck=OpenMountSpace.Landing(id,GroundWeaponPolicy.Normalize(gun.name));
            if(deck==null && (ordinary==null||gun.name!="TopMG"))continue;
            try
            {
                // Full ring mounts already support orbital movement. Only
                // these audited narrow pedestal stations are replaced.
                if(gun.yAxisBond>=180||gun.weapons?.Length!=1)continue;
                string ammo=gun.weapons[0]?.data?.name??"";
                if(deck==null ? ammo!="TWD_Browning50Cal" :
                    GroundWeaponPolicy.Normalize(ammo)!=(deck.Value.Side?"TWDBROWNING30CAL":"TWDBROWNING50CAL"))continue;
                var state=new OpenMountTraverse(v,slot!,gun,deck?.Area??ordinary!.Value,id=="M8GRAYHOUND",deck);
                guns[gun.Pointer]=state;seats[slot!.Pointer]=state;
                After(gun);
                if(state.failed)continue;
                Compatibility.Report("OpenMountTraverse",v.gameObject.name,"APPLIED",
                    $"interior foot placement + bounded arm reach;level yaw={state.limits[85].Min:F1}..{state.limits[85].Max:F1};native slew/camera");
            }
            catch(Exception e){Compatibility.Error("OpenMountTraverse",v.gameObject.name,e);}
        }
    }
    private OpenMountTraverse(Vehicle v,Seats slot,TurretGun weapon,OpenMountSpace.Room bounds,bool greyhound,OpenMountSpace.Deck? deck)
    {
        vehicle=v;seat=slot;gun=weapon;room=bounds;landing=deck!=null;
        chair=slot.seat?.transform??throw new InvalidDataException("Missing operator seat");
        var bearing=gun.yAxis?.transform;var pitch=gun.xAxis?.transform;
        if(bearing==null||pitch==null||slot.lefthandIsIK==null||slot.rightHandIK==null)throw new InvalidDataException("Missing gun axes/grips");
        frame=deck!=null?v.transform.Find("AnimatedBoad"):greyhound?v.transform.Find("Turret"):v.transform;
        if(deck!=null && (frame==null||!bearing.IsChildOf(frame)||!chair.IsChildOf(frame)||bearing.IsChildOf(chair)))
            throw new InvalidDataException("Unsupported landing craft mount");
        if(frame==null)throw new InvalidDataException("Missing Greyhound turret");
        oldParent=chair.parent;oldPosition=chair.localPosition;oldRotation=chair.localRotation;
        oldAnimation=slot.seat.onSeatAnimator_id;oldLimit=gun.yAxisBond;
        var basis=Quaternion.Inverse(frame.rotation)*bearing.parent.rotation;
        var grips=(slot.lefthandIsIK.position+slot.rightHandIK.position)*.5f;
        geometry=new(V(frame.InverseTransformPoint(bearing.position)),V(bearing.InverseTransformPoint(pitch.position)),
            V(pitch.InverseTransformPoint(grips)),new(basis.x,basis.y,basis.z,basis.w),frame.InverseTransformPoint(chair.position).y);
        int up=deck==null?85:gun.xAxisBond,down=deck==null?15:gun.xAxisBondDown;
        int previous=int.MinValue;
        for(int i=0;i<limits.Length;i++)
        {
            int angle=Math.Clamp(i-85,-up,down);
            limits[i]=angle==previous?limits[i-1]:OpenMountSpace.Limits(room,geometry,angle,deck,oldLimit);
            previous=angle;
        }
        int widest=(int)Math.Ceiling(limits.Max(l=>Math.Max(-l.Min,l.Max)));
        if(widest<=oldLimit)throw new InvalidDataException("No safe traverse expansion found");
        // No transform feedback into the weapon. The gun stays on its native
        // bearing; only the occupant anchor moves inside the vehicle.
        gun.yAxisBond=widest;
        if(deck?.Side!=true)slot.seat.onSeatAnimator_id="OnVehicleSeat_M2_Browning_Priest_NoLean";
        chair.SetParent(frame,true);
    }
    private (float Min,float Max) Arc(float pitch)
    {
        float p=Mathf.Clamp(pitch+85,0,100);int i=Math.Min(99,(int)p);
        // Interpolate continuously: discrete pitch bands caused horizontal edge jumps.
        float f=p-i;return (Mathf.Lerp(limits[i].Min,limits[i+1].Min,f),Mathf.Lerp(limits[i].Max,limits[i+1].Max,f));
    }
    internal static void Before(Turret turret)
    {
        if(isu.Count!=0&&isu.TryGetValue(turret.Pointer,out var casemate))
        {LimitIsu(turret,casemate.Up);return;}
        if(!guns.TryGetValue(turret.Pointer,out var s)||s.failed||turret.targetRotation==null)return;
        try
        {
            var arc=s.Arc(turret.targetRotation.upDown);
            turret.targetRotation.leftRight=Mathf.Clamp(Mathf.DeltaAngle(0,turret.targetRotation.leftRight),arc.Min,arc.Max);
        }
        catch(Exception e){s.Fail(e);}
    }
    internal static bool WithinArc(Turret turret,float yaw,float pitch)
    {
        if(isu.Count!=0&&isu.TryGetValue(turret.Pointer,out var casemate))
            return yaw>=-3&&yaw<=7&&pitch>=-casemate.Up&&pitch<=3;
        if(!guns.TryGetValue(turret.Pointer,out var state)||state.failed)return true;
        var arc=state.Arc(pitch);
        return yaw>=arc.Min&&yaw<=arc.Max;
    }
    internal static void After(Turret turret)
    {
        if(!guns.TryGetValue(turret.Pointer,out var s)||s.failed||turret.currentRotation==null)return;
        try{s.Place();}catch(Exception e){s.Fail(e);}
    }
    private void Place()
    {
        float yaw=gun.currentRotation.leftRight,pitch=gun.currentRotation.upDown;
        OpenMountSpace.Solve(room,geometry,yaw,pitch,out var feet);
        chair.position=frame.TransformPoint(V(feet));
        var forward=gun.yAxis.transform.parent.TransformDirection(Quaternion.Euler(0,yaw,0)*Vector3.forward);
        var grip=(seat.lefthandIsIK.position+seat.rightHandIK.position)*.5f;
        // On the outside of an LVT lane the feet stop moving laterally.
        // Do not add the resulting foot-to-grip angle to the gunner's yaw.
        var bearing=V(frame.InverseTransformDirection(forward));
        var facing=room.AlignBearing?bearing:OpenMountSpace.Facing(feet,V(frame.InverseTransformPoint(grip)),bearing);
        chair.rotation=Quaternion.LookRotation(frame.TransformDirection(V(facing)),frame.up);
        // Entry can complete after both native entry callbacks. Observe only
        // this seat, once per frame, rather than losing the pose binding during it.
        if(occupantFrame!=Time.frameCount)
        {
            occupantFrame=Time.frameCount;
            var unit=seat.unitSet;var pointer=unit?.Pointer??IntPtr.Zero;
            if(pointer!=occupant)
            {
                if(occupant!=IntPtr.Zero&&actors.TryGetValue(occupant,out var old)&&old==this)actors.Remove(occupant);
                occupant=pointer;
            }
            if(pointer!=IntPtr.Zero&&(!actors.TryGetValue(pointer,out var active)||active!=this))actors[pointer]=this;
        }
    }
    internal static void Direction(Turret turret,Vector3 direction,ref bool result)
    {
        if(result&&isu.Count!=0&&isu.ContainsKey(turret.Pointer))
        {
            var local=turret.yAxis.transform.parent.InverseTransformDirection(direction);
            result=WithinArc(turret,Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,
                -Mathf.Atan2(local.y,new Vector2(local.x,local.z).magnitude)*Mathf.Rad2Deg);
            return;
        }
        if(!result||!guns.TryGetValue(turret.Pointer,out var s)||s.failed)return;
        try
        {
            var d=turret.yAxis.transform.parent.InverseTransformDirection(direction);
            float yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,pitch=-Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg;
            var arc=s.Arc(pitch);result=yaw>=arc.Min&&yaw<=arc.Max;
        }
        catch(Exception e){s.Fail(e);}
    }
    internal static void Pose(Soldier unit,int layer)
    {
        if(layer!=0||!enabled||!actors.TryGetValue(unit.Pointer,out var s)||s.failed)return;
        if(unit.GetCurrentVehicleSeat()?.Pointer!=s.seat.Pointer)
        {
            if(s.seat.unitSet?.Pointer!=unit.Pointer&&!unit.IsEnteringOnVehicle())actors.Remove(unit.Pointer);
            return;
        }
        try{s.Place();s.IK(unit);}catch(Exception e){s.Fail(e);}
    }
    private void IK(Soldier unit)
    {
        var a=unit.m_Animator;if(a==null||!a.isHuman||!unit.IsAlive||unit.is_in_exit_veh_animation||unit.IsEnteringOnVehicle())return;
        var left=seat.lefthandIsIK;var right=seat.rightHandIK;
        var grip=chair.InverseTransformPoint((left.position+right.position)*.5f);
        bool cover=a.GetBool(Crouch)||(landing && unit.Pose==SoldierPose.Crouch);
        float hip=cover?.50f:landing?MountPosturePolicy.LandingHip(grip.y,gun.currentRotation.upDown):Mathf.Clamp(grip.y-.43f,.97f-MountPosturePolicy.MaxFiringDrop,.97f);
        var stance=V(frame.InverseTransformPoint(chair.position));
        var area=room.RightLvtSide?room.AtYaw(gun.currentRotation.leftRight):room;
        var body=OpenMountSpace.Body(area,stance,V(frame.InverseTransformDirection(chair.forward)),hip,cover);
        a.bodyPosition=frame.TransformPoint(V(body.Pelvis));
        a.bodyRotation=chair.rotation*Quaternion.Euler(body.Lean,0,0);
        float shift=area.BootShift(stance.X);
        var bootOffset=shift==0?Vector3.zero:frame.TransformVector(new Vector3(shift,0,0));
        void Foot(AvatarIKGoal goal,float x,float z)
        {a.SetIKPosition(goal,chair.TransformPoint(new(x,0,z))+bootOffset);a.SetIKPositionWeight(goal,1);a.SetIKRotation(goal,chair.rotation);a.SetIKRotationWeight(goal,.8f);}
        Foot(AvatarIKGoal.LeftFoot,-.13f,-.04f);Foot(AvatarIKGoal.RightFoot,.13f,.05f);
        if(cover)
        {
            if(landing)
            {
                a.SetIKPositionWeight(AvatarIKGoal.LeftHand,0);a.SetIKPositionWeight(AvatarIKGoal.RightHand,0);
                a.SetIKRotationWeight(AvatarIKGoal.LeftHand,0);a.SetIKRotationWeight(AvatarIKGoal.RightHand,0);
                a.SetIKHintPositionWeight(AvatarIKHint.LeftElbow,0);a.SetIKHintPositionWeight(AvatarIKHint.RightElbow,0);
                a.SetLookAtWeight(0);
            }
            return;
        }
        if(seat.reloadEndTime>Time.time)
        {
            // Preserve the reload's hand motion, but not its old body offset.
            // Native IK may still leave a shooting goal active during blending.
            a.SetIKPositionWeight(AvatarIKGoal.LeftHand,0);a.SetIKPositionWeight(AvatarIKGoal.RightHand,0);
            a.SetIKRotationWeight(AvatarIKGoal.LeftHand,0);a.SetIKRotationWeight(AvatarIKGoal.RightHand,0);
            a.SetIKHintPositionWeight(AvatarIKHint.LeftElbow,0);a.SetIKHintPositionWeight(AvatarIKHint.RightElbow,0);
            return;
        }
        if(room.AlignBearing)
        {
            // Read elevation only. The chair and body already own all horizontal rotation.
            var aim=chair.rotation*Quaternion.Euler(gun.currentRotation.upDown,0,0)*Vector3.forward;
            // Use the same body-local neck limit as the other roof stations.
            RoofGunnerGaze.ApplyDirection(a,aim);
        }
        else RoofGunnerGaze.Apply(a,gun.xAxis?.transform);
        // The foot envelope already constrains reach. A shoulder read here is
        // from the pre-IK animation, not the pelvis position assigned above;
        // clamping against it pulled both goals behind the real grips.
        void Hand(AvatarIKGoal goal,Transform target)
        {
            a.SetIKPosition(goal,target.position);a.SetIKPositionWeight(goal,1);
            a.SetIKRotation(goal,target.rotation);a.SetIKRotationWeight(goal,1);
        }
        Hand(AvatarIKGoal.LeftHand,left);
        Hand(AvatarIKGoal.RightHand,right);
        void Elbow(AvatarIKHint hint,float x)
        {a.SetIKHintPosition(hint,a.bodyPosition+chair.TransformVector(new(x,.18f,.12f)));a.SetIKHintPositionWeight(hint,.7f);}
        Elbow(AvatarIKHint.LeftElbow,-.32f);Elbow(AvatarIKHint.RightElbow,.32f);
    }
    private void Fail(Exception e)
    {
        if(failed)return;failed=true;gun.yAxisBond=oldLimit;
        if(chair!=null){chair.SetParent(oldParent,false);chair.localPosition=oldPosition;chair.localRotation=oldRotation;}
        if(seat.seat!=null)seat.seat.onSeatAnimator_id=oldAnimation;
        Compatibility.Error("OpenMountTraverse",vehicle.gameObject.name+";native station restored",e);
    }
    internal static void Forget(Vehicle vehicle)
    {
        if(isu.Count!=0)
        {
            var owner=vehicle.Pointer;
            foreach(var pair in isu)
                if(pair.Value.Owner==owner){isu.Remove(pair.Key);break;}
        }
        foreach(var pair in guns.Where(p=>p.Value.vehicle.Pointer==vehicle.Pointer).ToArray())
        {seats.Remove(pair.Value.seat.Pointer);guns.Remove(pair.Key);}
        foreach(var pair in actors.Where(p=>p.Value.vehicle.Pointer==vehicle.Pointer).ToArray())actors.Remove(pair.Key);
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class OpenMountTraverseSpawn
{[HarmonyPriority(Priority.Last)]private static void Postfix(Vehicle __instance)=>OpenMountTraverse.Add(__instance);}
[HarmonyPatch(typeof(LandingCraft),"Start")]
internal static class LandingMountSpawn
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(LandingCraft __instance)
    {
        // Scripted craft can skip Vehicle.Start. Set pitch before building
        // the per-degree traverse envelope, even on the first spawn.
        string id=GroundWeaponPolicy.Normalize(__instance.gameObject.name);
        if(id is not ("LVT2MGS" or "LVT4MGS"))return;
        try
        {
            if(__instance.seats!=null)
                foreach(var seat in __instance.seats)
                    if(seat?.connectedTurret is {} gun && gun!=null)
                        GroundMountElevation.LvtSeat(id,GroundWeaponPolicy.Normalize(gun.name),seat,gun);
        }
        catch(Exception e){Compatibility.Error("Landing gun elevation",id,e);}
        if(Compatibility.HasHook(nameof(LandingMountDestroy)))OpenMountTraverse.Add(__instance,true);
        // LandingCraft can bypass Vehicle.Start. Install is idempotent on the gun renderer.
        try{RoofGunSurfaces.Native(__instance);}
        catch(Exception error){Compatibility.Error("Landing gun surfaces",__instance.name_id,error);}
    }
}
[HarmonyPatch(typeof(LandingCraft),"OnDestroy")]
internal static class LandingMountDestroy
{private static void Prefix(LandingCraft __instance)=>OpenMountTraverse.Forget(__instance);}
[HarmonyPatch(typeof(Turret),nameof(Turret.ApplyRotation))]
internal static class OpenMountTraverseRotation
{
    private static void Prefix(Turret __instance)=>OpenMountTraverse.Before(__instance);
    private static void Postfix(Turret __instance)=>OpenMountTraverse.After(__instance);
}
[HarmonyPatch(typeof(Turret),nameof(Turret.CanShootInDirection))]
internal static class OpenMountTraverseDirection
{private static void Postfix(Turret __instance,Vector3 __0,ref bool __result)=>OpenMountTraverse.Direction(__instance,__0,ref __result);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class OpenMountTraverseDestroy
{private static void Prefix(Vehicle __instance)=>OpenMountTraverse.Forget(__instance);}
