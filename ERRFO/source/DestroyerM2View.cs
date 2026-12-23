using HarmonyLib;
using UnityEngine;
namespace ERRFO;
// First-person horizontal transition only; native pitch and TPS orbit stay intact.
internal static class DestroyerM2View
{
    private static Soldier? unit;
    private static Vehicle? vehicle;
    private static IntPtr seat;
    private static float from,to,started,duration;
    internal static void Face(Soldier player,Seats slot,Vehicle v,Vector3 direction,float seconds)
    {
        if(!PlayerController.fpsCamera || PlayerController.currentController?.ControlledCharacter?.Pointer!=player.Pointer)
        {unit=null;vehicle=null;return;}
        var camera=ResourcesManager.mainCamera;if(camera==null)return;
        var hull=Vector3.ProjectOnPlane(v.transform.forward,Vector3.up);
        from=Vector3.SignedAngle(hull,Vector3.ProjectOnPlane(camera.transform.forward,Vector3.up),Vector3.up);
        to=Vector3.SignedAngle(hull,Vector3.ProjectOnPlane(direction,Vector3.up),Vector3.up);
        unit=player;vehicle=v;seat=slot.Pointer;started=Time.time;duration=Mathf.Max(seconds,.05f);
    }
    internal static void Apply(ref Quaternion result)
    {
        if(unit==null)return;
        if(!PlayerController.fpsCamera || vehicle==null || unit.GetCurrentVehicleSeat()?.Pointer!=seat ||
            PlayerController.currentController?.ControlledCharacter?.Pointer!=unit.Pointer)
        {unit=null;vehicle=null;return;}
        float t=Mathf.Clamp01((Time.time-started)/duration);
        float angle=Mathf.LerpAngle(from,to,M4CommanderMotion.Ease(0,.68f,t));
        var hull=Vector3.ProjectOnPlane(vehicle.transform.forward,Vector3.up);
        var target=Quaternion.AngleAxis(angle,Vector3.up)*hull;
        float delta=Vector3.SignedAngle(Vector3.ProjectOnPlane(result*Vector3.forward,Vector3.up),target,Vector3.up);
        result=Quaternion.AngleAxis(delta,Vector3.up)*result;
        if(PlayerController.camLookRotation!=null)PlayerController.camLookRotation.leftRight=angle;
        if(t>=1){unit=null;vehicle=null;}
    }
}
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.GetCameraRotationsVehicle))]
internal static class DestroyerM2ViewHandoff
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref Quaternion __result)=>DestroyerM2View.Apply(ref __result);
}
