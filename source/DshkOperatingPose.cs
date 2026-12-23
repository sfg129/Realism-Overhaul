using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal sealed class DshkOperatingPose
{
    private static AnimatorOverrideController? standing;
    private RuntimeAnimatorController? previous;
    private static readonly int Crouch=Animator.StringToHash("Crouch");
    private Animator? actor;
    private Soldier? owner;
    private bool failed;
    internal void Release()
    {
        if(actor!=null && standing!=null && actor.runtimeAnimatorController==standing)
            actor.runtimeAnimatorController=previous;
        actor=null;owner=null;previous=null;
    }

    internal void Apply(Soldier unit)
    {
        if(failed)return;
        try
        {
            if(owner?.Pointer!=unit.Pointer){Release();owner=unit;}
            var animator=unit.m_Animator;
            if(animator==null || !animator.isActiveAndEnabled)return;
            var current=animator.runtimeAnimatorController;
            if(current==null || current==standing)return;
            // The native seat coroutine sets this asynchronously. Leave other controllers alone.
            if(!current.name.Equals("OnVehicleSeat_M2_Browning",StringComparison.OrdinalIgnoreCase))return;
            if(standing==null)
            {
                var source=current.TryCast<AnimatorOverrideController>();
                var idle=source?["OperatingVehicleSeat"];
                if(source==null || idle==null || idle.name!="StaticM2Browning_Idle_Greyhound")
                    throw new InvalidDataException("Unexpected DShK firing pose");
                var copy=Object.Instantiate(source);
                copy["VehicleCrouchIdle"]=idle;
                copy["OperatingVehicleSeatLeft"]=idle;
                copy["OperatingVehicleSeatRight"]=idle;
                copy.name="ERRFO DShK operating pose";
                standing=copy;
            }
            actor=animator;previous=current;
            actor.runtimeAnimatorController=standing;
            actor.SetBool(Crouch,false);
        }
        catch(Exception e){Release();failed=true;Compatibility.Error("DShK operating pose","animation",e);}
    }
}
