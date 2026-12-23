namespace ERRFO;

// Continuous, local foot placement only. Never rotates the gun or camera and
// never changes the operating/cover animation. All distances are hull metres.
internal static class RearDeckMotion
{
    private static readonly RearDeckGeometry.Point[] slideDirections=MakeDirections();
    private static RearDeckGeometry.Point[] MakeDirections()
    {
        var points=new RearDeckGeometry.Point[72];
        for(int i=0;i<points.Length;i++)
        {float a=i*MathF.PI/36;points[i]=new(MathF.Sin(a),MathF.Cos(a));}
        return points;
    }
    private static float Distance(RearDeckGeometry.Point a,RearDeckGeometry.Point b)
        =>MathF.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Z-b.Z)*(a.Z-b.Z));
    private static RearDeckGeometry.Point Lerp(RearDeckGeometry.Point a,RearDeckGeometry.Point b,float t)
        =>new(a.X+(b.X-a.X)*t,a.Z+(b.Z-a.Z)*t);
    private static bool Segment(RearDeckGeometry.Layout layout,float yaw,RearDeckGeometry.Point a,RearDeckGeometry.Point b,RearDeckGeometry.M10Hands hands)
    {
        int count=Math.Max(1,(int)MathF.Ceiling(Distance(a,b)/.035f));
        for(int i=0;i<=count;i++)
            if(!RearDeckGeometry.FixedStation(layout,yaw,Lerp(a,b,(float)i/count),out _,hands))return false;
        return true;
    }
    internal static bool Walk(RearDeckGeometry.Layout layout,float yaw,RearDeckGeometry.Point foot,float desired,float maxAngle,out RearDeckGeometry.Position next,RearDeckGeometry.M10Hands hands=default)
    {
        next=default;
        if(maxAngle<=0||!RearDeckGeometry.FixedStation(layout,yaw,foot,out float centre,hands))return false;
        float delta=RearDeckGeometry.Delta(centre,desired);
        if(MathF.Abs(delta)<.04f)return false;
        var pivot=RearDeckGeometry.Rotate(RearDeckGeometry.Pivot(layout),yaw);
        float radius=Distance(pivot,foot),maxMove=maxAngle/90*.85f;
        // Look a little beyond this frame so an inward/outward step can unlock
        // the angular path. The old fixed-radius arc deadlocked at deck edges.
        float look=Math.Clamp(delta,-8,8);
        for(int attempt=0;attempt<6;attempt++,look*=.5f)
        {
            float nearest=float.MaxValue;RearDeckGeometry.Position goal=default;bool found=false;
            for(int n=0;n<15;n++)
            {
                float reach=radius+(n==0?0:((n+1)/2)*.05f*(n%2==1?-1:1));
                if(reach<RearDeckGeometry.MinimumStanceDistance(layout)||(!RearDeckGeometry.M10(layout)&&reach>RearDeckGeometry.MaxReach(layout)))continue;
                if(!RearDeckGeometry.Candidate(layout,yaw,centre+look,reach,out var p,hands:hands))continue;
                float distance=Distance(foot,p.Foot);
                if(distance>=nearest||!Segment(layout,yaw,foot,p.Foot,hands))continue;
                nearest=distance;goal=p;found=true;
            }
            if(!found)continue;
            var step=Lerp(foot,goal.Foot,Math.Min(1,maxMove/Math.Max(nearest,.00001f)));
            if(!RearDeckGeometry.FixedStation(layout,yaw,step,out float facing,hands))continue;
            next=new(facing,Distance(pivot,step),step);return true;
        }
        bool slid=Slide(layout,yaw,foot,desired,maxMove,out next,hands);
        return slid;
    }
    // The polar search above quantizes radius by 5cm. Near a deck edge or
    // counterweight its whole candidate ring can miss an open centimetre-wide
    // route. Test continuous short hull-local steps as a bounded fallback.
    // Feet alone move: no gun/camera correction, animation or cross-deck jump.
    private static bool Slide(RearDeckGeometry.Layout layout,float yaw,RearDeckGeometry.Point foot,
        float desired,float maxMove,out RearDeckGeometry.Position next,RearDeckGeometry.M10Hands hands=default)
    {
        next=default;
        if(!RearDeckGeometry.FixedStation(layout,yaw,foot,out float centre,hands))return false;
        float error=MathF.Abs(RearDeckGeometry.Delta(centre,desired));
        float step=Math.Min(.01f,maxMove),best=.0001f;
        bool found=false;
        for(int scale=0;scale<3&&!found;scale++,step*=.5f)
        for(int i=0;i<slideDirections.Length;i++)
        {
            var direction=slideDirections[i];
            var q=new RearDeckGeometry.Point(foot.X+direction.X*step,foot.Z+direction.Z*step);
            if(!RearDeckGeometry.FixedStation(layout,yaw,q,out float facing,hands))continue;
            float progress=error-MathF.Abs(RearDeckGeometry.Delta(facing,desired));
            if(progress<=best||!Segment(layout,yaw,foot,q,hands))continue;
            best=progress;found=true;
            next=new(facing,Distance(RearDeckGeometry.Rotate(RearDeckGeometry.Pivot(layout),yaw),q),q);
        }
        return found;
    }
    internal static bool Evade(RearDeckGeometry.Layout layout,float previousYaw,float yaw,float future,
        RearDeckGeometry.Point foot,float maxMove,out RearDeckGeometry.Position next,RearDeckGeometry.M10Hands hands=default)
    {
        next=default;if(maxMove<=0)return false;
        bool valid=RearDeckGeometry.FixedStation(layout,yaw,foot,out _,hands);
        if(!valid&&!RearDeckGeometry.FixedStation(layout,previousYaw,foot,out _,hands))return false;
        float best=float.MaxValue;bool found=false;
        // Both the destination and the swept path must stay within reach.
        for(int ring=1;ring<=4;ring++)for(int direction=0;direction<16;direction++)
        {
            float a=direction*MathF.PI/8,r=ring*.05f;
            var goal=new RearDeckGeometry.Point(foot.X+MathF.Sin(a)*r,foot.Z+MathF.Cos(a)*r);
            if(!RearDeckGeometry.FixedStation(layout,yaw,goal,out _,hands))continue;
            bool futureSafe=RearDeckGeometry.FixedStation(layout,future,goal,out _,hands);
            var step=Lerp(foot,goal,Math.Min(1,maxMove/r));
            if(!RearDeckGeometry.FixedStation(layout,yaw,step,out float facing,hands))continue;
            bool swept=true;
            for(int i=1;i<=4;i++)
            {
                float t=i*.25f;float angle=previousYaw+RearDeckGeometry.Delta(previousYaw,yaw)*t;
                var point=Lerp(foot,step,t);
                if(!RearDeckGeometry.FixedStation(layout,angle,point,out _,hands))
                {swept=false;break;}
            }
            if(!swept)continue;
            float score=(futureSafe?0:1)+r+Distance(step,RearDeckGeometry.Rotate(RearDeckGeometry.Pivot(layout),yaw))*.001f;
            if(score>=best)continue;
            best=score;found=true;
            next=new(facing,Distance(step,RearDeckGeometry.Rotate(RearDeckGeometry.Pivot(layout),yaw)),step);
        }
        return found;
    }
}
