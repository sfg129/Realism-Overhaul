using V = System.Numerics.Vector3;

namespace ERRFO;

// RO game flight profiles. WT 2.63.0.21 rocketGuns fields, independent of
// supply aliases, native damage calibers and the legacy mass_grains field.
internal sealed class AirRocketProfile
{
    internal const float Step=.05f;
    internal readonly string Id;
    internal readonly float TableSpeed,DragScale;
    internal readonly float[] Boost,MassScale;
    internal readonly int BurnSteps;
    internal static readonly AirRocketProfile Ros=new("er2_air_rs82_he",350,6.8,5.73,.70,3050,350,82,.021,1.16);
    internal static readonly AirRocketProfile Rbs=new("er2_air_rbs82_ap",360,15,12.5,1,5000,360,82,.021,1);
    internal static readonly AirRocketProfile Hvar=new("er2_air_hvar127_ap",400,62.8,51.1,1.15,20250,403,127,.018,1.1);
    internal static readonly AirRocketProfile Rp3=new("er2_air_rp3_sap83",260,43.1,37.42,1.5,7040,260,152,.016,1.2);
    internal static readonly AirRocketProfile M8=new("er2_air_m8_he",260,17.28,15.17,.2,23000,260,114,.012,1.1);
    internal static readonly AirRocketProfile Wfr=new("RP-3Rocket",320,112,91,.9,37000,320,214,.067,1);
    internal static AirRocketProfile? For(string? id)=>id switch {
        "er2_air_rs82_he"=>Ros, "er2_air_rbs82_ap"=>Rbs, "er2_air_hvar127_ap"=>Hvar,
        "er2_air_rp3_sap83"=>Rp3, "er2_air_m8_he"=>M8, "RP-3Rocket"=>Wfr, _=>null
    };

    private AirRocketProfile(string id,float table,double mass,double end,double burn,double force,
        double maxSpeed,double diameter,double cx,double cxK)
    {
        Id=id; TableSpeed=table;
        // Empirical RO drag relative to the RBS game velocity samples.
        DragScale=(float)(cxK*(cx/.021)*(diameter/82)*(diameter/82)*12.5/end);
        BurnSteps=(int)Math.Round(burn*20);
        if(Math.Abs(BurnSteps/20d-burn)>1e-6)throw new InvalidDataException(id);
        Boost=new float[BurnSteps*2+1]; MassScale=new float[Boost.Length];
        // Normalize the boost budget to the smaller of the integrated
        // thrust and the game's speed field. Never cap the carrier velocity.
        double impulse=force*burn*Math.Log(mass/end)/(mass-end);
        double scale=Math.Min(1,maxSpeed/impulse);
        for(int i=0;i<Boost.Length;i++){
            double m=mass+(end-mass)*i/(Boost.Length-1);
            Boost[i]=(float)(scale*force/m);
            MassScale[i]=(float)(end/m);
        }
    }

    // Preserve the RO 60 mm reference and angle ratios. WT RBS-82 uses
    // penetrationBySpeed, a 451 m/s reference sample and a 1.43 speed exponent.
    internal static float RbsDirect(float speed)=>60f*MathF.Pow(MathF.Max(0,speed)/451f,1.43f);
}

internal sealed class AirRocketPath
{
    internal readonly record struct Node(V Offset,V Velocity);
    // A flight stores only nodes it has actually reached. Constant-time
    // lookups also serve backwards queries and repeated sub-frame hit tests.
    private readonly Node[] nodes=new Node[1201];
    private AirRocketProfile profile=null!;
    private V axis,gravity;
    private int poweredSteps;
    internal bool Powered(float age)=>age>=0 && age<poweredSteps/20f;
    internal int Steps {get;private set;}
    internal void Reset(AirRocketProfile spec,V native,V carrier,float g,bool reflected)
    {
        profile=spec;Steps=0;
        gravity=new V(0,-g,0);
        // Native velocity already contains dispersion and the difficulty multiplier.
        axis=native/spec.TableSpeed;
        poweredSteps=reflected?0:spec.BurnSteps;
        nodes[0]=new(default,reflected?native:carrier);
    }
    private V Accel(V v,int i)
    {
        float speed=v.Length();
        // RO approximation to the two observed post-burn RBS ranges.
        float drag=(.000109f+.000057f*Math.Clamp((speed-325f)/35f,0f,1f))*profile.DragScale;
        return i<0 ? gravity-v*(speed*drag)
            : gravity+axis*profile.Boost[i]-v*(speed*drag*profile.MassScale[i]);
    }
    private Node Advance(Node a,int step)
    {
        const float dt=AirRocketProfile.Step;
        int k=step<poweredSteps?2*step:-1;
        int mid=k<0?-1:k+1,end=k<0?-1:k+2;
        V v=a.Velocity;
        V a1=Accel(v,k),a2=Accel(v+a1*(dt*.5f),mid),a3=Accel(v+a2*(dt*.5f),mid),a4=Accel(v+a3*dt,end);
        return new(a.Offset+v*dt+(a1+a2+a3)*(dt*dt/6),v+(a1+2*(a2+a3)+a4)*(dt/6));
    }
    internal Node Sample(float t)
    {
        float f=t>0?Math.Min(t,60)*20:0;
        int i=(int)f;
        float u=f-i;
        int n=u==0?i:i+1;
        while(Steps<n){nodes[Steps+1]=Advance(nodes[Steps],Steps); Steps++;}
        var a=nodes[i];if(u==0)return a;
        var b=nodes[i+1];
        const float dt=AirRocketProfile.Step;
        V dx=b.Offset-a.Offset;
        float v=1-u;
        return new(a.Offset+dx*(u*u*(3-2*u))+(a.Velocity*v-b.Velocity*u)*(dt*u*v),
            dx*(6*u*v/dt)+a.Velocity*(v*(1-3*u))+b.Velocity*(u*(3*u-2)));
    }
}
