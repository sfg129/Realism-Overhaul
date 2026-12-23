using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// The front plate and its native armor collider share this transform. Keep the
// stock protected (moving) pose and stop only its automatic folding component.
[HarmonyPatch(typeof(GMC_steps), nameof(GMC_steps.FixedUpdate))]
internal static class GmcDriverShield
{
    internal static bool Matches(string vehicle, string part) =>
        GroundWeaponPolicy.Normalize(vehicle) == "M3HALFTRACK75CMGMC"
        && part == "armour (flip front).001";

    private static bool Prefix(GMC_steps __instance)
    {
        try
        {
            var vehicle = __instance.connectedVehicle;
            if (vehicle == null) return true;
            string name = string.IsNullOrEmpty(vehicle.name_id) ? vehicle.gameObject.name : vehicle.name_id;
            if (!Matches(name, __instance.gameObject.name)) return true;
            Vector3 pose = __instance.movingRotation;
            if (!float.IsFinite(pose.x) || !float.IsFinite(pose.y) || !float.IsFinite(pose.z))
            {
                Compatibility.Report("GmcDriverShield", name, "CHANGED_BLOCKED", "invalid protected plate rotation; native behavior retained");
                return true;
            }
            __instance.StopAllCoroutines();
            __instance.transform.localEulerAngles = pose;
            __instance.stoppedRotation = pose;
            __instance.isStopped = false;
            __instance.enabled = false;
            Compatibility.Report("GmcDriverShield", name, "APPLIED", "front armor model and collider retained in native moving pose; automatic folding component disabled");
            return false;
        }
        catch (Exception e)
        {
            Compatibility.Error("GmcDriverShield", "front-plate", e);
            return true;
        }
    }
}
