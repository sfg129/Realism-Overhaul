using System.Numerics;
namespace ERRFO;

// Horizontal course + commanded climb gradient. No teleport, velocity edits
// or simulated refills. On a miss, extend on the previous heading before turning.
internal struct AircraftSupplyPath
{
    private Vector3 leg;
    private bool extending;
    internal readonly bool Extending=>extending;
    internal Vector3 Step(Vector3 pos,Vector3 velocity,Vector3 gate,Func<Vector3,float> ground)
    {
        float speed=Math.Clamp(velocity.Length(),50f,240f);
        velocity.Y=0;
        var forward=velocity.LengthSquared()>1?Vector3.Normalize(velocity):Vector3.UnitZ;
        var offset=gate-pos;
        offset.Y=0;
        float range=offset.Length();
        var inbound=range>1?offset/range:forward;
        float cosine=Vector3.Dot(inbound,forward);
        float ahead=speed*2.6f;
        float height=pos.Y-gate.Y;
        if(extending && range>Math.Max(speed*9,Math.Min(3200,Math.Max(0,height)*4+ahead)))
            extending=false;
        if(!extending && range<speed*3.5f &&
            (cosine<.72f || height>range*.28f+18f))
        {
            extending=true;
            leg=forward;
        }
        var course=extending?leg:inbound;
        // A target behind the tail can produce a vertical split-S at high
        // speed. Command a finite horizontal turn instead, even on reversal.
        if(!extending && cosine<.72f)
        {
            var right=Vector3.Cross(Vector3.UnitY,forward);
            course=Vector3.Normalize(forward+right*(Vector3.Dot(inbound,right)<0?-1:1));
        }
        bool final=!extending && cosine>.88f;
        float slope=final?Math.Clamp(-height/Math.Max(range-speed*.65f,speed*.8f),-.23f,.28f)
            : Math.Clamp((gate.Y+75-pos.Y)/Math.Max(250,ahead),-.12f,.28f);
        // Look down the actual velocity as well as down the requested course.
        // During the final pass level out before the gate, never dive back at it.
        float safe=final?Math.Clamp((range-speed)*.065f,8,65):60;
        for(int i=0;i<=10;i++)
        {
            float d=ahead*i/10;
            float floor=ground(pos+forward*d);
            if(i>0 && !extending && cosine<.995f)floor=Math.Max(floor,ground(pos+course*d));
            float clearance=final?Math.Clamp(safe-d*.065f,8,65):safe;
            slope=Math.Max(slope,(floor+clearance-pos.Y)/Math.Max(speed*.7f,d));
        }
        course.Y=Math.Clamp(slope,-.23f,.72f);
        return course;
    }
}
