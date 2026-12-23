using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// Separate from the cupola/DShK controller: those systems replace crouching
// with hatch travel, whereas the exposed rear station needs the native cover pose.
internal sealed class RearDeckOperatingPose
{
    private static AnimatorOverrideController? controller,analyticController,stuartController;
    private static readonly int Crouch=Animator.StringToHash("Crouch");
    private Animator? actor;
    private Soldier? owner;
    private RuntimeAnimatorController? previous;
    private AnimatorOverrideController? applied;
    private bool analytic;
    private bool failed;
    internal void Release()
    {
        if(actor!=null&&applied!=null&&actor.runtimeAnimatorController==applied)
        {actor.SetBool(Crouch,false);actor.runtimeAnimatorController=previous;}
        actor=null;owner=null;previous=null;applied=null;
    }
    internal void Apply(Soldier unit,bool procedural=false,bool stuart=false)
    {
        if(failed)return;
        try
        {
            if(owner?.Pointer!=unit.Pointer||analytic!=procedural){Release();owner=unit;analytic=procedural;}
            var animator=unit.m_Animator;
            if(animator==null||!animator.isActiveAndEnabled)return;
            var current=animator.runtimeAnimatorController;
            if(current==null||current==applied)return;
            string native=stuart?StuartRoofHardware.AnimatorId:"OnVehicleSeat_M2_Browning";
            if(!current.name.Equals(native,StringComparison.OrdinalIgnoreCase))return;
            var selected=stuart?stuartController:procedural?analyticController:controller;
            if(selected==null)
            {
                var source=current.TryCast<AnimatorOverrideController>();
                var idle=source?["OperatingVehicleSeat"];
                var template=stuart?ItemsDatabase.GetAssetBundle("er2animations",null!)
                    ?.LoadAsset("assets/er2 assets/prefabs/animation controllers/mgs/onvehicleseat_m2_browning.overridecontroller")
                    ?.TryCast<AnimatorOverrideController>():source;
                var cover=template?["VehicleCrouchIdle"];
                if(idle==null||cover==null||cover.name!="StaticM2Browning_Idle_Crouch_Greyhound")
                    throw new InvalidDataException("Native M2 cover animation unavailable");
                var copy=Object.Instantiate(template!);
                copy["OperatingVehicleSeat"]=idle;
                if(stuart&&source?["VehicleReload"] is {} reload)copy["VehicleReload"]=reload;
                copy["OperatingVehicleSeatLeft"]=idle;
                copy["OperatingVehicleSeatRight"]=idle;
                if(procedural)
                {
                    // Entry remains a stable reference. Crouching retains the
                    // native M2 hands-over-head animation; only legs are adapted.
                    foreach(string key in new[]{"EnterVehicleSeat_generic","EnterVehicleSeatCrouch_generic","EnterVehicleSeatProne_generic"})copy[key]=idle;
                }
                copy.name=stuart?"ERRFO Stuart rear MG pose":procedural?"ERRFO TD M2 procedural reference":"ERRFO rear M2 native cover pose";
                selected=copy;
                if(stuart){stuartController=copy;RoofMeshCache.Keep(copy);}
                else if(procedural)analyticController=copy;
                else controller=copy;
            }
            actor=animator;previous=current;applied=selected;actor.runtimeAnimatorController=selected;
            if(procedural)
            {
                actor.ResetTrigger("ReloadTurret");actor.SetBool(Crouch,false);
                actor.Play(Animator.StringToHash("Base.OnStaySeat"),0,.5f);
            }
        }
        catch(Exception e){Release();failed=true;Compatibility.Error("RearDeckM2","cover animation",e);}
    }
    internal void SetDuck(bool down)
    {if(actor!=null&&actor.runtimeAnimatorController==applied)actor.SetBool(Crouch,down);}
}
