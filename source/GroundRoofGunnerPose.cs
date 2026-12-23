using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ERRFO;

internal static class GroundRoofGunnerPose
{
    private static bool available;
    internal static void Register()
    {
        ClassInjector.RegisterTypeInIl2Cpp<GroundRoofGunnerIK>();
        available=true;
    }

    internal static bool IsOpenMount(string unit,string mount) => (unit,mount) switch
    {
        ("JEEPWILLYSMG" or "M8SCOTT" or "M8GRAYHOUND" or "M4A1HALFTRACK" or "M3HALFTRACK"
            or "M3HALFTRACKCOVERMG" or "M3HALFTRACKARMED" or "M3HALFTRACKSOVIET"
            or "M3HALFTRACKM2M1917" or "M3A1HALFTRACKM1917" or "GMCCCKWCAGEMG"
            or "GMCCCKWOPENMG" or "DUKWMG","TOPMG") => true,
        // DShK has an absolute pitch-following seat shared with its hatch transition.
        ("M3A3RECCE","TURRETPIVOT") or ("LVTA4","M2BROWNINGPREFAB")
            or ("LVT2MGS" or "LVT4MGS","MG1" or "MG2") => true,
        ("LVTA1","BROWNING30CALSTATIONARYBUNKER" or "BROWNING30CALSTATIONARYBUNKER1") => true,
        ("SDKFZ251" or "SDKFZ2511939" or "STUGIII" or "STUGIIIF8" or "STUGIIIGLW" or "STUH42","MG42") => true,
        ("AS42SAHARIANABREDA37" or "AS42METROPOLITANABREDA37","BREDA37TRIPOD" or "BREDA37TRIPOD1" or "BREDA37TRIPOD2") => true,
        ("M3HALFTRACKARMED","BROWNING30CALSTATIONARY" or "BROWNING30CALSTATIONARY1") or
            ("M3HALFTRACKM2M1917","BROWNINGM1917TRIPOD" or "BROWNINGM1917TRIPOD1") => true,
        ("M7PRIEST","TOPMG") or ("BRENCARRIERVICKERS","VICKERSMGEW") => true,
        _ => false
    };

    internal static void Bind(Soldier unit,Seats? slot,Vehicle? vehicle)
    {
        OpenMountTraverse.Bind(unit,slot);
        if(!available || slot?.lefthandIsIK==null || slot.rightHandIK==null)return;
        if(OpenMountTraverse.Owns(slot))return;
        var gun=slot.connectedTurret?.TryCast<TurretGun>();
        if(gun==null || gun.xAxis==null || gun.yAxis==null)return;
        vehicle??=slot.seatVehicle;
        if(vehicle==null)return;
        string id=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id)?vehicle.gameObject.name:vehicle.name_id);
        bool standingFixed=vehicle.TryCast<MovableVehicle>()==null
            && MountPosturePolicy.Standing(slot.seat?.onSeatAnimator_id) && IsMachineGun(gun);
        string node=GroundWeaponPolicy.Normalize(gun.name);
        bool landing=GroundTraversePolicy.IsLvtGun(id,node) ||
            GroundTraversePolicy.IsLvtGun(GroundWeaponPolicy.Normalize(vehicle.gameObject.name),node);
        if(!standingFixed && !landing && !IsOpenMount(id,node))return;
        var a=unit.m_Animator;
        if(a==null)return;
        var rig=a.GetComponent<GroundRoofGunnerIK>()??a.gameObject.AddComponent<GroundRoofGunnerIK>();
        rig.Bind(unit,slot,a,gun,landing);
    }
    private static bool IsMachineGun(TurretGun gun)
    {
        if(gun.weapons==null)return false;
        foreach(var w in gun.weapons)
        {
            var ammo=w?.ammos??w?.data?.ammos;
            if(ammo==null)continue;
            foreach(var slot in ammo)
            {
                var bullet=slot.GetBulletData();
                if(bullet!=null && bullet.caliber>0 && bullet.caliber<20)return true;
            }
        }
        return false;
    }
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetOnVehicle))]
internal static class GroundRoofGunnerEnter
{
    private static void Postfix(Soldier __instance,Seats? __0,Vehicle? __1)
    {
        try{GroundRoofGunnerPose.Bind(__instance,__0,__1);}
        catch(Exception e){Compatibility.Error("GroundRoofGunner","seat entry",e);}
    }
}

