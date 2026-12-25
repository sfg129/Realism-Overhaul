using V=System.Numerics.Vector3;

namespace ERRFO;

// World frame for free flight, local muzzle frame for aiming, target frame
// only for kinetic damage. Do not integrate the carrier as a separate offset.
internal static class AirGunMotion
{
    internal static V Launch(V muzzle,V carrier)=>muzzle+carrier;
    internal static V Impact(V projectile,V target)=>projectile-target;

    // Constant target motion over a short lead. A single RK4 pass gives both
    // the time derivative and the transverse response to a change of direction.
    internal static bool Intercept(V delta,V target,V carrier,float speed,double drag,double gravity,
        out V direction,out float time)
    {
        direction=default;time=0;
        float range=delta.Length();
        if(!(range>=1 && range<=10000 && speed>0 && speed<10000 &&
             drag>=0 && drag<=.1 && gravity>=0 && gravity<=200))return false;
        V relative=target-carrier;
        float along=V.Dot(relative,delta)/range;
        float closing=MathF.Sqrt(Math.Max(0,speed*speed-relative.LengthSquared()+along*along))-along;
        if(!(closing>1))return false;
        float t=range/closing;
        V aim=V.Normalize(delta+relative*t);
        for(int i=0;i<7;i++)
        {
            if(!(t>0 && t<=10))return false;
            V world=Launch(aim*speed,carrier);
            double horizontal=Math.Sqrt((double)world.X*world.X+(double)world.Z*world.Z);
            if(!float.IsFinite(world.LengthSquared()))return false;
            var s=new DragNode(0,0,0,horizontal,world.Y);
            // The steering solve need not populate the live flight path cache.
            int steps=Math.Clamp((int)Math.Ceiling(t*Math.Max(6,drag*world.Length()*10)),1,96);
            for(int j=0;j<steps;j++)s=DragFlightPath.Integrate(s,(double)t/steps,drag,gravity);
            float travel=horizontal>1e-5?(float)(s.X/horizontal):t;
            float retained=horizontal>1e-5?(float)(s.U/horizontal):1;
            var error=delta+target*t-new V(world.X*travel,(float)s.Y,world.Z*travel);
            if(error.LengthSquared()<.0004f){direction=aim;time=t;return true;}
            var approach=new V(world.X*retained,(float)s.V,world.Z*retained)-target;
            float rate=V.Dot(approach,aim);
            if(!(rate>1 && travel>0))return false;
            float dt=Math.Clamp(V.Dot(error,aim)/rate,-.5f*t,t);
            aim=V.Normalize(aim+(error-approach*dt)/(speed*travel));
            t+=dt;
        }
        return false;
    }
}
