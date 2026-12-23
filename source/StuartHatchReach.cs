using UnityEngine;

namespace ERRFO;

// Turret-local shoulder envelope used for player traverse and AI.
// It stays independent of camera and animated bones, which are evaluated later.
internal sealed class StuartHatchReach
{
    private readonly StuartRoofLayout layout;
    private readonly Vector3 grip;
    private readonly RearDeckGun mount;
    private readonly (float Yaw,float Pitch) rest;
    private float checkedYaw=float.NaN,checkedPitch;
    private (float Yaw,float Pitch) limited;
    private float fireYaw=float.NaN,firePitch;
    private bool fireClear;

    internal StuartHatchReach(StuartRoofLayout layout,Vector3 grip,RearDeckGun mount)
    {
        this.layout=layout;this.grip=grip;this.mount=mount;
        float yaw=layout.TraverseCentre;
        rest=(yaw,0);
        if(Clear(yaw,0))return;
        for(int step=1;step<=5;step++)
        for(int side=-1;side<=1;side+=2)
        {
            float test=layout.Clamp(yaw,yaw+step*5*side);
            if(Clear(test,0)){rest=(test,0);return;}
        }
    }

    internal static Quaternion BodyTurn(bool roomy,float relativeYaw,float triggerX,float settled=1)
    {
        float roll=Mathf.Clamp((triggerX-.12f)*(roomy?-36:-14),-13,12);
        return Quaternion.Euler((roomy?10:4)*settled,-relativeYaw*(roomy?.36f:.82f)*settled,roll*settled);
    }

    internal bool Clear(float yaw,float pitch)
    {
        if(pitch < -60||pitch>60||Mathf.Abs(Mathf.DeltaAngle(yaw,layout.Clamp(yaw,yaw)))>.55f)return false;
        if(!mount.StuartBoxClear(yaw,pitch)||!mount.StuartBarrelClear(yaw,pitch))return false;
        var bearing=Quaternion.Euler(0,yaw,0);
        var elevation=Quaternion.Euler(pitch,0,0);
        var centre=Quaternion.Inverse(bearing)*(layout.Center-layout.Mount-layout.BearingOffset);
        var hand=elevation*grip-layout.BearingOffset-centre;
        var eye=M4CommanderMotion.StuartEye(1,new System.Numerics.Vector3(hand.x,hand.y,hand.z),layout.roomy);
        var eyePoint=new Vector3(eye.X,eye.Y,eye.Z);
        var torsoTurn=BodyTurn(layout.roomy,Mathf.DeltaAngle(layout.TraverseCentre,yaw),hand.x);
        var shoulder=eyePoint+torsoTurn*new Vector3(.17f,-.23f,-.075f);
        var chest=eyePoint+torsoTurn*new Vector3(0,-.235f,-.095f);
        if((hand-shoulder).sqrMagnitude>(layout.roomy?.51f*.51f:.47f*.47f))return false;
        var toHand=hand-shoulder;
        // Check the wrist and distal forearm against the torso, with allowance
        // for the upper arm where it naturally joins the shoulder.
        float scale=layout.roomy?.117f:.125f;
        var nearest=shoulder+toHand*Mathf.Clamp(Vector3.Dot(chest-shoulder,toHand)/Mathf.Max(.001f,toHand.sqrMagnitude),.32f,1);
        var delta=nearest-chest;delta.y*=.65f;
        return delta.sqrMagnitude>=scale*scale;
    }

    internal bool CurrentClear(float yaw,float pitch)
    {
        if(yaw!=fireYaw||pitch!=firePitch)
        {fireYaw=yaw;firePitch=pitch;fireClear=Clear(yaw,pitch);}
        return fireClear;
    }

    internal (float Yaw,float Pitch) Limit(float yaw,float pitch)
    {
        if(yaw==checkedYaw&&pitch==checkedPitch)return limited;
        checkedYaw=yaw;checkedPitch=pitch;
        if(Clear(yaw,pitch))return limited=(yaw,pitch);
        // Keep the requested bearing when a small elevation change will clear
        // the arm. At the right stop the horizontal limit can also tighten.
        var start=Clear(yaw,0)?(yaw,0f):rest;
        float turn=Mathf.DeltaAngle(start.Item1,yaw);
        float min=0,max=1;
        for(int i=0;i<8;i++)
        {
            float t=(min+max)*.5f;
            if(Clear(start.Item1+turn*t,Mathf.Lerp(start.Item2,pitch,t)))min=t;
            else max=t;
        }
        return limited=(start.Item1+turn*min,Mathf.Lerp(start.Item2,pitch,min));
    }
}
