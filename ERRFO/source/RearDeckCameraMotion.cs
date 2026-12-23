using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Native UpdateCameraPosVehicle lerps the previous WORLD camera position to
// LookPosition / scopePosition at 25*dt. External stations intentionally use
// an unparented camera: without transporting that previous position, hull
// motion becomes permanent optical lag (about speed/25 metres).
// Transport only the old sample into today's moving frame. The native method
// still controls position blending, rotation, recoil, FOV and ADS transitions.
internal static class RearDeckCameraMotion
{
    private static Transform? hull,optic,camera;
    private static IntPtr seatId,actorId;
    private static Vector3 previousWorld,hullLocal,opticLocal;
    private static float sampledAt;
    private static bool sampled,aimed,failed;

    internal static bool Begin(PlayerController pc)
    {
        if(failed)return false;
        try
        {
            var unit=pc.ControlledCharacter;
            var seat=unit?.GetCurrentVehicleSeat();
            var mount=RearDeckGun.For(seat?.connectedTurret);
            var cam=ResourcesManager.mainCamera;
            if(pc.Pointer!=PlayerController.currentController?.Pointer || !PlayerController.fpsCamera
                ||unit==null||!unit.IsAlive||seat==null||mount==null||!mount.Intact
                ||cam==null||pc.lockRotationAndFiring||PlayerController.InRespawnCameraTransition()
                ||mount.Transferring||mount.PoseSeat.Pointer!=seat.Pointer)
            {Reset();return false;}
            var nextHull=mount.Vehicle.transform;
            var nextOptic=pc.IsAiming&&seat.CanAim()&&!GroundFreeLook.Viewing(pc)?mount.Gun.scopePosition:null;
            bool same=sampled&&seatId==seat.Pointer&&actorId==unit.Pointer
                &&hull!=null&&hull.Pointer==nextHull.Pointer&&camera!=null&&camera.Pointer==cam.transform.Pointer
                &&Time.unscaledTime-sampledAt<.25f;
            if(same&&!cam.transform.IsChildOf(nextHull))
            {
                // A parent selected by native code/another mod may already
                // carry the camera with the hull. Never apply that motion twice.
                // On ADS entry/exit, transport with the hull only. The change
                // from the actor's eye to the sight must remain a native blend.
                bool sameOptic=aimed&&nextOptic!=null&&optic!=null&&optic.Pointer==nextOptic.Pointer;
                var transported=sameOptic?nextOptic!.TransformPoint(opticLocal):nextHull.TransformPoint(hullLocal);
                var shift=transported-previousWorld;
                // Seat teleports / respawns should use native transition code.
                if(shift.sqrMagnitude<16f)cam.transform.position+=shift;
            }
            hull=nextHull;optic=nextOptic;camera=cam.transform;seatId=seat.Pointer;actorId=unit.Pointer;
            aimed=nextOptic!=null;
            return true;
        }
        catch(Exception e){Fail(e);return false;}
    }
    internal static void End(bool active)
    {
        if(!active||failed)return;
        try
        {
            if(camera==null||hull==null){Reset();return;}
            previousWorld=camera.position;hullLocal=hull.InverseTransformPoint(previousWorld);
            if(optic!=null)opticLocal=optic.InverseTransformPoint(previousWorld);
            sampledAt=Time.unscaledTime;sampled=true;
        }
        catch(Exception e){Fail(e);}
    }
    private static void Reset(){sampled=false;hull=optic=camera=null;seatId=actorId=IntPtr.Zero;}
    private static void Fail(Exception e){Reset();failed=true;Compatibility.Error("RearDeckCameraMotion","moving camera reference",e);}
}

[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.UpdateCameraPosVehicle))]
internal static class RearDeckCameraMotionPatch
{
    [HarmonyPriority(Priority.Last)]private static void Prefix(PlayerController __instance,out bool __state)=>__state=RearDeckCameraMotion.Begin(__instance);
    [HarmonyPriority(Priority.Last)]private static void Postfix(bool __state)=>RearDeckCameraMotion.End(__state);
}
