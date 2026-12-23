using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal sealed class DshkCommanderHatch
{
    private static readonly Dictionary<IntPtr,DshkCommanderHatch> vehicles=new(),guns=new();
    private static readonly List<DshkCommanderHatch> active=new();
    private readonly Vehicle vehicle;
    private readonly Seats slot;
    private readonly int index;
    private readonly TurretGun gun;
    private readonly TurretCommander commander;
    private readonly VehicleSeat inside,outside;
    private readonly VehViewPort port;
    private readonly Transform left,right;
    private readonly Transform bearing,pitch,leftGoal,rightGoal;
    private readonly DshkOperatingPose pose=new();
    private readonly Vector3 standing;
    private readonly float gripLever,gripRise;
    private Vector3 cameraStart;
    private Quaternion rotationStart;
    private float cameraFrom;
    private Soldier? cameraOwner;
    private readonly float outsideLook;
    private readonly bool outsideHide;
    private readonly DshkHatchVisual hatch;
    private float travel;
    private bool opening,exposed;

    private DshkCommanderHatch(Vehicle v,Seats s,int index,bool isTank)
    {
        vehicle=v;slot=s;this.index=index;
        gun=s.connectedTurret.Cast<TurretGun>();outside=s.seat;standing=outside.transform.localPosition;
        left=s.lefthandIsIK;right=s.rightHandIK;outsideLook=s.maxLookY;outsideHide=s.forceHideWeaponWhenHere;
        Transform frame=isTank?v.transform.Find("MainTurret/AxisY"):v.transform;
        inside=frame.Find("Seat0 (3)").GetComponent<VehicleSeat>();
        commander=frame.Find(isTank?"turretLookPos":"MainTurret/turretLookPos").GetComponent<TurretCommander>();
        if(!inside || !commander || !outside || !left || !right || !gun.scopePosition)
            throw new InvalidDataException("Incomplete DShK commander seat");
        var existing=frame.Find("VisionPort_ita_periscope (1)");
        if(existing!=null)port=existing.GetComponent<VehViewPort>();
        else if(isTank)
        {
            // The DShK prefab omits the commander's scope, but retains the identical gunner's optic.
            var donor=frame.Find("VisionPort_ita_periscope").GetComponent<VehViewPort>();
            port=UnityEngine.Object.Instantiate(donor,frame,false);
            port.name="ERRFO IS-2 commander periscope";
            port.transform.localPosition=new(-.5092f,1.295f,-.4573f);
            port.transform.localRotation=Quaternion.identity;
        }
        else throw new InvalidDataException("Missing ISU commander periscope");
        if(port==null || port.camPos==null)throw new InvalidDataException("Incomplete DShK periscope");
        commander.alignPeriscope=port.transform;
        bearing=gun.yAxis.transform;pitch=gun.xAxis.transform;
        var grip=(left.position+right.position)*.5f-pitch.position;
        gripLever=Mathf.Max(0,-Vector3.Dot(grip,pitch.forward));gripRise=Vector3.Dot(grip,pitch.up);
        leftGoal=M4SplitHatch.Child("ERRFO DShK left hand",outside.transform).transform;
        rightGoal=M4SplitHatch.Child("ERRFO DShK right hand",outside.transform).transform;
        hatch=new DshkHatchVisual(v,bearing);
        outside.canCrouch=false;
        commander.rootVehicle=v;
        commander.SetTurretSeatIdOnvehicle(index);
        gun.SetTurretSeatIdOnvehicle(index);
        Bind(false,initialize:true);
    }

    internal static void Register(Vehicle v)
    {
        var id=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(v.name_id)?v.gameObject.name:v.name_id);
        if(id is not ("IS21944DSHK" or "ISU122SDSHK" or "ISU152DSHK") || vehicles.ContainsKey(v.Pointer))return;
        try
        {
            var seats=v.seats;
            int i=id=="IS21944DSHK"?3:2;
            var slot=RoofCrewOrder.Original(v,i);
            if(seats==null || seats.Length<=i || slot?.connectedTurret?.name!="DSHK")
                throw new InvalidDataException("DShK slot changed");
            var state=new DshkCommanderHatch(v,slot,slot.GetSeatIndexInVehicle(),id=="IS21944DSHK");
            vehicles.Add(v.Pointer,state);guns.Add(state.gun.Pointer,state);
        }
        catch(Exception e){Compatibility.Error("DShK commander hatch",id,e);}
    }
    internal static void Forget(Vehicle v)
    {
        if(vehicles.Remove(v.Pointer,out var h)){guns.Remove(h.gun.Pointer);active.Remove(h);h.pose.Release();h.hatch.Dispose();}
    }
    internal static DshkCommanderHatch? For(Seats? seat)=>seat!=null?For(seat.Pointer,seat.seatVehicle):null;
    internal static DshkCommanderHatch? For(IntPtr seat,Vehicle? vehicle)
        =>vehicle!=null&&vehicles.TryGetValue(vehicle.Pointer,out var h)&&h.slot.Pointer==seat?h:null;
    internal static bool CanFire(TurretGun t)=>!guns.TryGetValue(t.Pointer,out var h) || h.opening && h.travel>=.98f;
    internal static bool DebrisOpening(Vehicle v)=>vehicles.TryGetValue(v.Pointer,out var h)&&h.travel>.82f;
    internal static bool HoldBearing(Turret turret)=>
        guns.TryGetValue(turret.Pointer,out var h) && (!h.opening || h.travel<1);
    // Supply enumerates connected seat turrets. Expose the real gun only for that native call.
    internal static DshkCommanderHatch? BeginRefill(Vehicle v)
    {
        if(!vehicles.TryGetValue(v.Pointer,out var h) || h.slot.connectedTurret?.Pointer!=h.commander.Pointer)return null;
        h.slot.connectedTurret=h.gun;
        return h;
    }
    internal void EndRefill(){if(!exposed && slot.connectedTurret?.Pointer==gun.Pointer)slot.connectedTurret=commander;}
    internal static void Painted(CamouflageManager manager,Texture? selected=null)
    {
        var v=manager.GetComponent<Vehicle>();
        if(v!=null && vehicles.TryGetValue(v.Pointer,out var h))
            try{h.hatch.SyncPaint(selected);}catch(Exception e){Compatibility.Error("DShK camouflage",v.name_id,e);}
    }

    internal static DshkCommanderHatch? ForVehicle(Vehicle v)=>vehicles.GetValueOrDefault(v.Pointer);
    internal Seats AiSeat=>slot;
    internal TurretGun AiGun=>gun;
    internal bool Raised=>opening;
    internal bool Ready=>opening && travel>=.98f;
    internal void SetAiOpen(bool value){if(opening!=value)Toggle();}
    internal void Toggle()
    {
        if(vehicle.vehicleDisabled)return;
        var pc=PlayerController.currentController;
        var cam=ResourcesManager.mainCamera;
        cameraOwner=PlayerController.fpsCamera && cam!=null && pc?.ControlledCharacter?.GetCurrentVehicleSeat()?.Pointer==slot.Pointer?pc.ControlledCharacter:null;
        if(cameraOwner!=null && cam!=null)
        {
            cameraStart=bearing.InverseTransformPoint(cam.transform.position);
            rotationStart=Quaternion.Inverse(bearing.rotation)*cam.transform.rotation;
            cameraFrom=travel;
        }
        opening=!opening;
        if(!opening)gun.StopFire();
        if(!active.Contains(this))active.Add(this);
    }
    private void Bind(bool up,bool initialize=false)
    {
        exposed=up;
        if(!up)pose.Release();
        if(up && port.gameObject.activeSelf)port.Disable();
        slot.seat=up?outside:inside;slot.connectedTurret=up?gun:commander;
        slot.visionPort=up?null!:port;slot.lefthandIsIK=up?leftGoal:null!;slot.rightHandIK=up?rightGoal:null!;
        slot.forceHideWeaponWhenHere=!up||outsideHide;slot.maxLookY=up?Math.Max(85,outsideLook):180;
        // Vehicle.Awake initialized only the stock DShK seat. SetVehicle activates the
        // newly assigned interior anchor so the soldier and camera stay alive when parented.
        if(initialize)slot.SetVehicle(vehicle);
        slot.showUnitSet=up;
        slot.connectedTurret.SetTurretSeatIdOnvehicle(index);
        var unit=slot.unitSet;
        if(unit==null || !unit.IsAlive || unit.GetCurrentVehicleSeat()?.Pointer!=slot.Pointer)return;
        unit.SetOnVehicle(slot,null!);
        if(up)
        {
            if(unit.transform.parent==outside.transform)
                unit.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            gun.OnUnitEntersTurret();unit.SetPoseVehicle(true);
        }
        unit.RenderUnit(up);
        var pc=PlayerController.currentController;
        if(pc?.ControlledCharacter?.Pointer!=unit.Pointer)return;
        unit.SetCameraOnRightParent();
        if(VehicleGUI.instance!=null)VehicleGUI.SetVehicleGUIEnabled(slot,vehicle.name_id);
        pc.UpdateCameraPosVehicle();
    }
    private bool Step()
    {
        float previous=travel;
        travel=Mathf.MoveTowards(travel,opening?1:0,Time.deltaTime/.72f);
        if(travel!=previous)hatch.Place(Mathf.InverseLerp(0,.84f,travel));
        var unit=slot.unitSet;
        bool occupied=unit!=null && unit.IsAlive && unit.GetCurrentVehicleSeat()?.Pointer==slot.Pointer;
        if(travel!=previous || occupied)
        {
            float sine=Vector3.Dot(pitch.forward,bearing.up);
            outside.transform.localPosition=standing-Vector3.up*SeatDrop(travel,sine,gripLever,gripRise);
            if(travel!=previous)
            {
                float hold=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.63f,.98f,travel));
                Hand(leftGoal,left,-1,hold);Hand(rightGoal,right,1,hold);
            }
        }
        bool show=travel>=.28f;
        if(show!=exposed)Bind(show);
        if(show && occupied)pose.Apply(unit!);else pose.Release();
        if(exposed && (previous==1 || travel==1) && previous!=travel)
        {
            // Native reload and settled firing keep using the real weapon contacts.
            bool settled=travel==1;
            slot.lefthandIsIK=settled?left:leftGoal;
            slot.rightHandIK=settled?right:rightGoal;
        }
        if(travel==(opening?1:0))cameraOwner=null;
        return travel==0 && !opening;
    }

    internal static float SeatDrop(float travel,float sine,float lever,float rise)
    {
        float lift=M4CommanderMotion.Ease(.28f,1,travel);
        sine=Math.Clamp(sine,0,1);
        float drop=MountPosturePolicy.Drop(sine,lever,rise);
        return .66f*(1-lift)+drop*lift;
    }

    private void Hand(Transform target,Transform grip,int side,float hold)
    {
        var frame=outside.transform;
        var tucked=frame.TransformPoint(new Vector3(side*.17f,1.17f,-.035f));
        target.SetPositionAndRotation(Vector3.Lerp(tucked,grip.position,hold),
            Quaternion.Slerp(frame.rotation*Quaternion.Euler(0,0,side*22),grip.rotation,hold));
    }
    internal static void Tick()
    {
        for(int i=active.Count-1;i>=0;i--)
        {
            var h=active[i];
            try{if(h.Step())active.RemoveAt(i);}
            catch(Exception e){active.RemoveAt(i);Compatibility.Error("DShK hatch transition",h.vehicle.name_id,e);}
        }
    }
    internal static void Camera(PlayerController pc)
    {
        if(active.Count==0 || !PlayerController.fpsCamera || ResourcesManager.mainCamera==null)return;
        var h=For(pc.ControlledCharacter?.GetCurrentVehicleSeat());
        if(h==null || h.cameraOwner==null || h.cameraOwner.Pointer!=pc.ControlledCharacter?.Pointer)return;
        var cam=ResourcesManager.mainCamera.transform;
        // Save the untouched native result of this camera update. Its position and
        // rotation include the currently selected sight, parallax and free look.
        var nativePoint=cam.position;var nativeRotation=cam.rotation;
        float end=h.opening?1:0;
        float progress=Mathf.SmoothStep(0,1,Mathf.InverseLerp(h.cameraFrom,end,h.travel));
        var target=h.opening?h.gun.scopePosition:h.port.camPos;
        var pos=Vector3.Lerp(h.bearing.TransformPoint(h.cameraStart),target.position,progress);
        var rot=Quaternion.Slerp(h.bearing.rotation*h.rotationStart,target.rotation,progress);
        float handoff=h.exposed==h.opening?Mathf.SmoothStep(0,1,Mathf.InverseLerp(
            h.opening?Mathf.Max(h.cameraFrom,.28f):Mathf.Min(h.cameraFrom,.28f),end,h.travel)):0;
        cam.SetPositionAndRotation(Vector3.Lerp(pos,nativePoint,handoff),Quaternion.Slerp(rot,nativeRotation,handoff));
    }
}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Shoot))]
internal static class DshkHatchShot
{
    private static bool Prefix(TurretGun __instance)=>DshkCommanderHatch.CanFire(__instance);
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.RefillAllTurrets))]
internal static class DshkHatchSupply
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(Vehicle __instance,out DshkCommanderHatch? __state)=>
        __state=DshkCommanderHatch.BeginRefill(__instance);
    private static void Finalizer(DshkCommanderHatch? __state)=>__state?.EndRefill();
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class DshkHatchSpawn
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)=>DshkCommanderHatch.Register(__instance);
}

// Some native schemes swap entire materials in addition to the texture-property path.
[HarmonyPatch(typeof(CamouflageManager),nameof(CamouflageManager.ApplyCamoNow))]
internal static class DshkCamoMaterialChange
{
    private static void Postfix(CamouflageManager __instance){DshkCommanderHatch.Painted(__instance);RearDeckGun.Painted(__instance);StzAppliqueVisual.Painted(__instance);}
}

[HarmonyPatch(typeof(CamouflageManager),nameof(CamouflageManager.ApplyBurnCamo),typeof(Texture),typeof(Material))]
internal static class DshkBurnedHatch
{
    private static void Postfix(CamouflageManager __instance,Texture __0){DshkCommanderHatch.Painted(__instance,__0);RearDeckGun.Painted(__instance);StzAppliqueVisual.Painted(__instance,__0);}
}
