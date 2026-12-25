using System.Numerics;

namespace ERRFO;

// Constant-velocity closest approach for the air lock and nearby traffic.
// Latch the escape heading, not a new relative turn every frame.
internal static class AircraftSeparation
{
    internal static float Threat(Vector3 offset,Vector3 velocity)
    {
        float vv=velocity.LengthSquared();
        float t=vv>1 ? -Vector3.Dot(offset,velocity)/vv : -1;
        if(t is >0 and <=2.6f && (offset+t*velocity).LengthSquared()<38*38)return t;
        // Also separate nearly co-moving aircraft at wingspan distance.
        if(offset.LengthSquared()<22*22 && vv<12*12 && Vector3.Dot(offset,velocity)<=0)return .5f;
        return float.PositiveInfinity;
    }

    internal struct Pass
    {
        private IntPtr opponent;
        private float until;
        private Vector3 course;

        // Estimate the smaller separation along a short turn in each direction.
        // Only run this on entry. The other pilot may hold the original course.
        private static float Clearance(Vector3 offset,Vector3 relative,Vector3 forward,
            Vector3 right,float speed,float side)
        {
            float best=offset.LengthSquared();
            // Half-second chords at a representative 20 degrees/s, capped at 50.
            float sin=.087156f,cos=.996195f;
            for(int i=0;i<7;i++)
            {
                var step=(relative+speed*((1-cos)*forward-(side*sin)*right))*.5f;
                float fraction=Math.Clamp(-Vector3.Dot(offset,step)/Math.Max(1e-5f,step.LengthSquared()),0,1);
                best=Math.Min(best,(offset+step*fraction).LengthSquared());
                offset+=step;
                if(i<4)(sin,cos)=(sin*.984808f+cos*.173648f,cos*.984808f-sin*.173648f);
                else (sin,cos)=(.766044f,.642788f);
            }
            return best;
        }

        internal bool Guide(IntPtr target,float now,Vector3 forward,Vector3 offset,
            Vector3 relativeVelocity,out Vector3 heading,float speed,bool ally=false)
        {
            heading=default;
            float vv=relativeVelocity.LengthSquared(),rr=offset.LengthSquared();
            if(!float.IsFinite(vv+rr+forward.LengthSquared()+speed) || forward.LengthSquared()<.25f)
            {this=default;return false;}
            if(target!=opponent || now>=until)this=default;
            float t=vv>1f ? -Vector3.Dot(offset,relativeVelocity)/vv : -1;
            var miss=offset+relativeVelocity*t;
            bool risk=t>0 && t<=2.6f && miss.LengthSquared()<38f*38f;
            if(ally && !risk && float.IsFinite(Threat(offset,relativeVelocity)))
            {risk=true;t=.5f;}
            if(risk)
            {
                if(opponent==IntPtr.Zero)
                {
                    var horizontal=new Vector3(forward.X,0,forward.Z);
                    var right=horizontal.LengthSquared()>.001f
                        ? Vector3.Normalize(Vector3.Cross(Vector3.UnitY,horizontal))
                        : Vector3.UnitX;
                    float leftRoom=Clearance(offset,relativeVelocity,horizontal,right,speed,-1);
                    float rightRoom=Clearance(offset,relativeVelocity,horizontal,right,speed,1);
                    // Break right on a symmetric head-on pass. When overtaken
                    // from behind, favour the opposite side to the pursuer.
                    float side=Math.Abs(leftRoom-rightRoom)<4f
                        ? (Vector3.Dot(offset,forward)<0 ? -1f : 1f)
                        : (leftRoom>rightRoom ? -1f : 1f);
                    // Near reciprocal courses must agree on a passing side.
                    // Independent optimum turns can otherwise mirror each other.
                    if(Vector3.Dot(relativeVelocity,forward)<-1.45f*speed &&
                       Math.Abs(Vector3.Dot(relativeVelocity,right))<.42f*MathF.Sqrt(vv))
                        side=Vector3.Dot(miss,right)>3f ? -1f : 1f;
                    if(ally && vv<12*12 && rr<22*22 && Math.Abs(Vector3.Dot(offset,right))>.1f)
                        side=Vector3.Dot(offset,right)>0?-1:1;
                    course=horizontal+right*(side*1.15f);
                    course.Y=Math.Max(0,forward.Y)*.75f+.12f;
                    course=Vector3.Normalize(course);
                    opponent=target;
                }
                until=Math.Max(until,now+Math.Clamp(t+.35f,.8f,2.9f));
            }
            if(opponent==IntPtr.Zero)return false;
            heading=course;
            return true;
        }
    }
}


