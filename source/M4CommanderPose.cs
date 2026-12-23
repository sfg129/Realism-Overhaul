using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using V3=System.Numerics.Vector3;
using Object=UnityEngine.Object;

namespace ERRFO;

// One rig per split cupola. Only occupied, open/binding seats are advanced.
internal sealed class M4CommanderPose
{
    private readonly Transform bearing,pitch,seat;
    private readonly RoofHatch hatch;
    private readonly Transform[] grips,goals;
    private readonly Quaternion[] wristBasis;
    internal Transform StockLeft=>grips[0];
    internal Transform StockRight=>grips[1];
    internal Transform Left=>goals[0];
    internal Transform Right=>goals[1];

    private readonly Transform?[] shoulders=new Transform?[2];
    private readonly float[] reach={.5f,.5f};
    private readonly Vector3[] hintWorld=new Vector3[2];
    private Vector3 eyeOffset,hipOffset,chestOffset,lookPoint;
    private float gripWeight;
    internal Vector3 EyeLocal {get;private set;}
    private Soldier? occupant;
    private Seats? activeSlot;
    private Animator? animator;
    private Transform? head,cap,hips,chest;
    private M4CommanderIK? pass;
    private float nextRigCheck;
    private bool passFailed;
    private static readonly Dictionary<IntPtr,M4CommanderPose> bound=new();
    internal static void AfterNative(Soldier unit,int layer)
    {
        if(layer!=0||!bound.TryGetValue(unit.Pointer,out var pose))return;
        try{pose.ApplyIK();}
        catch(Exception e){bound.Remove(unit.Pointer);if(pose.pass!=null)pose.pass.enabled=false;Plugin.Logger.LogWarning("M4 commander final IK stopped for this occupancy: "+e.Message);}
    }
    private static bool ikAvailable;
    internal static void RegisterIK()
    {
        ClassInjector.RegisterTypeInIl2Cpp<M4CommanderIK>();
        ikAvailable=true;
    }
    internal M4CommanderPose(Transform bearing,Transform pitch,Transform seat,
        Transform left,Transform right,RoofHatch hatch)
    {
        this.bearing=bearing;this.pitch=pitch;this.seat=seat;this.hatch=hatch;
        grips=new[]{left,right};
        // Parenting to the real grips also keeps stationary firing contacts exact if native
        // traverse/elevation is updated later in this frame than the player's Update.
        goals=new[]{M4SplitHatch.Child("ERRFO left commander hand",left).transform,
                    M4SplitHatch.Child("ERRFO right commander hand",right).transform};
        var inv=Quaternion.Inverse(pitch.rotation);
        wristBasis=new[]{inv*left.rotation,inv*right.rotation};
        ResetLandmarks();
        Place(0,0);
    }

