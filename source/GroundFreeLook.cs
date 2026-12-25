using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// The native controller still runs its driving, firing, zoom and camera-position code.
// Ground sights hold a world bearing. Air gunners leave all orbit integration
// to the stock vehicle camera and suppress only the local weapon input.
internal static class GroundFreeLook
{
    private static PlayerController? controller;
    private static Vehicle? vehicle;
    private static Transform? frame;
    private static IntPtr seatId,actorId,seatedTurret,selectedTurret;
    private static int viewFrame=-1;
    private static int slot;
    private static bool inputScope,playerScope,reported,failed;
    private static Quaternion startView;
    private static bool airStation;
    private readonly record struct AimCommand(IntPtr Turret, Vector3 Direction, float Correction, int Frame);
    private static AimCommand recent,previous,heldSeat,heldSelected;
    private static float yaw,pitch,startYaw,startPitch,pitchAtStart;
    private static Quaternion View => frame!.rotation*Quaternion.AngleAxis(yaw,Vector3.up)
        *startView*Quaternion.AngleAxis(pitch,Vector3.right);

    internal static void Begin(PlayerController pc)
    {
        inputScope=false;
        playerScope=false;
        if(failed || pc==null || pc.Pointer!=PlayerController.currentController?.Pointer)return;
        try
        {
            var currentSeat=pc.ControlledCharacter?.GetCurrentVehicleSeat();
            var currentVehicle=pc.ControlledVehicle;
            int currentSlot=pc.selectedVehicleTurret;
            seatedTurret=currentSeat?.connectedTurret?.Pointer??IntPtr.Zero;
            selectedTurret=currentVehicle!=null&&currentSlot>=0&&currentSlot<currentVehicle.seats.Length
                ? currentVehicle.seats[currentSlot]?.connectedTurret?.Pointer??IntPtr.Zero : IntPtr.Zero;
            playerScope=true;
            var input=GamepadsAPI.GetGamepad();
            if(input==null || !input.GetButton(GameInput.LookAroundInVehicle,default) || !Application.isFocused
                || Time.timeScale<=0 || PlayerGUI.IsChatOpen || pc.lockRotationAndFiring)
            { EndView(pc);return; }
            var v=pc.ControlledVehicle;
            var wheels=GroundMotion.Wheels(v);
            var seat=pc.ControlledCharacter?.GetCurrentVehicleSeat();
            if(v==null || seat==null || seat.seatVehicle?.Pointer!=v.Pointer
                || ResourcesManager.mainCamera==null || PlayerController.camLookRotation==null)
            {EndView(pc);return;}
            var plane=NativeVehicleViews.As<VehiclePlane>(v);
            var gun=seat.connectedTurret?.TryCast<TurretGun>();
            bool airborne=plane!=null||NativeVehicleViews.Is<Glider>(v);
            if(airborne ? !MountPosturePolicy.AirFreeLook(seat.isDriver,gun!=null,plane?.GetPilotTurret()?.Pointer==gun?.Pointer)
                : !MountPosturePolicy.FreeLook(wheels!=null,
                    ((MovableVehicle?)wheels ?? v as MovableVehicle ?? v.TryCast<MovableVehicle>())!=null,gun!=null))
            {EndView(pc);return;}
            int selected=pc.selectedVehicleTurret;
            if(controller?.Pointer!=pc.Pointer || actorId!=pc.ControlledCharacter?.Pointer || vehicle?.Pointer!=v.Pointer || seatId!=seat.Pointer || slot!=selected)
            {
                EndView(pc);
                controller=pc; actorId=pc.ControlledCharacter!.Pointer;vehicle=v; frame=v.transform; seatId=seat.Pointer;slot=selected;
                airStation=airborne;
                if(airStation)
                {
                    // Cancel pending slew, without replaying a world-space aim ray.
                    var current=gun!.currentRotation;var target=gun.targetRotation;
                    if(current!=null&&target!=null&&target.Pointer!=current.Pointer)
                    {target.leftRight=current.leftRight;target.upDown=current.upDown;}
                }
                else BeginGround();
            }
            inputScope=true;viewFrame=Time.frameCount;
            if(airStation)return;
            var delta=pc.GetRotationInput(v);
            yaw=Mathf.DeltaAngle(0,yaw+delta.y);
            pitch=Mathf.Clamp(pitch+delta.x,-85-pitchAtStart,85-pitchAtStart);
        }
        catch(Exception e){Disable(e);}
    }
    private static void BeginGround()
    {
        var camera=ResourcesManager.mainCamera.transform;
        heldSeat=LastCommand(seatedTurret);
        heldSelected=LastCommand(selectedTurret);
        startView=Quaternion.Inverse(frame!.rotation)*camera.rotation;
        pitchAtStart=-Mathf.Asin(Mathf.Clamp((startView*Vector3.forward).y,-1,1))*Mathf.Rad2Deg;
        var saved=PlayerController.camLookRotation;
        startYaw=saved.leftRight;startPitch=saved.upDown;yaw=pitch=0;
        if(!reported){reported=true;}
    }
    internal static bool HoldAir(Turret gun)=>airStation&&inputScope&&gun.Pointer==seatedTurret;
    internal static bool AirView(PlayerController pc)=>airStation&&Viewing(pc);
    internal static void EndInput(){inputScope=false;playerScope=false;}
    private static AimCommand LastCommand(IntPtr turret)
    {
        var command=recent.Turret==turret?recent:previous.Turret==turret?previous:default;
        return turret!=IntPtr.Zero&&Time.frameCount-command.Frame<=2?command:default;
    }
    private static bool Aiming(Turret t)=>inputScope && (t.Pointer==seatedTurret || (!airStation && t.Pointer==selectedTurret));
    internal static void Aim(Turret t,ref Vector3 direction,ref float correction)
    {
        if(!playerScope||(t.Pointer!=seatedTurret&&t.Pointer!=selectedTurret))return;
        if(!Aiming(t))
        {
            // Record the actual native aim after third-person parallax/zeroing.
            // Two value slots cover the seated optic and selected weapon, without
            // accumulating per-vehicle caches or recording unrelated AI calls.
            if(recent.Turret!=t.Pointer)previous=recent;
            recent=new(t.Pointer,direction,correction,Time.frameCount);
            return;
        }
        ref var held=ref (t.Pointer==selectedTurret?ref heldSelected:ref heldSeat);
        // First-use fallback accepts the native command, never camera.forward.
        if(held.Turret!=t.Pointer)held=new(t.Pointer,direction,correction,Time.frameCount);
        direction=held.Direction;
        correction=held.Correction;
    }
    internal static void Manual(Turret t,ref float horizontal,ref float vertical)
    {
        // Indirect-fire controls use deltas rather than a direction. Stop adding
        // camera deltas but let the motor finish reaching its existing target.
        if(Aiming(t))horizontal=vertical=0;
    }
    private static bool SameStation(PlayerController pc)
    {
        var actor=pc.ControlledCharacter;var seat=actor?.GetCurrentVehicleSeat();
        return controller?.Pointer==pc.Pointer&&frame!=null&&vehicle!=null
            &&actor?.Pointer==actorId&&seat?.Pointer==seatId&&seat?.seatVehicle?.Pointer==vehicle.Pointer
            &&pc.ControlledVehicle?.Pointer==vehicle.Pointer&&pc.selectedVehicleTurret==slot;
    }
    internal static bool Viewing(PlayerController pc)=>viewFrame==Time.frameCount&&SameStation(pc);
    internal static void ActorTransition(Soldier actor)
    {
        if(actor.Pointer!=actorId)return;
        // Never hand a vehicle-relative view to a new seat or an on-foot actor.
        controller=null;vehicle=null;frame=null;seatId=actorId=IntPtr.Zero;viewFrame=-1;
        airStation=inputScope=playerScope=false;recent=previous=heldSeat=heldSelected=default;
    }
    internal static void Rotate(PlayerController pc,ref Quaternion rotation)
    { if(!airStation&&Viewing(pc))rotation=View; }
    internal static void FinishCamera(PlayerController pc)
    {
        if(!airStation&&Viewing(pc) && ResourcesManager.mainCamera!=null)
            ResourcesManager.mainCamera.transform.rotation=View;
    }
    private static void EndView(PlayerController pc)
    {
        if(controller==null)return;
        // Hand the accumulated angles and the rendered view back together. Native
        // turret input raycasts through this camera on the very same release frame.
        bool same=SameStation(pc);
        bool air=airStation;airStation=false;
        controller=null;vehicle=null;seatId=actorId=IntPtr.Zero;inputScope=false;viewFrame=-1;
        if(same&&air)
        {
            // Rejoin the gun once, using its current pose, including any change
            // of heading while looking away. Never transfer the orbit to the gun.
            var gun=pc.ControlledCharacter?.GetCurrentVehicleSeat()?.connectedTurret;
            var sight=gun?.xAxis?.transform;
            var angles=PlayerController.camLookRotation;
            if(sight!=null&&angles!=null)
            {
                var dir=sight.forward;
                angles.leftRight=Vector3.SignedAngle(Vector3.ProjectOnPlane(frame!.forward,Vector3.up),
                    Vector3.ProjectOnPlane(dir,Vector3.up),Vector3.up);
                angles.upDown=-Mathf.Asin(Mathf.Clamp(dir.y,-1,1))*Mathf.Rad2Deg;
                var camera=ResourcesManager.mainCamera;
                if(camera!=null)camera.transform.rotation=sight.rotation;
            }
        }
        else if(same)
        {
            var angles=PlayerController.camLookRotation;
            if(angles!=null){angles.leftRight=startYaw+yaw;angles.upDown=startPitch+pitch;}
            var camera=ResourcesManager.mainCamera;
            if(camera!=null)camera.transform.rotation=View;
        }
        frame=null;
    }
    private static void Disable(Exception e)
    {
        failed=true;airStation=inputScope=playerScope=false;controller=null;frame=null;vehicle=null;seatId=actorId=IntPtr.Zero;viewFrame=-1;
        Plugin.Logger.LogWarning("GROUND FREE LOOK disabled: "+e);
    }
}
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.Update))]
internal static class GroundLookInput
{
    private static void Prefix(PlayerController __instance)=>GroundFreeLook.Begin(__instance);
    private static void Finalizer()=>GroundFreeLook.EndInput();
}
[HarmonyPatch(typeof(Turret),nameof(Turret.RotateToward))]
internal static class GroundLookAim
{
    private static bool Prefix(Turret __instance,ref Vector3 __0,ref float __1)
    {
        if(GroundFreeLook.HoldAir(__instance)||M4RoofGun.HoldingBearing(__instance)||RearDeckAim.HoldingBearing(__instance))return false;
        GroundFreeLook.Aim(__instance,ref __0,ref __1);
        RebuiltBallistics.AirElevation(__instance,ref __1);
        return true;
    }
}
[HarmonyPatch(typeof(Turret),nameof(Turret.ManualRotate))]
internal static class GroundLookTraverse
{
    private static bool Prefix(Turret __instance,ref float __0,ref float __1)
    {
        if(GroundFreeLook.HoldAir(__instance)||M4RoofGun.HoldingBearing(__instance)||RearDeckAim.HoldingBearing(__instance))return false;
        GroundFreeLook.Manual(__instance,ref __0,ref __1);
        return true;
    }
}
[HarmonyPatch(typeof(TurretCommander),nameof(TurretCommander.RotateToward))]
internal static class GroundLookCommander
{private static void Prefix(TurretCommander __instance,ref Vector3 __0,ref float __1)=>GroundFreeLook.Aim(__instance,ref __0,ref __1);}
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.GetCameraRotationsVehicle))]
internal static class GroundLookOrbit
{
    private static void Postfix(PlayerController __instance,ref Quaternion __result)=>GroundFreeLook.Rotate(__instance,ref __result);
}
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.UpdateCameraPosVehicle))]
internal static class GroundLookOptics
{
    // Keep the gunner seat and its native forward direction. Borrow only
    // the pilot's orbit limit while the native camera is being positioned.
    // This also keeps ADS from pinning either the rotation or the camera origin.
    private static void Prefix(PlayerController __instance,out (Seats? seat,float limit,bool aiming) __state)
    {
        __state=default;
        if(!GroundFreeLook.AirView(__instance))return;
        var seat=__instance.ControlledCharacter?.GetCurrentVehicleSeat();
        var pilot=__instance.ControlledVehicle?.seats[0];
        if(seat==null||pilot==null||!pilot.isDriver)return;
        __state=(seat,seat.maxLookY,__instance.IsAiming);
        if(__state.aiming)__instance.IsAiming=false;
        seat.maxLookY=pilot.maxLookY;
    }
    private static void Finalizer(PlayerController __instance,(Seats? seat,float limit,bool aiming) __state)
    {
        if(__state.aiming)__instance.IsAiming=true;
        if(__state.seat!=null)__state.seat.maxLookY=__state.limit;
    }
    private static void Postfix(PlayerController __instance)=>GroundFreeLook.FinishCamera(__instance);
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetOnVehicle))]
internal static class GroundLookSeatTransition
{private static void Prefix(Soldier __instance)=>GroundFreeLook.ActorTransition(__instance);}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.OnVehicleLeft))]
internal static class GroundLookVehicleExit
{private static void Prefix(Soldier __instance)=>GroundFreeLook.ActorTransition(__instance);}
