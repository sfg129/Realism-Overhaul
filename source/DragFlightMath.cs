namespace ERRFO;

// CLR-only, local coordinates. Cached 50 ms RK4 intervals with Hermite sampling.
// No Unity calls, arrays or allocations in integration/sampling. The optional
// drag coefficient is a test approximation, not WT's unavailable Mach curve.
internal readonly record struct DragNode(double T,double X,double Y,double U,double V);

internal sealed class DragFlightPath
{
    internal const double StepSeconds=.05,MaximumSeconds=60;
    private readonly DragNode[] anchors=new DragNode[16];
    private int anchorCount;
    private DragNode previous,left,right,lastSample;
    private double lastTime=double.NaN;
    private double drag,gravity;
    internal int IntegratedSteps{get;private set;}
    internal void Reset(double horizontalSpeed,double verticalSpeed,double downwardGravity,double k)
    {
        if(!double.IsFinite(horizontalSpeed)||!double.IsFinite(verticalSpeed)||!double.IsFinite(downwardGravity)
            ||!double.IsFinite(k)||horizontalSpeed<0||downwardGravity<0||k<0||k>.1)
            throw new ArgumentOutOfRangeException(nameof(k));
        lastTime=double.NaN;drag=k;gravity=downwardGravity;anchorCount=1;
        anchors[0]=left=right=previous=new(0,0,0,horizontalSpeed,verticalSpeed);IntegratedSteps=0;
    }
    private static void Accel(double u,double v,double k,double g,out double au,out double av)
    {double r=k*Math.Sqrt(u*u+v*v);au=-r*u;av=-g-r*v;}
    internal static DragNode Integrate(DragNode a,double dt,double k,double g)
    {
        Accel(a.U,a.V,k,g,out double u1,out double v1);
        double u2p=a.U+u1*dt*.5,v2p=a.V+v1*dt*.5;
        Accel(u2p,v2p,k,g,out double u2,out double v2);
        double u3p=a.U+u2*dt*.5,v3p=a.V+v2*dt*.5;
        Accel(u3p,v3p,k,g,out double u3,out double v3);
        double u4p=a.U+u3*dt,v4p=a.V+v3*dt;
        Accel(u4p,v4p,k,g,out double u4,out double v4);
        double sixth=dt/6;
        return new(a.T+dt,a.X+(a.U+2*u2p+2*u3p+u4p)*sixth,
            a.Y+(a.V+2*v2p+2*v3p+v4p)*sixth,
            a.U+(u1+2*u2+2*u3+u4)*sixth,a.V+(v1+2*v2+2*v3+v4)*sixth);
    }
    internal static DragNode Interpolate(DragNode a,DragNode b,double time)
    {
        double dt=b.T-a.T;if(dt<=1e-12)return a with {T=time};
        double f=Math.Clamp((time-a.T)/dt,0,1),f2=f*f,f3=f2*f;
        double h10=f3-2*f2+f,h01=-2*f3+3*f2,h11=f3-f2;
        double d0=3*f2-4*f+1,d1=(-6*f2+6*f)/dt,d2=3*f2-2*f;
        double dx=b.X-a.X,dy=b.Y-a.Y;
        return new(time,a.X+a.U*h10*dt+dx*h01+b.U*h11*dt,
            a.Y+a.V*h10*dt+dy*h01+b.V*h11*dt,
            a.U*d0+dx*d1+b.U*d2,a.V*d0+dy*d1+b.V*d2);
    }
    private double Step(DragNode n)=>Math.Min(StepSeconds,.03/Math.Max(1e-12,drag*Math.Sqrt(n.U*n.U+n.V*n.V)));
    internal DragNode Sample(double time)
    {
        if(time==lastTime)return lastSample;
        var value=SampleCore(time);
        lastSample=value;lastTime=time;
        return value;
    }
    private DragNode SampleCore(double time)
    {
        if(!double.IsFinite(time)||time>MaximumSeconds)throw new ArgumentOutOfRangeException(nameof(time));
        time=Math.Max(0,time);
        if(time>=left.T&&time<=right.T)return Interpolate(left,right,time);
        if(time>=previous.T&&time<left.T)return Interpolate(previous,left,time);
        if(time<left.T)
        {
            int i=anchorCount-1;while(i>0&&anchors[i].T>time)i--;
            var a=anchors[i];
            while(a.T<time-1e-12)a=Integrate(a,Math.Min(Step(a),time-a.T),drag,gravity);
            return a;
        }
        int budget=2048;
        while(time>right.T&&budget-->0)
        {previous=left;left=right;right=Integrate(left,Step(left),drag,gravity);IntegratedSteps++;}
        if(budget<0)throw new InvalidOperationException("Flight integration budget");
        return Interpolate(left,right,time);
    }
    internal void Slow(double time,double ratio)
    {
        if(!double.IsFinite(ratio)||ratio<0||ratio>1||anchorCount>=anchors.Length||time<anchors[anchorCount-1].T-1e-8)
            throw new ArgumentOutOfRangeException(nameof(ratio));
        var s=Sample(time);s=s with {U=s.U*ratio,V=s.V*ratio};
        anchors[anchorCount++]=s;previous=left=right=s;lastTime=double.NaN;
    }
    internal static (double Angle,double Time,bool Reachable) Solve(double speed,double k,double gravity,double range,double height=0)
    {
        if(!double.IsFinite(speed)||speed<=0||!double.IsFinite(range)||range<=0||range>10000
            ||!double.IsFinite(height)||!double.IsFinite(gravity)||gravity<0||k<0)return default;
        // Aim solves run only for a changed target/zeroing cache, never per round.
        static (double Y,double T,bool Hit) At(double speed,double k,double g,double angle,double range)
        {
            double a=angle*Math.PI/180;var s=new DragNode(0,0,0,speed*Math.Cos(a),speed*Math.Sin(a));
            for(int i=0;i<2400;i++)
            {
                var n=Integrate(s,.025,k,g);
                if(n.X>=range){double f=(range-s.X)/(n.X-s.X);return(s.Y+(n.Y-s.Y)*f,s.T+.025*f,true);}
                if(n.U<.001||n.T>MaximumSeconds)break;s=n;
            }
            return default;
        }
        double lo=Math.Atan2(height,range)*180/Math.PI;
        double hi=Math.Min(89.5,Math.Max(45,lo+5));var high=At(speed,k,gravity,hi,range);
        if(!high.Hit||high.Y<height)return default;
        // Safeguarded Newton with the straight-flight angular sensitivity.
        // It converges in a few trajectories at normal combat ranges; the
        // bracket and bounded bisection retain safety near the range limit.
        double angle=lo,time=0;
        for(int i=0;i<26;i++)
        {
            var p=At(speed,k,gravity,angle,range);
            if(p.Hit&&Math.Abs(p.Y-height)<.0001)return(angle,p.T,true);
            if(!p.Hit||p.Y<height)lo=angle;else{hi=angle;time=p.T;}
            double c=Math.Cos(angle*Math.PI/180);
            double next=angle-(p.Y-height)*c*c*180/(range*Math.PI);
            angle=i<12&&p.Hit&&next>lo&&next<hi?next:(lo+hi)*.5;
            if(hi-lo<.000001)return((lo+hi)*.5,time,true);
        }
        return default;
    }
}
