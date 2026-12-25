namespace ERRFO;

internal static class MountPosturePolicy
{
    // Small firing-height adjustment, independent of deliberate cover crouching.
    // Keep below the M4 cupola operator's travel instead of using a full deep squat.
    internal const float MaxFiringDrop = .15f;
    internal const float LvtFiringDrop = .47f;
    // The animated deck controller owns the pelvis absolutely. Ease into
    // additional travel only above 10 degrees, without changing level aim.
    internal static float LandingHip(float gripHeight,float pitch)
    {
        float t=Math.Clamp((-pitch-10f)/45f,0,1);
        float drop=MaxFiringDrop+(LvtFiringDrop-MaxFiringDrop)*t*t*(3-2*t);
        return Math.Clamp(gripHeight-.43f,.97f-drop,.97f);
    }
    internal static float Drop(float sine, float lever, float rise,bool landing=false)
    {
        sine = Math.Clamp(sine, 0, 1);
        float t = Math.Clamp((sine - .173648f) / (.642788f - .173648f), 0, 1);
        float blend = t * t * (3 - 2 * t);
        return Math.Clamp((lever * sine + rise * (1 - MathF.Sqrt(1 - sine * sine))) * .82f,
            0, landing?LvtFiringDrop:MaxFiringDrop) * blend;
    }
    internal static bool Standing(string? animation) => animation is
        "OnVehicleSeat_MG_1" or "OnVehicleSeat_M2_Browning" or "OnVehicleSeat_M2_Browning_Priest_NoLean";
    internal static bool FreeLook(bool wheeled, bool movable, bool gun) => wheeled || (!movable && gun);
    internal static bool AirFreeLook(bool driver,bool hasGun,bool pilotMount)=>hasGun && !driver && !pilotMount;
}