    private static V3 N(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 U(V3 v)=>new(v.X,v.Y,v.Z);
    private void ResetLandmarks()
    {
        // Stock soldier's head / shoulder height and chest/hip centres; replace with the
        // occupied rig's animated landmarks as soon as its vehicle controller is evaluated.
        eyeOffset=new(0,1.64f,.055f);hipOffset=new(0,.903f,-.036f);chestOffset=new(0,1.338f,-.078f);
        shoulders[0]=shoulders[1]=null;reach[0]=reach[1]=.50f;
        head=cap=hips=chest=null;nextRigCheck=0;
    }
    internal void LostPass(M4CommanderIK source)
    {
        if(pass is null||pass.Pointer!=source.Pointer)return;
        pass=null;Release();
    }
    internal void Release()
    {
        if(pass!=null){pass.Rig=null;pass.enabled=false;Object.Destroy(pass);pass=null;}
        if(occupant is not null&&bound.TryGetValue(occupant.Pointer,out var old)&&ReferenceEquals(old,this))bound.Remove(occupant.Pointer);
        occupant=null;activeSlot=null;animator=null;passFailed=false;ResetLandmarks();
    }
    internal void Tick(Seats slot,float travel,bool allowGrip=true)
    {
        var unit=slot.unitSet;
        if(unit==null || !unit.IsAlive || unit.GetCurrentVehicleSeat()?.Pointer!=slot.Pointer)
        {if(occupant is not null)Release();return;}
        if(occupant==null || occupant.Pointer!=unit.Pointer)
        {Release();occupant=unit;activeSlot=slot;bound[unit.Pointer]=this;}
        if(Time.unscaledTime>=nextRigCheck)
        {
            nextRigCheck=Time.unscaledTime+.4f;
            var a=unit.m_Animator;
            if(a!=null && a.isInitialized && a.isHuman && (a!=animator || head==null))
            {
                try{BindSkeleton(unit,a);}
                catch(Exception e)
                {
                    nextRigCheck=float.PositiveInfinity;
                    Plugin.Logger.LogWarning("M4 commander avatar landmarks unavailable; using measured ER2 soldier proportions: "+e.Message);
                }
            }
        }
        Place(travel,Time.deltaTime,allowGrip);
    }
    private void BindSkeleton(Soldier unit,Animator a)
    {
        if(pass!=null){pass.Rig=null;pass.enabled=false;Object.Destroy(pass);pass=null;}
        animator=a;
        head=a.GetBoneTransform(HumanBodyBones.Head);cap=unit.headGearPos;
        hips=a.GetBoneTransform(HumanBodyBones.Hips);
        chest=a.GetBoneTransform(HumanBodyBones.UpperChest)??a.GetBoneTransform(HumanBodyBones.Chest);
        for(int i=0;i<2;i++)
        {
            bool l=i==0;
            var shoulder=a.GetBoneTransform(l?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
            var elbow=a.GetBoneTransform(l?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
            var wrist=a.GetBoneTransform(l?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            shoulders[i]=shoulder;
            if(shoulder!=null && elbow!=null && wrist!=null)
            {
                float length=Vector3.Distance(shoulder.position,elbow.position)+Vector3.Distance(elbow.position,wrist.position);
                if(length>.32f && length<.85f)reach[i]=.96f*length;
            }
        }
        if(head!=null && hips!=null && chest!=null && ikAvailable && !passFailed)
        {
            // This optional IK pass is attached only to the seated gunner, never to infantry.
            try{pass=a.gameObject.AddComponent<M4CommanderIK>();pass.Rig=this;}
            catch(Exception e){passFailed=true;Plugin.Logger.LogWarning("M4 commander elbow/head IK unavailable: "+e.Message);}
        }
    }
    private void SampleLandmarks(float dt)
    {
        if(dt<=0 || head==null || hips==null || chest==null || occupant==null || animator==null ||
            activeSlot==null || activeSlot.reloadEndTime>=Time.time ||
            !animator.isActiveAndEnabled || !occupant.transform.IsChildOf(seat))return;
        var headLocal=seat.InverseTransformPoint(head.position);
        var crown=cap!=null?seat.InverseTransformPoint(cap.position):headLocal+Vector3.up*.10f;
        var eye=Vector3.Lerp(headLocal,crown,.56f)+Vector3.forward*.065f;
        if(eye.y<1.05f || eye.y>2.05f || Mathf.Abs(eye.z)>.75f)return;
        // While below the rim, align to the new seat without smoothing the old seat offset.
        float f=activeSlot.showUnitSet?1-Mathf.Exp(-12*dt):1;
        eyeOffset=Vector3.Lerp(eyeOffset,eye,f);
        hipOffset=Vector3.Lerp(hipOffset,seat.InverseTransformPoint(hips.position),f);
        chestOffset=Vector3.Lerp(chestOffset,seat.InverseTransformPoint(chest.position),f);
    }
    internal void Place(float travel,float dt,bool allowGrip=true)
    {
        SampleLandmarks(dt);
        var bore=bearing.InverseTransformDirection(pitch.forward);
        var center=hatch.BodyCenter(bearing);
        var left=N(bearing.InverseTransformPoint(grips[0].position)-center);
        var right=N(bearing.InverseTransformPoint(grips[1].position)-center);
        var stuart=hatch as StuartRoofHatch;
        var targetEye=stuart==null?M4CommanderMotion.Eye(travel,(left+right)*.5f):M4CommanderMotion.StuartEye(travel,right,stuart.WideHatch);
        float pitchBalance=M4CommanderMotion.BalancedPitch(travel,N(hipOffset),N(chestOffset));
        float yawBalance=0,rollBalance=0;
        if(stuart!=null)
        {
            float settled=M4CommanderMotion.Ease(.45f,.92f,travel);
            float yaw=stuart.BearingOffsetFromRest(bearing);
            var torso=StuartHatchReach.BodyTurn(stuart.WideHatch,yaw,right.X,settled).eulerAngles;
            pitchBalance=Mathf.Clamp(pitchBalance*(1-settled)+Mathf.DeltaAngle(0,torso.x),-8,18);
            yawBalance=Mathf.DeltaAngle(0,torso.y);
            rollBalance=Mathf.DeltaAngle(0,torso.z);
        }
        var balance=Quaternion.Euler(pitchBalance,yawBalance,rollBalance);
        var eyeVector=N(balance*eyeOffset);
        var origin=M4CommanderMotion.SeatOrigin(targetEye,eyeVector,N(balance*hipOffset),N(balance*chestOffset),hatch.BodyRadius);
        seat.localRotation=balance;
        seat.localPosition=U(origin)+center;
        var eye=origin+eyeVector;
        EyeLocal=center+U(eye);
        float settledHands=allowGrip?M4CommanderMotion.Grasp(travel):0;
        gripWeight=stuart==null?settledHands:Mathf.MoveTowards(gripWeight,settledHands,dt>0?dt*10:1);
        float handTravel=allowGrip?travel:Mathf.Min(.71f,travel);
        var ringRotation=bearing.rotation;
        float elevation=Mathf.Asin(Mathf.Clamp(bore.y,-1,1))*Mathf.Rad2Deg;
        float gaze=Mathf.Clamp(elevation*.85f,-20,55)*gripWeight;
        if(stuart!=null)gaze=Mathf.Clamp(elevation*.85f,-20,35)*gripWeight;
        lookPoint=bearing.TransformPoint(EyeLocal+Quaternion.AngleAxis(-gaze,Vector3.right)*Vector3.forward*3f);
        bool attached=occupant!=null && occupant.transform.IsChildOf(seat);
        for(int i=0;i<2;i++)
        {
            int side=i==0?-1:1;
            var shoulder=shoulders[i];
            var armBase=shoulder!=null && attached
                ? N(bearing.InverseTransformPoint(shoulder.position)-center)
                : eye+new V3(side*.17f,-.21f,-.07f);
            var braceAt=bearing.InverseTransformPoint(hatch.HandContact(i))-center;
            var point=M4CommanderMotion.Hand(handTravel,side,eye,armBase,reach[i],N(braceAt),i==0?left:right,out var brace,hatch.UsesOpeningHand(i,bearing));
            if(stuart!=null)
            {
                // Shoulder-height trigger grip on the right, low braced forearm on the left.
                // Keep the hand on the rim as the gun crosses the narrow opening.
                var contact=i==0?N(stuart.Brace(bearing,balance)-center):right;
                point=V3.Lerp(point,contact,gripWeight);
            }
            else if(hatch.NativeElbows && gripWeight>=.999f)
            {
                // Use the donor's exact hand contacts; its left/centre/right
                // holding clips now own the shoulder and elbow pose.
                point=i==0?left:right;
            }
            var tucked=Quaternion.AngleAxis(side*(18f+36f*brace),Vector3.forward)*wristBasis[i];
            var wrist=stuart!=null&&i==0?ringRotation*balance*Quaternion.Euler(10,10,8):grips[i].rotation;
            goals[i].SetPositionAndRotation(bearing.TransformPoint(center+U(point)),Quaternion.Slerp(ringRotation*tucked,wrist,gripWeight));
            var elbow=M4CommanderMotion.Elbow(side,eye,armBase,gripWeight);
            if(stuart!=null)
            {
                // The firing elbow points below and outboard of the trigger hand,
                // with a stronger outward bend on the wider M5A1 opening.
                var lowElbow=i==0?armBase+new V3(-.06f,-.08f,-.09f):
                    (armBase+point)*.5f+new V3(stuart.WideHatch?.13f:.08f,-.11f,-.04f);
                elbow=V3.Lerp(elbow,lowElbow,gripWeight);
            }
            hintWorld[i]=bearing.TransformPoint(center+U(elbow));
        }
    }
    internal void ApplyIK()
    {
        var slot=activeSlot;
        if(occupant==null || animator==null || slot==null || !slot.showUnitSet || slot.unitSet?.Pointer!=occupant.Pointer ||
            occupant.GetCurrentVehicleSeat()?.Pointer!=slot.Pointer || !occupant.IsAlive || slot.reloadEndTime>=Time.time)return;
        // Stock seat IK still owns magazine changes. In transit explicitly fold the arms
        // even while the vanilla enter-seat animation is fading in its hand weights.
        RoofGunnerGaze.ApplyPoint(animator,lookPoint,gripWeight,hatch is StuartRoofHatch?25:35);
        for(int i=0;i<2;i++)
        {
            var hint=i==0?AvatarIKHint.LeftElbow:AvatarIKHint.RightElbow;
            // German shoulder-fired MGs use the native elbow bend while holding.
            // Keep only the tucked transition pose for opening/closing the hatch.
            float hintWeight=hatch is StuartRoofHatch ? Mathf.Lerp(.75f,.55f,gripWeight)
                :hatch.NativeElbows ? .8f*(1-gripWeight) : Mathf.Lerp(.8f,1f,gripWeight);
            animator.SetIKHintPositionWeight(hint,hintWeight);
            if(hintWeight>0)animator.SetIKHintPosition(hint,hintWorld[i]);
            if(gripWeight>=1&&hatch is not StuartRoofHatch)continue;
            var hand=i==0?AvatarIKGoal.LeftHand:AvatarIKGoal.RightHand;
            animator.SetIKPositionWeight(hand,1);animator.SetIKPosition(hand,goals[i].position);
            animator.SetIKRotationWeight(hand,1);animator.SetIKRotation(hand,goals[i].rotation);
        }
    }
}

public sealed class M4CommanderIK:MonoBehaviour
{
    public M4CommanderIK(IntPtr p):base(p){}
    internal M4CommanderPose? Rig;
    private void OnDestroy(){var rig=Rig;Rig=null;rig?.LostPass(this);}
    private void OnAnimatorIK(int layerIndex)
    {
        try{if(layerIndex==0)Rig?.ApplyIK();}
        catch(Exception e){enabled=false;Plugin.Logger.LogWarning("M4 commander optional IK pass stopped: "+e.Message);}
    }
}
