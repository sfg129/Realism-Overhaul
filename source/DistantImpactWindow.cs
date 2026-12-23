namespace ERRFO;

// Assigned once during launch; never retain a plane, gun or shooter on a projectile.
internal readonly record struct AirImpactSource(bool Eligible, bool Light, bool Pilot)
{
    // Identity only. Blast protection must survive seat changes, delayed
    // fuses and disabled effect throttling, regardless of aircraft model.
    internal IntPtr LaunchPlane { get; init; } = IntPtr.Zero;
    internal bool Limit => Eligible && !Pilot;
    internal static AirImpactSource For(float caliber,bool pilot)
        => caliber>0 && caliber<=23 ? new(true,caliber<20,pilot) : default;
}

internal sealed class DistantImpactWindow
{
    private readonly record struct Entry(string Bundle,string Effect,bool Water,bool Blast,float X,float Y,float Z,double Time);
    private readonly Entry[] entries=new Entry[512];
    private int count,next;
    private double last;
    internal void Clear(){Array.Clear(entries);count=next=0;last=0;}
    internal static bool Distant(float squared)=>float.IsFinite(squared)&&squared>2500f;
    // Anchor the window on the last effect actually admitted, never a suppressed request.
    internal bool Admit(string bundle,string effect,bool water,bool blast,float x,float y,float z,double now)
    {
        if(string.IsNullOrEmpty(effect)||!double.IsFinite(now)||!float.IsFinite(x)||!float.IsFinite(y)||!float.IsFinite(z))return true;
        if(now<last)Clear();
        last=now;
        for(int i=1;i<=count;i++)
        {
            ref readonly var e=ref entries[(next-i)&(entries.Length-1)];
            if(now>=e.Time+.2)break;
            if(e.Water!=water||e.Blast!=blast||e.Bundle!=bundle||e.Effect!=effect)continue;
            float dx=x-e.X,dy=y-e.Y,dz=z-e.Z;
            if(dx*dx+dy*dy+dz*dz<=100f)return false;
        }
        entries[next]=new(bundle,effect,water,blast,x,y,z,now);
        next=(next+1)&(entries.Length-1);
        if(count<entries.Length)count++;
        return true;
    }
}


