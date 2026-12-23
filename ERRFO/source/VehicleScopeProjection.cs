using HarmonyLib;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(PlayerController), nameof(PlayerController.UpdateCameraPosVehicle))]
internal static class VehicleScopeProjection
{
    private static bool failed;

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(PlayerController __instance, bool __runOriginal)
    {
        if (failed || !__runOriginal || !__instance.IsAiming ||
            __instance.Pointer != PlayerController.currentController?.Pointer)
            return;

        try
        {
            var scope = ScopeGUI.instance;
            if (scope == null || scope.scopeRoot == null || !scope.scopeRoot.activeInHierarchy ||
                GroundFreeLook.Viewing(__instance) || PlayerController.InRespawnCameraTransition())
                return;

            var vehicle = __instance.ControlledVehicle;
            if (vehicle == null)
                return;

            var seat = __instance.ControlledCharacter?.GetCurrentVehicleSeat();
            if (seat == null || seat.seatVehicle?.Pointer != vehicle.Pointer || !seat.CanAim())
                return;

            var turret = vehicle.GetTurret(__instance.selectedVehicleTurret);
            if (turret == null || turret.IsUpIndirectFire() || ResourcesManager.mainCamera == null)
                return;

            // Native code updates the overlay before it writes this frame's camera pose.
            // Reuse its projection and zeroing calculation with the final camera.
            var offset = turret.GetGUICameraOffsetParallax(out float zeroing);
            if (!float.IsFinite(offset.x) || !float.IsFinite(offset.y) || !float.IsFinite(zeroing))
                return;
            ScopeGUI.SetScopePosition(offset, zeroing);
        }
        catch (Exception error)
        {
            failed = true;
            Compatibility.Error(nameof(VehicleScopeProjection), "direct-fire sight", error);
        }
    }
}
