using System.Numerics;

namespace ERRFO;

// All positions are in the horizontal bearing's frame, in metres from the hatch centre.
// These curves run backwards on closing, including when Ctrl is pressed mid-stroke.
internal static class M4CommanderMotion
{
    internal const float GunAdvance = .127f; // Five inches ahead of the Scott mount.
    internal static bool Visible(float travel)=>travel>.21f;
    internal static float Ease(float start,float end,float value)
    {
        float t=Math.Clamp((value-start)/(end-start),0f,1f);
        return t*t*(3f-2f*t);
    }

    internal static Vector3 Eye(float travel,Vector3 wrists)
    {
        // The operator sights over the receiver. His height follows the spades, rather
        // than putting the face immediately behind the rear sight at high elevations.
        var aimed=wrists+new Vector3(0,.275f,-.17f);
        var low=new Vector3(0,-.36f,-.09f);
        float settle=Ease(.32f,.67f,travel);
        var result=Vector3.Lerp(low,aimed,settle);
        result.Y=low.Y+(aimed.Y-low.Y)*Ease(.18f,.80f,travel);
        return result;
    }
    internal static Vector3 StuartEye(float travel,Vector3 trigger,bool wide)
    {
        // The roof opening is only wide enough for the head and shoulders.
        // The right hand reaches forward from below the receiver, while the
        // left arm supports the operator on the rim.
        var firing=wide
            ?new Vector3(Math.Clamp(trigger.X*.28f-.035f,-.14f,.07f),
                Math.Clamp(trigger.Y+.22f,.15f,.34f),
                Math.Clamp(trigger.Z-.21f,-.16f,.055f))
            :new Vector3(Math.Clamp(trigger.X*.10f-.038f,-.068f,.012f),
                Math.Clamp(trigger.Y+.12f,.045f,.13f),-.075f);
        var low=new Vector3(0,-.36f,-.04f);
        return Vector3.Lerp(low,firing,Ease(.21f,.87f,travel));
    }

    private static Vector3 TorsoAtRim(float y,Vector3 hip,Vector3 chest,Vector3 eye)
    {
        if(y<=chest.Y)
            return Vector3.Lerp(hip,chest,Math.Clamp((y-hip.Y)/Math.Max(.12f,chest.Y-hip.Y),0,1));
        var neck=eye-new Vector3(0,.15f,.065f);
        return Vector3.Lerp(chest,neck,Math.Clamp((y-chest.Y)/Math.Max(.08f,neck.Y-chest.Y),0,1));
    }
    internal static float BalancedPitch(float travel,Vector3 hip,Vector3 chest)
    {
        var torso=chest-hip;
        float lean=MathF.Atan2(torso.Z,Math.Max(.18f,torso.Y))*180/MathF.PI;
        return Math.Clamp(1f-lean,-25f,32f)*Ease(.36f,.77f,travel);
    }
    internal static Vector3 SeatOrigin(Vector3 targetEye,Vector3 eyeOffset,Vector3 hipOffset,Vector3 chestOffset,float roundOpening=0)
    {
        var origin=targetEye-eyeOffset;
        var centre=origin+TorsoAtRim(-origin.Y,hipOffset,chestOffset,eyeOffset);
        if(roundOpening>0)
        {
            // Follow the MG around a circular cupola, instead of the narrow
            // fore/aft corridor used by the Sherman twin-handled M2 mount.
            float radius=MathF.Sqrt(centre.X*centre.X+centre.Z*centre.Z);
            if(radius>roundOpening){float scale=roundOpening/radius;origin.X+=centre.X*(scale-1);origin.Z+=centre.Z*(scale-1);}
            return origin;
        }
        origin.X+=Math.Clamp(centre.X,-.055f,.055f)-centre.X;
        origin.Z+=Math.Clamp(centre.Z,-.275f,.16f)-centre.Z;
        return origin;
    }
    internal static float Grasp(float travel)=>Ease(.77f,.96f,travel);

    internal static Vector3 Elbow(int side,Vector3 eye,Vector3 shoulder,float gripWeight)
    {
        var tucked=new Vector3(side*.16f,eye.Y-.43f,Math.Clamp(eye.Z,-.16f,0));
        // Bend down and outside the rib cage. The shoulder follows the actual avatar;
        // an elbow target fixed to the ring can pull a raised forearm through the chest.
        float lift=1f-Ease(.38f,.51f,eye.Y);
        float overhead=1f-Ease(.30f,.345f,eye.Y);
        var firing=shoulder+new Vector3(side*.105f,-.20f+.16f*lift+.05f*overhead,.035f+.105f*lift);
        return Vector3.Lerp(tucked,firing,gripWeight);
    }

    internal static Vector3 Hand(float travel,int side,Vector3 eye,Vector3 shoulder,float reach,
        Vector3 leaf,Vector3 grip,out float brace,bool touchLeaf=true)
    {
        float grasp=Grasp(travel);
        // Fold the forearms inside the rim while the head is below it. Briefly push the
        // underside of each moving leaf only if it is actually within reach below the face.
        var folded=new Vector3(side*.105f,eye.Y-.26f,Math.Clamp(eye.Z+.14f,-.14f,.09f));
        brace=Ease(.39f,.70f,travel)*(1f-Ease(.73f,.91f,travel))
            *Ease(-.14f,.15f,eye.Y-leaf.Y);
        if(!touchLeaf)brace=0;
        var point=Vector3.Lerp(Vector3.Lerp(folded,leaf,brace),grip,grasp);
        point.Y=Math.Min(point.Y,eye.Y-.025f);
        float limit=.255f+.20f*Ease(-.015f,.12f,point.Y);
        float radius=MathF.Sqrt(point.X*point.X+point.Z*point.Z);
        if(radius>limit){point.X*=limit/radius;point.Z*=limit/radius;}
        var arm=point-shoulder;
        float length=arm.Length();
        return length>reach ? shoulder+arm*(reach/length) : point;
    }
}
