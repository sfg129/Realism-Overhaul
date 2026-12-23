using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal sealed class M4CommanderCycle
{
    private const string Asset="assets/er2 assets/prefabs/animation controllers/mgs/onvehicleseat_m2_browning_priest_nolean.overridecontroller";
    private static readonly int Stay=Animator.StringToHash("Base.OnStaySeat");
    private AnimatorOverrideController? source,standing;
    private static readonly Dictionary<string,(AnimatorOverrideController Source,AnimatorOverrideController Standing)> cache=new();
    private readonly string asset;
    internal M4CommanderCycle(string? asset=null){this.asset=asset??Asset;}
    private readonly List<Renderer> concealed=new();
    private Soldier? occupant;
    private Animator? animator;
    private AnimatorCullingMode previousCulling;
    private bool sampled;

    internal static void Warm()=>new M4CommanderCycle().LoadController();
    internal static void WarmGerman()=>new M4CommanderCycle("assets/er2 assets/prefabs/animation controllers/mgs/onvehicleseat_mg_1_nolean.overridecontroller").LoadController();
    private void LoadController()
    {
        if(standing!=null)return;
        if(cache.TryGetValue(asset,out var cached)&&cached.Standing!=null){source=cached.Source;standing=cached.Standing;return;}
        var bundle=ItemsDatabase.GetAssetBundle("er2animations",null!);
        source=bundle?.LoadAsset(asset)?.TryCast<AnimatorOverrideController>();
        if(source==null)throw new InvalidDataException("Scott roof gunner controller missing");
        var idle=source["OperatingVehicleSeat"];
        if(idle==null || asset==Asset && idle.name!="StaticM2Browning_Idle_Greyhound")
            throw new InvalidDataException("Scott firing pose changed");
        // The MG controller omits enter-clip override slots. Use the complete roof
        // controller and transplant MG holding/reload clips before replacing entry.
        var template=asset==Asset?source:bundle?.LoadAsset(Asset)?.TryCast<AnimatorOverrideController>();
        if(template==null)throw new InvalidDataException("Roof transition controller missing");
        var copy=Object.Instantiate(template);
        if(asset!=Asset)
            foreach(var key in new[]{"OperatingVehicleSeat","OperatingVehicleSeatLeft","OperatingVehicleSeatRight","VehicleReload"})
                if(source[key]!=null)copy[key]=source[key];
        try
        {
            // Enter can select any of three clips via a blend tree. The crouched idle
            // can also be selected by a parameter inherited from the closed seat.
            foreach(var key in new[]{"EnterVehicleSeat_generic","EnterVehicleSeatCrouch_generic",
                "EnterVehicleSeatProne_generic","VehicleCrouchIdle"})
            {
                copy[key]=idle;
                if(copy[key]!=idle)throw new InvalidDataException("Cannot override "+key);
            }
            copy.name="ERRFO M4 commander standing";
            RoofMeshCache.Keep(copy);RoofMeshCache.Keep(source);
            standing=copy;cache[asset]=(source,copy);
        }
        catch{Object.Destroy(copy);throw;}
    }

    internal bool Owns(Soldier player)=>occupant!=null && occupant.Pointer==player.Pointer;

    internal void Begin(Soldier player)
    {
        End();
        try{LoadController();}
        catch(Exception e){Plugin.Logger.LogWarning("M4 commander using original seat animation: "+e.Message);}
        occupant=player;
        SetVisible(player,false);
        Prepare(player);
    }

    internal void SetVisible(Soldier player,bool visible)
    {
        if(!visible)
        {
            foreach(var renderer in player.GetComponentsInChildren<Renderer>(true))
            {
                if(renderer==null || renderer.forceRenderingOff)continue;
                renderer.forceRenderingOff=true;
                concealed.Add(renderer);
            }
        }
        // RenderUnit(false) deactivates the character's objects and changes the
        // animator refresh rate. Keep the rig live beneath the hatch; mask drawing only.
        if(!player.IsRendered){player.RenderUnit(true);sampled=false;}
        if(visible)
        {
            Prepare(player);
            Reveal();
        }
    }

    internal void Prepare(Soldier player)
    {
        if(!Owns(player))return;
        var a=player.m_Animator;
        if(a==null)return;
        if(animator!=a)
        {
            RestoreAnimator();
            animator=a;previousCulling=a.cullingMode;
            a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            sampled=false;
        }
        if(standing==null)return;
        // Native SetOnVehicleCR can assign its own controller asynchronously.
        if(a.runtimeAnimatorController!=standing)
        {
            a.runtimeAnimatorController=standing;
            sampled=false;
        }
        if(sampled || !a.gameObject.activeInHierarchy)return;
        if(!a.isInitialized)a.Update(0);
        if(!a.isInitialized || !a.HasState(0,Stay))return;
        a.Play(Stay,0,.5f);
        a.Update(0);
        sampled=true;
    }

    private void Reveal()
    {
        foreach(var renderer in concealed)if(renderer!=null)renderer.forceRenderingOff=false;
        concealed.Clear();
    }

    private void RestoreAnimator()
    {
        if(animator==null)return;
        if(standing!=null && animator.runtimeAnimatorController==standing)
            animator.runtimeAnimatorController=source;
        animator.cullingMode=previousCulling;
        animator=null;
    }

    internal void End()
    {
        Reveal();
        RestoreAnimator();
        occupant=null;sampled=false;
    }
}
