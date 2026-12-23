using ROInput;
using UnityEngine;

namespace ERRFO;

public sealed class GroundEngineControls : MonoBehaviour
{
    public GroundEngineControls(IntPtr pointer) : base(pointer) { }
    private bool wasDown;
    private void Update()
    {
        bool down = ShortcutKeys.Held(0x49);
        bool edge = down && !wasDown; wasDown = down;
        if (!Application.isFocused || PlayerGUI.IsChatOpen || Time.timeScale <= 0) return;
        try
        {
            var player = PlayerController.currentController?.ControlledCharacter;
            if (player is null || GroundMotion.Wheels(player.GetCurrentVehicle()) is not { } vehicle) return;
            GroundVehicleApi.PollDriverInput(vehicle,player);
            if(edge && ShortcutKeys.Ctrl && !ShortcutKeys.Alt)
                GroundVehicleApi.ToggleEngine(vehicle, player);
        }
        catch (Exception error) { Compatibility.Error("GroundEngine", "Ctrl+I", error); }
    }
    private void LateUpdate()
    {
        GroundDamageHud.Tick();
    }
}
