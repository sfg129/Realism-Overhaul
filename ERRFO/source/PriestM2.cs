using HarmonyLib;

namespace ERRFO;

// The stock Priest now provides the gun, ring and operator animation.
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class PriestM2
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(Vehicle __instance)
    {
        if (__instance == null || !__instance.gameObject.scene.IsValid()
            || GroundWeaponPolicy.Normalize(__instance.gameObject.name) != "M7PRIEST") return;
        try
        {
            if(GroundModelCompatibility.LegacyPriest(__instance))
            {
                Compatibility.Report("PriestM2", "M7 Priest", "NATIVE_RETAINED",
                    "audited legacy Priest model; original .30 gun/ring/operator retained; modern M2 station not substituted");
                return;
            }
            var gun = __instance.transform.Find("TopMG")?.GetComponent<TurretGun>();
            if (gun == null || gun.weapons?.Length != 1
                || gun.weapons[0]?.data?.name != "TWD_Browning50Cal"
                || __instance.seats == null || !__instance.seats.Any(seat => seat?.connectedTurret?.Pointer == gun.Pointer))
                throw new InvalidDataException("Priest stock M2 station unavailable");
            gun.xAxisBond = 70;
            gun.xAxisBondDown = 5;
            gun.isAA = true;
            Compatibility.Report("PriestM2", "M7 Priest", "APPLIED",
                "stock M2/ring/operator; elevation -5/+70; roof HMG targeting/accuracy; additive high-angle crouch");
        }
        catch (Exception error) { Compatibility.Error("PriestM2", "stock station setup", error); }
    }
}
