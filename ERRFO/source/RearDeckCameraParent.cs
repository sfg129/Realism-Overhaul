using HarmonyLib;

namespace ERRFO;

// Native vehicle camera positioning writes a WORLD pose. The default FPS/ADS
// parent is the soldier's moving camera node; its later pose/seat movement can
// move the already-positioned camera a second time. This external station walks
// independently of its turret, unlike the donor's rigidly mounted seat.
// Keep native LookPosition/scopePosition and camera rotation code untouched;
// only select the existing unparented-camera path. Native seat changes restore
// the regular parent automatically when leaving this station.
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.LockCameraToSoldier))]
internal static class RearDeckCameraParent
{
    private static void Postfix(Seats __0,ref bool __result)
    {
        if(__result && (RearDeckGun.For(__0)!=null || TankDestroyerM2.For(__0)?.Owns(__0)==true))__result=false;
    }
}
