using System.Numerics;

namespace ERRFO;

// A modest shift of the pelvis over planted feet, followed by a hard wrist
// reach limit measured from each occupant's upper/lower arm. No bone scaling.
internal static class RearDeckReach
{
    // TD operators kneel behind counterweights of different depths. Advance
    // the shoulders with a bounded spine/chest bend; do not lengthen arm bones.
    internal static float ForwardLean(Vector3 gripFromHip,float duck)
    {
        float distance=MathF.Sqrt(gripFromHip.X*gripFromHip.X+MathF.Max(0,gripFromHip.Z)*MathF.Max(0,gripFromHip.Z));
        return Math.Clamp((distance-.40f)*100,0,32)*(1-Math.Clamp(duck,0,1));
    }
    internal static Vector3 BodyOffset(Vector3 grips,float duck)
    {
        var offset=new Vector3(Math.Clamp(grips.X*.3f,-.08f,.08f),0,
            Math.Clamp((grips.Z-.42f)*.6f,-.04f,.12f));
        return offset*(1-Math.Clamp(duck,0,1));
    }
    internal static Vector3 Hand(Vector3 shoulder,Vector3 grip,float armLength)
    {
        float reach=Math.Clamp(armLength,.32f,.85f)*.96f;
        var delta=grip-shoulder;
        float distance=delta.Length();
        return distance>reach?shoulder+delta*(reach/distance):grip;
    }
}
