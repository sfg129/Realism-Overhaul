using HarmonyLib;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ERRFO;

// A short-lived pivot command, never a general exemption from the damaged-AI stop.
internal static class GroundDamagedAim
{
    private static bool failed,checkedHook;
    internal static bool Command(GroundMotion.State s,out Vector2 input)
    {
        input=Vector2.zero;
        if(failed||!s.DamagedAimRotating||Time.time>s.DamagedAimUntil||!s.SingleBrokenTrack
            ||GroundMotion.PlayerDriving(s)||!GroundDriver.HasLiveControl(s))return false;
        input=new Vector2(s.DamagedAimSteer,0);return true;
    }
    internal static bool BeforeDrive(AIVehicle ai,GroundMotion.State? s)
    {
        Update(ai,s);
        // Stop native pathfinding from replacing a pivot with travel, including
        // when the target is aligned, absent or forbidden.
        return s==null||!s.SingleBrokenTrack||GroundMotion.PlayerDriving(s)
            ||GroundCombatAI.Kind(s.Vehicle)!="tracked";
    }
    internal static void Update(AIVehicle ai)
    {
        if(failed||!GroundCombatAI.Ready)return;
        try{Update(ai,GroundMotion.FindVehicle(ai.veh));}
        catch(Exception e){failed=true;Compatibility.Error("GroundDamagedAim","disabled;damaged AI parking retained",e);}
    }
    private static void Update(AIVehicle ai,GroundMotion.State? state)
    {
        if(failed||!GroundCombatAI.Ready)return;
        try
        {
            if(!checkedHook)
            {
                checkedHook=true;
                if(!Compatibility.HasHook(nameof(GroundDamagedAimUpdatePatch)))throw new MissingMethodException(nameof(GroundDamagedAimUpdatePatch));
                Compatibility.Report("GroundDamagedAim","runtime","APPLIED","single broken track;armored target or narrow hull gun;near/far pivot only");
            }
            // Healthy, wheeled and unsupported actors do not need crew/target reads.
            // Keep the second callback for damaged tanks: native Update may change
            // targets or overwrite the pivot command after its driving callback.
            if(state==null||!state.Tank||!state.SingleBrokenTrack)
            {if(state!=null){state.DamagedAimRotating=false;state.DamagedAimUntil=float.NegativeInfinity;}return;}
            using var queries=GroundDriver.Query(state);
            UpdateCore(ai,state);
        }
        catch(Exception e){failed=true;Compatibility.Error("GroundDamagedAim","disabled;damaged AI parking retained",e);}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void UpdateCore(AIVehicle ai,GroundMotion.State s)
    {
        bool wasRotating=s.DamagedAimRotating;
        s.DamagedAimRotating=false;s.DamagedAimUntil=float.NegativeInfinity;
        if(GroundCombatAI.Kind(s.Vehicle)!="tracked"||GroundMotion.PlayerDriving(s))return;
        var v=s.Vehicle;
        // Never spoof mobility health: native repair/abandonment decisions still run.
        if(!v.IsLocalAIDriving()||!v.OwnDriverOrVehicle())return;
        v.movingDir=Vector2.zero;v.curTorque=0;
        if(!GroundDriver.HasLiveControl(s)
            ||v.life<=0||v.engineLife<=0||v.fueltankLife<=0
            ||!s.Engine.Requested||s.Engine.ForcedOff||v.vehicleDisabled
            ||ai.AI==null||ai.AI.TryCast<VAI_Scripted>()!=null||ai.hasRadioRequest)return;
        var gun=v.GetMainTurret(false);
        var pilot=gun?.autoPilot;
        var target=pilot?.CurrentVisibleTarget;
        // targetInWeaponRange also tests the gun traverse arc. Requiring it
        // here would prevent a hull gun from turning toward an off-axis target.
        if(gun==null||target==null||target.Pointer==v.Pointer)return;
        var enemy=target.TryCast<Vehicle>();
        if(enemy!=null&&(enemy.life<=0||enemy.IsDisabled()))return;
        var soldier=target.TryCast<Soldier>();
        if(soldier!=null&&!soldier.IsAlive)return;
        bool narrow=gun.yAxisBond<50;
        bool armored=enemy!=null && GroundCombatAI.Kind(enemy) is ("tracked" or "halftrack" or "armoured_wheeled");
        if(!narrow&&!armored)return;
        wasRotating &= s.DamagedAimTarget==target.Pointer;
        // Native visible-target selection supplies hostility/visibility. No scans
        // or new rays, and no remembered target after native targeting clears it.
        float angle=ai.GetAngleToward(target.GetCenterOfUnit()-v.transform.position);
        if(!float.IsFinite(angle)||!GroundCombatPolicy.Rotate(wasRotating,angle,gun.yAxisBond))return;
        if(armored&&!wasRotating&&!GroundCombatAI.RequestTurn(v.Pointer,v.randomSeed,Time.time))return;
        s.DamagedAimTarget=target.Pointer;
        s.DamagedAimSteer=Math.Sign(angle);s.DamagedAimUntil=Time.time+.25f;s.DamagedAimRotating=true;
        v.movingDir=new Vector2(s.DamagedAimSteer,0);
        ai.placingInUnstuck=false;
    }
}

// Native Update can bypass MovableVehicleRoutine after a running-gear fault.
// Run after its repair/crew decisions, never instead of them.
[HarmonyPatch(typeof(AIVehicle),nameof(AIVehicle.Update))]
internal static class GroundDamagedAimUpdatePatch
{private static void Postfix(AIVehicle __instance)=>GroundDamagedAim.Update(__instance);}
