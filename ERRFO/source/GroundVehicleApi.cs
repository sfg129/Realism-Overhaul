using UnityEngine;

namespace ERRFO;


// Production engine controls and mapped driving input.
public static class GroundVehicleApi
{
    
    
    public static string ToggleEngine(VehicleWithWheels vehicle, Soldier driver)
    {
        var state = GroundMotion.Find(vehicle);
        if (state == null) return "此车未接入引擎开关";
        if(!driver.IsAlive||driver.GetCurrentVehicle()?.Pointer!=vehicle.Pointer)return "无车辆控制权限";
        if(!GroundDriver.CanControl(state,driver))return "未启用超控或无驾驶员";
        state.Observe();
        bool stop=vehicle.engineStarted||vehicle.engineStarting;
        if(stop){state.Engine.CancelRestart();state.Engine.Requested=false;state.Stop();}
        else
        {
            if(state.Engine.ForcedOff||vehicle.vehicleDisabled)return "引擎无法启动";
            state.Engine.Requested=true;vehicle.StartEngine();
        }
        string text=stop?"引擎关闭":"引擎启动";
return text;
    }
    
    
    // Use the same virtual axes as native PlayerController.Update, including
    // keyboard bindings, Steam Input and the game's configured stick deadzone.
    // Polling is needed when damaged running gear prevents native Move calls.
    public static void PollDriverInput(VehicleWithWheels vehicle,Soldier driver)
    {
        if(!Application.isFocused||PlayerGUI.IsChatOpen||Time.timeScale<=0)return;
        var gamepad=GamepadsAPI.GetGamepad();
        if(gamepad==null)return;
        DriverInput(vehicle,driver,new Vector2((float)gamepad.GetAxis(ControllerAxis.LeftStickX),
            (float)gamepad.GetAxis(ControllerAxis.LeftStickY)));
    }
    public static void DriverInput(VehicleWithWheels vehicle,Soldier driver,Vector2 input)
    {
        var state=GroundMotion.Find(vehicle);
        if(state==null||!driver.IsAlive||driver.GetCurrentVehicle()?.Pointer!=vehicle.Pointer)return;
        if(!GroundDriver.CanControl(state,driver))return;
        GroundDriver.Observe(state);
        input=GroundDriver.PolledInput(input,state.Tank,SavableData.Settings?.controls?.backTrackSteeringInverted??true);
        state.LastPlayerCommand=Time.time;state.LastPolledInput=Time.time;state.PlayerInput=input;
        state.LastDriverInput=input;
        if(Math.Abs(input.x)<.01f&&Math.Abs(input.y)<.01f)return;
        state.Observe();
        if((short)vehicle.engineLife<=0||(short)vehicle.fueltankLife<=0||(short)vehicle.life_total<=0)return;
        state.Engine.Requested=true;
        if(!vehicle.engineStarted&&!vehicle.engineStarting)vehicle.StartEngine();
    }
}
