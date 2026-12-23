using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Use the native viewport calculation for both normal and magnified viewing.
// A separate empty anchor avoids moving a mesh, rotating a gun, or changing FOV.
internal static class CommanderOpticOrigin
{
    private static Seats? lastSeat;
    private static bool eligible,failed,german;
    private static string vehicleName="";
    private static TurretCommander? lastTurret;
    private static Transform? anchor,original;

    internal static void Update(PlayerController pc)
    {
        if(failed||!PlayerController.fpsCamera)return;
        try
        {
            var seat=pc.ControlledCharacter?.GetCurrentVehicleSeat();
            if(seat?.Pointer!=lastSeat?.Pointer)
            {
                Restore();lastSeat=seat;eligible=false;german=false;
                var v=seat?.seatVehicle;
                if(v!=null)
                {
                    var name=GroundWeaponPolicy.Normalize(v.gameObject.name);
                    vehicleName=name;german=GermanCommanderView.Matches(name);
                    eligible=german||name.Contains("SHERMAN")||name.StartsWith("IS2")||name.StartsWith("ISU");
                }
            }
            if(!eligible||seat?.visionPort?.camPos==null)return;
            var commander=seat.connectedTurret?.TryCast<TurretCommander>();
            if(commander==null){Restore();return;}
            if(lastTurret?.Pointer!=commander.Pointer||anchor==null)
            {
                Restore();
                if(commander.scopePosition==null)return;
                if(german)GermanCommanderView.Align(seat.seatVehicle,seat,vehicleName);
                original=commander.scopePosition;lastTurret=commander;
                anchor=new GameObject("ERRFO commander optic origin").transform;
                anchor.SetParent(commander.transform,false);
                anchor.rotation=original.rotation;
                commander.scopePosition=anchor;
            }
            var look=PlayerController.camLookRotation;
            if(look==null)return;
            var frame=seat.seatVehicle.transform;
            float heading=Vector3.SignedAngle(frame.forward,seat.GetFPSForwardLook(),frame.up);
            float relative=Mathf.DeltaAngle(heading,look.leftRight);
            anchor.position=seat.visionPort.GetCamPosition(relative,seat.maxLookY);
            anchor.rotation=original!.rotation;
        }
        catch(Exception e)
        {
            failed=true;Restore();Compatibility.Error("Commander optics","shared view origin",e);
        }
    }
    private static void Restore()
    {
        if(lastTurret!=null&&original!=null&&lastTurret.scopePosition==anchor)lastTurret.scopePosition=original;
        if(anchor!=null)UnityEngine.Object.Destroy(anchor.gameObject);
        lastTurret=null;anchor=null;original=null;
    }
}

[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.GetCameraRotationsVehicle))]
internal static class CommanderOpticAlignment
{
    private static void Postfix(PlayerController __instance)=>CommanderOpticOrigin.Update(__instance);
}
