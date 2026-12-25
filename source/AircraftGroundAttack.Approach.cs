using UnityEngine;
using V=System.Numerics.Vector3;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    // Rotate the staging point around the contact, keeping both its height
    // and horizontal stand-off. Do not chase a moving waypoint during setup.
    internal static V Approach(V start,V forward,V goal,V original,Func<V,float> terrain)
    {
        V radial=original-goal;radial.Y=0;
        float radius=radial.Length();
        if(!(radius>1 && float.IsFinite(radius)))return original;
        forward.Y=0;
        if(forward.LengthSquared()<.001f)return original;
        forward=V.Normalize(forward);
        V best=original;
        float score=float.NegativeInfinity;
        for(int i=0;i<24;i++)
        {
            float angle=i*(MathF.PI/12);
            var point=i==0?original:new V(goal.X+radial.X*MathF.Cos(angle)-radial.Z*MathF.Sin(angle),
                original.Y,goal.Z+radial.Z*MathF.Cos(angle)+radial.X*MathF.Sin(angle));
            var delta=point-start;
            float rise=delta.Y;delta.Y=0;
            float run=delta.Length();
            if(!(run>1))continue;
            float ahead=V.Dot(delta,forward)/run;
            // Aim for a sustainable straight climb. Avoid looping back for
            // a point inside the turn radius or directly overhead.
            float steep=Math.Max(0,Math.Abs(rise)/run-.52f);
            float rank=ahead-4*steep-.00032f*run-.00025f*V.Distance(point,original);
            if(rank<=score)continue;
            bool clear=true;
            for(int j=1;j<=6;j++)
            {
                var sample=V.Lerp(start,point,j/6f);
                if(!(sample.Y>terrain(sample)+65)){clear=false;break;}
            }
            if(!clear)continue;
            if(i==0 && ahead>.75f && steep==0)return original;
            best=point;score=rank;
        }
        return best;
    }

    private static void PrepareApproach(AIPlane ai,Spottable target,Pass pass)
    {
        var tr=ai.veh.transform;
        var old=N(ai.flyTargetPosition);
        var next=Approach(N(tr.position),N(tr.forward),N(target.GetCenterOfUnit()),old,
            static p=>ResourcesManager.GetTerrainHeght(U(p)));
        if(next==old)return;
        Observe(ai,"approach-original",pass);
        ai.flyTargetPosition=U(next);
    }
}
