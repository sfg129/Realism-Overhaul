using UnityEngine;

namespace ERRFO;

// Traverse limits relative to straight aft. No trigger inhibition within the arc.
internal readonly record struct AircraftDefensiveArc(int Side, int Down, int Up)
{
    internal bool Enabled => Side > 0;
    internal static bool NativeMotor(string plane, string node) =>
        plane == "G3M" && node == "G3M_MG_turret";

    internal static AircraftDefensiveArc For(string plane) => plane switch
    {
        "Bristol Beufighter" => new(50, 7, 55),
        "ME110" => new(36, 3, 67),
        "Douglas SBD Dauntless" => new(120, 5, 60),
        "IL-2 1942 Converted" or "IL-2 1943" or "IL-2 1943 NS37" => new(35, 12, 45),
        "Stuka" => new(27, 15, 30),
        "StukaG2" => new(70, 15, 80), // single ER gun, shared G-1 twin limits
        _ => default
    };

    internal static void Install(string aircraft, Vehicle vehicle, TurretGun gun)
    {
        var arc = For(aircraft);
        if (!arc.Enabled) return;
        if (aircraft is "Bristol Beufighter" or "ME110")
        {
            var root = gun.transform;
            var yaw = gun.yAxis?.transform;
            var pitch = gun.xAxis?.transform;
            if (yaw == null || pitch == null || root.parent != vehicle.transform ||
                yaw.parent != root || pitch.parent != yaw) return;

            // The yaw bases are pitched up 2.57 and 21.31 degrees. Subtracting
            // a constant pitch from the stops leaves a yaw-dependent error.
            // Level the native aim frame, keeping both pivots and the seat and
            // pedestal at their original neutral locations in the aircraft.
            var aft = new Quaternion(0f, 1f, 0f, 0f);
            var correction = Quaternion.Inverse(aft) * root.localRotation;
            PreserveChildren(root, yaw, correction);
            PreserveChildren(yaw, pitch, correction);
            root.localRotation = aft;
            if (aircraft == "Bristol Beufighter") AlignSight(gun, pitch);
        }
        gun.yAxisBond = arc.Side;
        gun.xAxisBondDown = arc.Down;
        gun.xAxisBond = arc.Up;
    }

    private static void PreserveChildren(Transform parent, Transform axis, Quaternion correction)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            child.localPosition = correction * child.localPosition;
            if (child != axis) child.localRotation = correction * child.localRotation;
        }
    }

    private static void AlignSight(TurretGun gun, Transform pitch)
    {
        var eye = gun.scopePosition;
        if (eye == null || eye.parent != pitch || eye.name != "aimPos" ||
            pitch.Find("browning_m1919/bren_mk1_vehicle_AA") == null) return;
        // Centre of both faces of the 38-vertex reticle in pitch-axis space.
        // Keep eye relief and the actual barrel. Do not compensate for drift
        // or bullet drop by rotating the model or changing the shot direction.
        eye.localPosition = new Vector3(-.0175365f, .2300342f, eye.localPosition.z);
    }
}