// Native seat assignment can finish in a coroutine after SetOnVehicle returns.
[HarmonyPatch(typeof(Soldier),nameof(Soldier.PlayEnterVehicleAnim))]
internal static class GroundRoofGunnerSeatReady
{
    private static void Postfix(Soldier __instance)
    {
        try{GroundRoofGunnerPose.Bind(__instance,__instance.GetCurrentVehicleSeat(),null);}
        catch(Exception e){Compatibility.Error("GroundRoofGunner","seat animation",e);}
    }
}

public sealed class GroundRoofGunnerIK:MonoBehaviour
{
    public GroundRoofGunnerIK(IntPtr pointer):base(pointer){}
    private static readonly Dictionary<IntPtr,GroundRoofGunnerIK> bound=new();
    internal static void AfterNative(Soldier unit,int layer)
    {if(layer==0&&bound.TryGetValue(unit.Pointer,out var rig)&&rig!=null&&rig.enabled)rig.ApplySafe();}
    private Seats? slot;
    private Soldier? unit;
    private Animator? avatar;
    private Transform? pitch,bearing,leftFoot,rightFoot;
    private float lever,gripHeight,waitUntil;
    private bool seated,landing;
    private static readonly int Crouch=Animator.StringToHash("Crouch");
    internal void Bind(Soldier owner,Seats seat,Animator animator,TurretGun gun,bool lvt)
    {
        if(enabled && unit?.Pointer==owner.Pointer && slot?.Pointer==seat.Pointer && avatar==animator)return;
        if(unit is not null&&bound.TryGetValue(unit.Pointer,out var previous)&&previous==this)bound.Remove(unit.Pointer);
        landing=lvt;unit=owner;slot=seat;avatar=animator;bound[owner.Pointer]=this;
        pitch=gun.xAxis.transform;bearing=gun.yAxis.transform;
        var grip=(seat.lefthandIsIK.position+seat.rightHandIK.position)*.5f-pitch.position;
        lever=Mathf.Max(0,-Vector3.Dot(grip,pitch.forward));
        gripHeight=Vector3.Dot(grip,pitch.up);
        leftFoot=rightFoot=null;
        seated=false;waitUntil=Time.unscaledTime+2f;enabled=true;
    }
    private void OnDestroy()
    {if(unit is not null&&bound.TryGetValue(unit.Pointer,out var previous)&&previous==this)bound.Remove(unit.Pointer);}
    private void ApplySafe()
    {
        try{Apply();}
        catch(Exception e){enabled=false;Plugin.Logger.LogWarning("Ground roof gunner pose disabled for this occupancy: "+e.Message);}
    }
    private void Apply()
    {
        if(avatar==null || unit==null || slot==null || pitch==null || bearing==null ||
            !unit.IsAlive || unit.GetCurrentVehicleSeat()?.Pointer!=slot.Pointer)
        {
            if(seated || Time.unscaledTime>waitUntil)enabled=false;
            return;
        }
        seated=true;
        // The traversal controller already positions the operator's body.
        if(OpenMountTraverse.Owns(slot)){enabled=false;return;}
        if(!avatar.isHuman || unit.is_in_exit_veh_animation || unit.IsEnteringOnVehicle() || slot.reloadEndTime>Time.time || avatar.GetBool(Crouch) || (landing && unit.Pose==SoldierPose.Crouch))return;
        RoofGunnerGaze.Apply(avatar,pitch);
        var up=bearing.up;
        float sine=Mathf.Clamp(Vector3.Dot(pitch.forward,up),-1,1);
        if(sine<=.173648f)return; // 10 degrees above the local mount, including on slopes.
        float cosine=Mathf.Sqrt(Mathf.Max(0,1-sine*sine));
        float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.173648f,.642788f,sine));
        float drop=MountPosturePolicy.Drop(sine,lever,gripHeight,landing);
        if(drop<.001f)return;
        leftFoot??=avatar.GetBoneTransform(HumanBodyBones.LeftFoot);
        rightFoot??=avatar.GetBoneTransform(HumanBodyBones.RightFoot);
        if(leftFoot==null || rightFoot==null)return;
        // Capture the current animated feet before moving the pelvis, including on a turning vehicle.
        var feetL=leftFoot.position;var feetR=rightFoot.position;
        var ahead=Vector3.ProjectOnPlane(pitch.forward,up).normalized;
        avatar.bodyPosition+=ahead*(Mathf.Min(.09f,lever*(1-cosine)*.28f)*blend)-up*drop;
        avatar.SetIKPosition(AvatarIKGoal.LeftFoot,feetL);avatar.SetIKPositionWeight(AvatarIKGoal.LeftFoot,1);
        avatar.SetIKPosition(AvatarIKGoal.RightFoot,feetR);avatar.SetIKPositionWeight(AvatarIKGoal.RightFoot,1);
    }
}
