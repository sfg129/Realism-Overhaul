using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Pitch must remain free to recover from an unreachable elevation.
internal static class RearDeckAim
{
    internal static bool HoldingBearing(Turret gun)
    {
        var s=RearDeckGun.For(gun);
        return s!=null && s.PoseSeat.unitSet!=null && s.Ducked;
    }
    internal static void HoldAtCurrent(Turret gun)
    {
        if(gun.targetRotation==null||gun.currentRotation==null)return;
        gun.targetRotation.leftRight=gun.currentRotation.leftRight;
        gun.targetRotation.upDown=gun.currentRotation.upDown;
    }
    internal static void Validate(Turret gun)
    {
        var station=RearDeckGun.For(gun);
        if(station==null||station.PoseSeat.unitSet==null||gun.targetRotation==null||gun.currentRotation==null)return;
        if(station.Transferring){station.HandoffTarget();return;}
        if(station.Ducked){HoldAtCurrent(gun);return;}
        if(station.Commander?.Bound==true){station.Commander.ClampAim();return;}
        if(station.Hatch?.Bound==true)
        {
            float yaw=gun.currentRotation.leftRight;
            var aim=station.Hatch.LimitStuartAim(gun.targetRotation.leftRight,gun.targetRotation.upDown);
            gun.targetRotation.leftRight=yaw+Mathf.DeltaAngle(yaw,aim.Yaw);
            gun.targetRotation.upDown=aim.Pitch;
            return;
        }
        // External operators retain -6/+60; internal roles already returned
        // through their separate -10/+85 reachable envelope above.
        if(RearDeckGeometry.Destroyer(station.Layout))gun.targetRotation.upDown=Mathf.Clamp(gun.targetRotation.upDown,-RearDeckGeometry.ExternalElevation,RearDeckGeometry.DestroyerDepression);
        float current=gun.currentRotation.leftRight;
        if(station.LimitYaw(gun.targetRotation.leftRight,out float limited))
        {
            station.AimRequest(gun.targetRotation.leftRight,limited);
            gun.targetRotation.leftRight=current+Mathf.DeltaAngle(current,limited);
        }
        else gun.targetRotation.leftRight=current;
        if(station.Stuart)
        {
            float desired=gun.targetRotation.leftRight;
            float pitch=station.LimitStuartPitch(desired,Mathf.Clamp(gun.targetRotation.upDown,-60,60));
            if(station.Hatch?.StuartLidOpen==true&&!station.StuartBoxClear(desired,pitch))
            {
                desired=current;
                if(!station.StuartBoxClear(desired,pitch))pitch=gun.currentRotation.upDown;
                gun.targetRotation.leftRight=desired;
            }
            gun.targetRotation.upDown=pitch;
        }
    }
    internal static void ConstrainRecoil(TurretGun gun)
    {
        var station=RearDeckGun.For(gun);
        if(station==null||gun.currentRotation==null||gun.targetRotation==null)return;
        // Native recoil displaces BOTH angles, but clamps only targetRotation.
        // Constrain only the shot's displacement; native slew/camera stay native.
        if(station.Commander?.Bound==true)
        {
            station.Commander.ConstrainRecoil();
            return;
        }
        if(station.Hatch?.Bound==true)
        {
            var currentAim=station.Hatch.LimitStuartAim(gun.currentRotation.leftRight,gun.currentRotation.upDown);
            var targetAim=station.Hatch.LimitStuartAim(gun.targetRotation.leftRight,gun.targetRotation.upDown);
            gun.currentRotation.leftRight+=Mathf.DeltaAngle(gun.currentRotation.leftRight,currentAim.Yaw);
            gun.currentRotation.upDown=currentAim.Pitch;
            gun.targetRotation.leftRight=gun.currentRotation.leftRight+Mathf.DeltaAngle(gun.currentRotation.leftRight,targetAim.Yaw);
            gun.targetRotation.upDown=targetAim.Pitch;
            return;
        }
        gun.currentRotation.upDown=Mathf.Clamp(gun.currentRotation.upDown,-gun.xAxisBond,gun.xAxisBondDown);
        gun.targetRotation.upDown=Mathf.Clamp(gun.targetRotation.upDown,-gun.xAxisBond,gun.xAxisBondDown);
        // Avoid snapping an elevated gun sideways when recoil lowers the grips.
        if(station.LimitRecoilYaw(gun.currentRotation.leftRight,out var current))gun.currentRotation.leftRight=current;
        if(station.LimitRecoilYaw(gun.targetRotation.leftRight,out var target))
            gun.targetRotation.leftRight=gun.currentRotation.leftRight+Mathf.DeltaAngle(gun.currentRotation.leftRight,target);
    }
}

[HarmonyPatch(typeof(Turret),nameof(Turret.ApplyRotation))]
internal static class RearDeckAimBoundary
{
    private static void Prefix(Turret __instance)=>RearDeckAim.Validate(__instance);
}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.GiveRecoilMisalignAxis))]
internal static class RearDeckRecoilBoundary
{
    private static void Postfix(TurretGun __instance)=>RearDeckAim.ConstrainRecoil(__instance);
}
