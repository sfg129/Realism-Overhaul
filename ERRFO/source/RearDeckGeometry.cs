namespace ERRFO;

// Hull-local metres, referenced to the main turret's neutral position.
// Turret outlines were measured from the native mesh; the rear deck is deliberately
// narrower than the mudguards. No standing positions ahead of the turret are admitted.
internal static class RearDeckGeometry
{
    internal enum Layout { T23, Howitzer, Jumbo, M10Early, M10Mid, M10Late, M36, StuartCupola, StuartFlat, StuartSide, StuartFold }
    internal readonly record struct Point(float X,float Z);
    internal readonly record struct Position(float Yaw,float Distance,Point Foot);
    private const float BoundaryTolerance=.00002f;
    private static readonly Point[] t23={new(-1.065f,-.157f),new(-1.008f,-.421f),new(-.556f,-1.189f),new(-.433f,-1.286f),new(-.235f,-1.322f),new(.160f,-1.322f),new(.357f,-1.286f),new(.480f,-1.189f),new(.909f,-.502f),new(.952f,-.376f),new(.996f,.010f),new(.983f,.269f),new(.878f,.534f),new(.528f,1.100f),new(-.603f,1.100f),new(-.906f,.528f),new(-1.011f,.266f)};
    private static readonly Point[] howitzer={new(-1.027f,.032f),new(-1.011f,-.239f),new(-.916f,-.492f),new(-.431f,-1.068f),new(.433f,-1.068f),new(.755f,-.702f),new(.891f,-.484f),new(.992f,-.230f),new(1.027f,.032f),new(.992f,.294f),new(.891f,.537f),new(.730f,.747f),new(.488f,.961f),new(.260f,1.037f),new(-.260f,1.037f),new(-.488f,.961f),new(-.730f,.746f),new(-.891f,.537f),new(-.992f,.294f)};
    private static readonly Point[] jumbo={new(-1.0099f,-0.0000f),new(-0.9975f,-0.1844f),new(-0.9393f,-0.4564f),new(-0.8225f,-0.6803f),new(-0.6293f,-1.0397f),new(-0.5294f,-1.1978f),new(-0.5214f,-1.2066f),new(-0.4820f,-1.2462f),new(-0.4067f,-1.2949f),new(-0.2092f,-1.3309f),new(-0.0117f,-1.3398f),new(0.1857f,-1.3309f),new(0.3832f,-1.2949f),new(0.4586f,-1.2462f),new(0.4980f,-1.2066f),new(0.5060f,-1.1978f),new(0.7748f,-0.7971f),new(0.8426f,-0.6803f),new(0.9348f,-0.5104f),new(0.9778f,-0.3852f),new(1.0029f,-0.1877f),new(1.0221f,0.0012f),new(1.0091f,0.2600f),new(0.9037f,0.5246f),new(0.5537f,1.0911f),new(-0.0117f,1.1101f),new(-0.5772f,1.0911f),new(-0.8801f,0.5188f),new(-0.9844f,0.2570f)};
    // ER turret-local XZ rear outline. Include both counterweight wings.
    // Bridge only the narrow central slot, which cannot accommodate a torso.
    private static Point[] M10Shell(params Point[] rear)
    {
        var sides=new Point[]{
            new(1.1548f,-.7876f),new(1.1284f,-.4319f),new(1.0959f,-.2273f),
            new(.9211f,.4540f),new(.7906f,.9451f),new(.5902f,1.2773f),
            new(-.5902f,1.2773f),new(-.7906f,.9451f),new(-.9211f,.4540f),
            new(-1.0959f,-.2273f),new(-1.1284f,-.4319f),new(-1.1548f,-.7876f)};
        return rear.Concat(sides).ToArray();
    }
    private static readonly Point[] m10Early=M10Shell(
        new(-1.1246f,-.8023f),new(-1.2281f,-.9705f),new(-.1422f,-1.4609f),
        new(.2244f,-1.4112f),new(1.2281f,-.9705f),new(1.1246f,-.8023f));
    private static readonly Point[] m10Mid=M10Shell(
        new(-.9791f,-.8732f),new(-.9822f,-.8799f),new(-.8337f,-1.2483f),new(-.2435f,-1.5427f),
        new(.2435f,-1.5427f),new(.8337f,-1.2483f),new(.9822f,-.8799f),new(.9791f,-.8732f));
    private static readonly Point[] m10Late=M10Shell(
        new(-1.1384f,-.7956f),new(-1.1396f,-.8626f),new(-1.1337f,-.9171f),new(-.9416f,-1.2622f),
        new(-.8904f,-1.3417f),new(-.7273f,-1.6525f),new(-.6979f,-1.6795f),new(-.6598f,-1.6922f),
        new(-.0438f,-1.7289f),new(.0438f,-1.7289f),new(.6598f,-1.6922f),new(.6979f,-1.6795f),
        new(.7273f,-1.6525f),new(.8904f,-1.3417f),new(.9416f,-1.2622f),new(1.1337f,-.9171f),
        new(1.1396f,-.8626f),new(1.1384f,-.7956f));
    private static readonly Point[] m36={new(-1.0735f,0.1178f),new(-1.0538f,-0.0717f),new(-1.0317f,-0.2456f),new(-0.9859f,-0.4157f),new(-0.9370f,-0.5828f),new(-0.5255f,-1.9045f),new(-0.4944f,-1.9980f),new(-0.3642f,-2.1661f),new(-0.0436f,-2.2145f),new(0.0326f,-2.2145f),new(0.3381f,-2.1310f),new(0.3384f,-2.1309f),new(0.3645f,-2.1091f),new(0.4572f,-2.0312f),new(0.4944f,-1.9980f),new(0.5255f,-1.9045f),new(0.9370f,-0.5828f),new(0.9859f,-0.4157f),new(1.0317f,-0.2456f),new(1.0679f,-0.0656f),new(1.0735f,0.1178f),new(1.0474f,0.3323f),new(1.0021f,0.4420f),new(0.9339f,0.5535f),new(0.5902f,1.0376f),new(-0.0000f,1.1198f),new(-0.5902f,1.0376f),new(-0.9339f,0.5535f),new(-1.0203f,0.3893f),new(-1.0474f,0.3323f)};
    internal static bool Applies(string id)=>id is "M4A2E8 Sherman" or "M4A2E8 (Sov) Sherman" or "M4A2E8 Sherman Winter" or "M4A3 105 Sherman" or "M4A3E8 105 Sherman" or "M4A3E2 Sherman" or "M4A3E2 Sherman Winter" or "M4A3E2 76 Sherman";
    internal static bool Destroyer(string id)=>id is "M10 Wolverine" or "M10 Wolverine 1943" or "M10 Wolverine 1944" or "M10 Wolverine Winter" or "M10 Achilles" or "M36 Jackson";
    internal static bool Destroyer(Layout layout)=>layout is >=Layout.M10Early and <=Layout.M36;
    internal static bool Stuart(Layout layout)=>layout>=Layout.StuartCupola;
    internal static float MinimumStanceDistance(Layout layout)=>Stuart(layout)?.82f:.45f;
    internal static float PreferredStanceDistance(Layout layout,int index)=>Stuart(layout)
        ?index switch {0=>.93f,1=>.85f,2=>1.0f,_=>1.08f}
        :index switch {0=>.75f,1=>.85f,2=>.65f,3=>.95f,4=>1.05f,5=>1.10f,_=>1.18f};
    internal static bool ExternalStation(Layout layout)=>layout!=Layout.M36;
    internal static int SpareBelts(Layout layout,int campaignYear=0)
    {
        if(!M10(layout))return layout==Layout.M36?10:6;
        // Campaign date wins over hull/model year. The range has no campaign.
        int year=campaignYear>0?campaignYear:layout==Layout.M10Late?1944:layout==Layout.M10Mid?1943:1942;
        return year>=1944?10:year>=1943?6:4;
    }
    internal const int DestroyerDepression=6;
    internal const int InternalElevation=85,InternalDepression=10,ExternalElevation=60;
    internal static bool M10(Layout layout)=>layout is Layout.M10Early or Layout.M10Mid or Layout.M10Late;
    internal static Layout For(string id)=>id=="M36 Jackson"?Layout.M36:
        id is "M10 Wolverine" or "M10 Wolverine Winter"?Layout.M10Early:
        id=="M10 Wolverine 1943"?Layout.M10Mid:
        id is "M10 Wolverine 1944" or "M10 Achilles"?Layout.M10Late:
id.Contains("105",StringComparison.Ordinal)?Layout.Howitzer:
        id.Contains("M4A3E2",StringComparison.Ordinal)?Layout.Jumbo:Layout.T23;
    // Late Sherman firing sockets sit on the roof between/behind the hatches.
    // The separate receiver on the rear ventilator is a travel/stowage socket.
    internal static Layout For(StuartRoofLayout layout)=>(Layout)((int)Layout.StuartCupola+layout.baseIndex);
    internal static Point Pivot(Layout layout)=>layout switch {
        Layout.StuartCupola=>new(-.366f,-.713f),Layout.StuartFlat=>new(.555f,-.545f),Layout.StuartSide=>new(.755f,.020f),
        Layout.StuartFold=>new(.738f,-.301f),Layout.M36=>new(.0055f,-1.1199f),Layout.M10Early or Layout.M10Mid or Layout.M10Late=>new(0,-.9129f),Layout.Howitzer=>new(-.007f,-.746f),Layout.Jumbo=>new(.026f,-.80f),_=>new(0,-.79f)};
    internal static float MountHeight(Layout layout)=>layout==Layout.M36?.85f:Destroyer(layout)?.98f:layout==Layout.Jumbo?.957f:.93f;
    internal static bool RearSurface(Point hit,Point normal,bool onTurret,float normalY=0)
        =>(normalY>.55f && (onTurret || hit.Z< -1.02f)) ||
          (hit.Z<(onTurret?-.35f:-1.02f) && normal.Z<-.55f && -normal.Z>MathF.Abs(normal.X));
    internal static bool OnSide(Point foot,int side)=>side==0||foot.X*side>0;
    internal const float HalfStance=.15f;
    // External M10 pedestal only. The late Wolverine and Achilles share the
    // same turret mesh. Use the 1943 outline for their operator, including
    // the coarse grid and exact edge/hip corrections, not for vehicle armour.
    private static Layout Counterweight(Layout layout)=>layout==Layout.M10Late?Layout.M10Mid:layout;
    private const float HandSwing=35;
    internal static float MaxReach(Layout layout)=>Destroyer(layout)?DestroyerReach:1.10f;
    internal static float ClampHandYaw(Layout layout,float centre,float desired)
        =>M10(layout)?centre+Delta(centre,desired)
            :centre+Math.Clamp(Delta(centre,desired),-HandSwing,Stuart(layout)?8:HandSwing);

    internal static Point Rotate(Point p,float deg)
    {float a=deg*(MathF.PI/180),s=MathF.Sin(a),c=MathF.Cos(a);return new(c*p.X+s*p.Z,-s*p.X+c*p.Z);}
    internal static float Delta(float a,float b)=>((b-a+540)%360+360)%360-180;
    internal static float StepAngle(float current,float target,float rate,float dt)
        =>current+Math.Clamp(Delta(current,target),-Math.Max(0,rate*dt),Math.Max(0,rate*dt));
    internal static bool AimLimit(Layout layout,float turretYaw,Point foot,float desired,out float limited,M10Hands hands=default)
    {
        limited=desired;
        if(!FixedStation(layout,turretYaw,foot,out float centre,hands))return false;
        // Limit only the requested yaw. Native ApplyRotation remains the sole
        // writer of actual barrel angles. The operator can follow gradually,
        // but cannot point the weapon back into their own standing position.
        // Feet may stop at the walking edge while hands still reach the grips.
        // Do not validate a fictitious new foot for each requested gun angle.
        limited=ClampHandYaw(layout,centre,desired);
        if(M10(layout))return hands.Rig.Limit(layout,turretYaw,foot,centre,limited,out limited);
        return true;
    }
    // Work in the planted chair frame. The same hip correction as the IK
    // pose runs before testing either arm. No world bearing or reference
    // screenshot is a mechanical stop. Steering tests the actual grips.
    // Recoil can retain a valid horizontal bearing at high elevation.
    internal readonly record struct M10Hands(Point Left,Point Right,float HalfWidth,float LeftArm,float RightArm,
        float LeftY=.0228f,float RightY=.0165f,float Rise=.43f,float Floor=.43f)
    {
        internal static readonly M10Hands Standard=new(new(-.1107f,-.4865f),new(.1118f,-.4924f),.18f,.52f,.52f);
        internal M10Hands Rig=>LeftArm>0?this:Standard;
        private static bool Held(Point hand,float x,Point shoulder,float y,float arm)
        {
            float dx=hand.X-shoulder.X-x,dz=hand.Z-shoulder.Z,reach=arm*.97f;
            return dx*dx+dz*dz+y*y<=reach*reach;
        }
        internal bool Fits(Layout layout,float yaw,Point foot,float centre,float distance,float angle,float pitch=0)
        {
            float a=Delta(centre,angle),radians=pitch*(MathF.PI/180);
            float sn=MathF.Sin(radians),cs=MathF.Cos(radians);
            var l=Rotate(new(Left.X,Left.Z*cs+LeftY*sn),a);
            var r=Rotate(new(Right.X,Right.Z*cs+RightY*sn),a);
            l=new(l.X,l.Z+distance);r=new(r.X,r.Z+distance);
            float bearing=MountHeight(layout)+.35f-Floor;
            float ly=bearing+LeftY*cs-Left.Z*sn,ry=bearing+RightY*cs-Right.Z*sn;
            float ox=(l.X+r.X)*.5f,oz=(l.Z+r.Z)*.5f;
            var lean=new Point(Math.Clamp(ox*.3f,-.08f,.08f),Math.Clamp((oz-.42f)*.6f,-.04f,.12f));
            var hip=M10OperatingOffset(layout,yaw,foot,centre,lean,0,out float bend);
            float dx=ox-hip.X,dz=Math.Max(0,oz-hip.Z);
            float tilt=Math.Clamp((MathF.Sqrt(dx*dx+dz*dz)-.40f)*100,0,Math.Min(bend,32))*(MathF.PI/180);
            float hipY=Math.Clamp((ly+ry)*.5f-.45f,.50f,.63f);
            // The animated spine bends above the pelvis, not at the boots.
            float shoulderY=hipY+Rise-.35f*(1-MathF.Cos(tilt));
            var shoulder=new Point(hip.X,hip.Z+.35f*MathF.Sin(tilt));
            return Held(l,-HalfWidth,shoulder,ly-shoulderY,LeftArm)&&Held(r,HalfWidth,shoulder,ry-shoulderY,RightArm);
        }
        internal bool CanHold(Layout layout,float yaw,Point foot,float centre,float angle,float pitch)
            =>Limit(layout,yaw,foot,centre,angle,out float end,pitch)&&MathF.Abs(Delta(end,angle))<=.002f;
        internal bool RecoilLimit(Layout layout,float yaw,Point foot,float centre,float goal,out float limited,float pitch)
        {
            // The lowered spade grips can pass below the kneeling arm envelope.
            // Retain the planted station's horizontal arc for recoil.
            // Also preserve any extra bearing actually reachable at this pitch.
            if(pitch>=0 || !M10(layout))return Limit(layout,yaw,foot,centre,goal,out limited,pitch);
            if(!Limit(layout,yaw,foot,centre,goal,out limited))return false;
            float error=MathF.Abs(Delta(limited,goal));
            if(error>.001f && Limit(layout,yaw,foot,centre,goal,out float raised,pitch)
                && MathF.Abs(Delta(raised,goal))<error)limited=raised;
            return true;
        }
        internal bool Limit(Layout layout,float yaw,Point foot,float centre,float goal,out float limited,float pitch=0)
        {
            var pivot=Rotate(Pivot(layout),yaw);
            float x=pivot.X-foot.X,z=pivot.Z-foot.Z,distance=MathF.Sqrt(x*x+z*z);
            limited=centre;
            if(!Fits(layout,yaw,foot,centre,distance,centre,pitch))return false;
            float delta=Delta(centre,goal);
            // Stay on the connected arc through the current stance, including
            // across +/-180. Stop at the first unreachable wrist, then refine.
            const float increment=2;
            int steps=(int)MathF.Ceiling(MathF.Abs(delta)/increment);
            for(int i=1;i<=steps;i++)
            {
                float angle=centre+MathF.CopySign(MathF.Min(MathF.Abs(delta),i*increment),delta);
                if(Fits(layout,yaw,foot,centre,distance,angle,pitch)){limited=angle;continue;}
                for(int j=0;j<10;j++)
                {
                    float test=(limited+angle)*.5f;
                    if(Fits(layout,yaw,foot,centre,distance,test,pitch))limited=test;
                    else angle=test;
                }
                break;
            }
            return true;
        }
    }
    internal static bool Walk(Layout layout,float turretYaw,Point foot,float desired,float maxStep,out Position next,M10Hands hands=default)
    {
        return RearDeckMotion.Walk(layout,turretYaw,foot,desired,maxStep,out next,hands);
    }

    internal const float DestroyerReach=1.20f;
    private const float TorsoMargin=.16f;
    internal static bool FixedStation(Layout layout,float turretYaw,Point foot,out float centre,M10Hands hands=default)
    {
        var pivot=Rotate(Pivot(layout),turretYaw);
        float dx=pivot.X-foot.X,dz=pivot.Z-foot.Z;
        float distance=MathF.Sqrt(dx*dx+dz*dz);
        centre=Delta(turretYaw,MathF.Atan2(dx,dz)*180/MathF.PI);
        // Validate the actual foot instead of rebuilding it from yaw/radius.
        // Tiny transform-rounding noise must not turn a valid edge into an exit.
        return distance>=MinimumStanceDistance(layout)-BoundaryTolerance && (M10(layout)||distance<=MaxReach(layout))
            && ClearFootCore(layout,turretYaw,foot,BoundaryTolerance,
                M10(layout)?HalfStance*MathF.Abs(dz/distance):0)
            && (!M10(layout)||hands.Rig.Fits(layout,turretYaw,foot,centre,distance,centre));
    }
    // Clamp along the continuous arc from the last valid yaw, rather than moving
    // back five degrees from a changing input on every frame.
    internal static bool ClampYaw(Layout layout,float turretYaw,float desired,float previous,float reach,out Position result,M10Hands hands=default)
    {
        if(Candidate(layout,turretYaw,desired,reach,out result,hands:hands))return true;
        // Reconstructing the accepted origin must use the same tolerance as
        // FixedStation; otherwise a valid edge can lose its entire aiming arc.
        if(!Candidate(layout,turretYaw,previous,reach,out result,BoundaryTolerance,hands))return false;
        float delta=Delta(previous,desired),lo=0,hi=1;
        for(int i=0;i<14;i++)
        {
            float mid=(lo+hi)*.5f;
            if(Candidate(layout,turretYaw,previous+delta*mid,reach,out var p,hands:hands)){lo=mid;result=p;}
            else hi=mid;
        }
        // Leave a tiny interior margin: reconstructing radius/yaw from the
        // fixed foot next frame must not round a valid edge point into armor.
        if(lo>0 && MathF.Abs(delta)>.0001f &&
            Candidate(layout,turretYaw,previous+delta*MathF.Max(0,lo-.002f/MathF.Abs(delta)),reach,out var inset,hands:hands))
            result=inset;
        return true;
    }
    internal static bool Candidate(Layout layout,float turretYaw,float gunYaw,float distance,out Position result,float tolerance=0,M10Hands hands=default)
    {
        var pivot=Pivot(layout);var direction=Rotate(new(0,1),gunYaw);
        var local=new Point(pivot.X-direction.X*distance,pivot.Z-direction.Z*distance);
        var foot=Rotate(local,turretYaw);result=new(gunYaw,distance,foot);
        return distance>=MinimumStanceDistance(layout)-tolerance && ClearFootCore(layout,turretYaw,foot,tolerance,
            M10(layout)?BootSpan(turretYaw+gunYaw):0)
            && (!M10(layout)||hands.Rig.Fits(layout,turretYaw,foot,gunYaw,distance,gunYaw));
    }
    private static float BootSpan(float yaw)=>HalfStance*MathF.Abs(MathF.Cos(yaw*(MathF.PI/180)));
    internal static bool ClearFoot(Layout layout,float turretYaw,Point foot,float tolerance=0)
    {
        var pivot=Rotate(Pivot(layout),turretYaw);
        float dx=pivot.X-foot.X,dz=pivot.Z-foot.Z;
        return ClearFootCore(layout,turretYaw,foot,tolerance,
            M10(layout)?HalfStance*MathF.Abs(dz)/MathF.Max(.001f,MathF.Sqrt(dx*dx+dz*dz)):0);
    }
    private static bool ClearFootCore(Layout layout,float turretYaw,Point foot,float tolerance,float across)
    {
        // SupportAt probes both boots. At the M10 hull shoulder the surface
        // normal drops below .65 near |x|=1.12. Plan for the outboard boot
        // so Walk can shorten reach before a support ray hits that slope.
        float rear=Stuart(layout)?-1.98f:Destroyer(layout)?-2.96f:-2.55f;
        float halfWidth=Stuart(layout)?.89f:M10(layout)?1.115f-across:1.03f,front=Stuart(layout)?-.44f:M10(layout)?-.72f:-1.02f;
        if(MathF.Abs(foot.X)>halfWidth+tolerance || foot.Z< rear-tolerance || foot.Z>front+tolerance)return false;
        var local=Rotate(foot,-turretYaw);
        // Keep the deck and both boots continuous in hull space. Only the
        // rigid turret outline is invariant under the inverse yaw transform.
        if(M10(layout)&&tolerance>=0&&tolerance<=BoundaryTolerance)
        {
            int state=M10DeckMap.Lookup((int)Counterweight(layout)-(int)Layout.M10Early,local.X,local.Z,false);
            if(state!=0)return state==1;
        }
        return ClearBody(layout,local,tolerance,false);
    }
    internal static bool ClearBody(Layout layout,Point local,float tolerance,bool operating)
    {
        var edges=M10(layout)?lowerEdges:outlineEdges[(int)layout];
        bool outside=false;float nearest=float.MaxValue;
        for(int i=0;i<edges.Length;i++)
        {
            var edge=edges[i];float x=edge.X,z=edge.Z;
            float dx=local.X-edge.A.X,dz=local.Z-edge.A.Z;
            outside|=x*dz-z*dx<0;
            float t=Math.Clamp((dx*x+dz*z)/edge.Square,0,1);
            nearest=MathF.Min(nearest,(dx-t*x)*(dx-t*x)+(dz-t*z)*(dz-t*z));
        }
        // The map generator also samples the lower hull alone. All runtime
        // stations use the full counterweight outline.
        float margin=Stuart(layout)?.15f:M10(layout)?.14f:.18f;
        if(!outside || nearest<MathF.Max(0,margin-tolerance)*MathF.Max(0,margin-tolerance))return false;
        // Boots/knees can approach below an overhanging counterweight. Keep the
        // pelvis outside its upper silhouette; IK separately clears the torso.
        return operating||!M10(layout)||ClearanceLocal(layout,local,out _)>=.02f-tolerance;
    }
    // Current native M10 meshes share this lower-body footprint (all triangles
    // clipped below turret-local Y=.60m). Upper counterweights remain per model.
    private static readonly Point[] m10Lower={new(-1.1463f,-.674f),new(-1.1056f,-.742f),new(0,-1.2737f),new(1.1056f,-.742f),new(1.1463f,-.674f),new(1.1284f,-.4319f),new(1.0959f,-.2273f),new(.9211f,.454f),new(.8765f,.5908f),new(.657f,1.1171f),new(.5637f,1.2334f),new(-.5637f,1.2334f),new(-.657f,1.1171f),new(-.8765f,.5908f),new(-.9211f,.454f),new(-1.0959f,-.2273f),new(-1.1284f,-.4319f)};
    private readonly record struct Edge(Point A,float X,float Z,float Square,Point Normal);
    private static Edge[] Edges(Point[] outline)
    {
        var edges=new Edge[outline.Length];
        for(int i=0;i<edges.Length;i++)
        {
            var a=outline[i];var b=outline[(i+1)%outline.Length];float x=b.X-a.X,z=b.Z-a.Z;
            float square=x*x+z*z,length=MathF.Sqrt(square);
            edges[i]=new(a,x,z,square,new(z/length,-x/length));
        }
        return edges;
    }
    private static readonly Edge[] lowerEdges=Edges(m10Lower);
    private static readonly Point[] stuartRound={new(-.72f,-.32f),new(-.51f,-.66f),new(-.26f,-.78f),new(.30f,-.78f),new(.59f,-.64f),new(.75f,-.29f),new(.72f,.52f),new(.45f,.75f),new(-.43f,.75f),new(-.71f,.52f)};
    private static readonly Point[] stuartBustle={new(-.70f,-.34f),new(-.38f,-.83f),new(.55f,-.83f),new(.74f,-.61f),new(.75f,.52f),new(.43f,.76f),new(-.45f,.76f),new(-.72f,.51f)};
    private static readonly Point[] stuartShield={new(-.70f,-.34f),new(-.38f,-.83f),new(.55f,-.83f),new(.94f,-.49f),new(.91f,.15f),new(.75f,.52f),new(.43f,.76f),new(-.45f,.76f),new(-.72f,.51f)};
    private static readonly Edge[][] outlineEdges={Edges(t23),Edges(howitzer),Edges(jumbo),Edges(m10Early),Edges(m10Mid),Edges(m10Late),Edges(m36),
        Edges(stuartRound),Edges(stuartRound),Edges(stuartBustle),Edges(stuartShield)};
    private static Point[] Outline(Layout layout)=>layout switch {Layout.M10Early=>m10Early,Layout.M10Mid or Layout.M10Late=>m10Mid,Layout.M36=>m36,Layout.Howitzer=>howitzer,Layout.Jumbo=>jumbo,_=>t23};
    // Signed distance to the measured turret/counterweight outline. Shared by
    // foot validation and the upper-body envelope; no physics query or allocation.
    internal static float Clearance(Layout layout,float turretYaw,Point point,out Point outward)
    {
        float distance=ClearanceLocal(layout,Rotate(point,-turretYaw),out var normal);
        outward=Rotate(normal,turretYaw);return distance;
    }
    private static float ClearanceLocal(Layout layout,Point local,out Point outward)
    {
        // The wing roots have re-entrant corners. An infinite
        // supporting line through one of those edges can cross solid turret.
        // Use crossings of the finite segments, counting each vertex once.
        bool clipped=M10(layout),outside=clipped;
        var edges=outlineEdges[(int)Counterweight(layout)];float nearest=float.MaxValue;
        Point closest=default,normal=default;
        for(int i=0;i<edges.Length;i++)
        {
            var edge=edges[i];float x=edge.X,z=edge.Z;
            float dx=local.X-edge.A.X,dz=local.Z-edge.A.Z;
            float cross=x*dz-z*dx;
            if(!clipped)outside|=cross<0;
            else if((edge.A.Z>local.Z)!=(edges[(i+1)%edges.Length].A.Z>local.Z)
                    && (z>0?cross>0:cross<0))outside=!outside;
            float t=Math.Clamp((dx*x+dz*z)/edge.Square,0,1);
            float square=(dx-t*x)*(dx-t*x)+(dz-t*z)*(dz-t*z);
            if(square<nearest)
            {nearest=square;closest=new(edge.A.X+t*x,edge.A.Z+t*z);normal=edge.Normal;}
        }
        float distance=MathF.Sqrt(nearest);
        if((outside||clipped) && distance>.00001f)
        {
            float signed=outside?distance:-distance;
            normal=new((local.X-closest.X)/signed,(local.Z-closest.Z)/signed);
        }
        outward=normal;
        return outside?distance:-distance;
    }
    internal static Point BodyClearance(Layout layout,float turretYaw,Point body,float margin=.30f)
    {
        float distance=Clearance(layout,turretYaw,body,out var outward);
        float push=MathF.Max(0,margin-distance);
        return new(body.X+outward.X*push,body.Z+outward.Z*push);
    }

    // The foot can pass under the overhang but the kneeling operator's torso
    // cannot. Work from the planted foot every frame, never the last IK pose.
    internal static Point M10OperatingOffset(Layout layout,float turretYaw,Point foot,float centre,
        Point offset,float duck,out float bendLimit)
    {
        bendLimit=32;
        if(!M10(layout)||duck>=1)return offset;
        var origin=Rotate(foot,-turretYaw);
        var lean=Rotate(offset,centre);
        var hip=new Point(origin.X+lean.X,origin.Z+lean.Z);
        const float margin=TorsoMargin;
        // A correction against one wall of a concave corner may approach
        // the adjacent wall. Recheck locally without moving the station.
        for(int pass=0;pass<3;pass++)
        {
            var next=BodyClearance(layout,0,hip,margin);
            if(next==hip)break;
            hip=next;
        }
        float room=ClearanceLocal(layout,hip,out _);
        // Reserve space for the chest along a 35 cm spine segment. Cover
        // already has its own fold and retreat, blended in by the pose code.
        bendLimit=MathF.Asin(Math.Clamp((room-.12f)/.35f,0,1))*(180/MathF.PI);
        var safe=Rotate(new(hip.X-origin.X,hip.Z-origin.Z),-centre);
        return new(safe.X+(offset.X-safe.X)*duck,safe.Z+(offset.Z-safe.Z)*duck);
    }
}

// Generated by work/ro-133240/grid from ClearBody, per counterweight layout.
// Cell radius 7.072 mm plus 0.02 mm station tolerance lies inside the 8 mm
// guard. Unresolved cells evaluate the original concave polygon exactly.
// No quantization of the returned position, turret angle or aim limits.
internal static class M10DeckMap
{
    private const int Side=241;
    private const string Packed=
        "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" +
        "1v4of3H7LMHHGjqAIA";
    private static readonly byte[] cells=Decode();
    internal static void Warm()=>_ = cells.Length;
    private static byte[] Decode()
    {
        try
        {
            using var input=new MemoryStream(Convert.FromBase64String(Packed));
            using var stream=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress);
            var data=new byte[3*Side*Side];
            for(int offset=0;offset<data.Length;)
            {
                int taken=stream.Read(data,offset,data.Length-offset);
                if(taken==0)return Array.Empty<byte>();
                offset+=taken;
            }
            return stream.ReadByte()==-1?data:Array.Empty<byte>();
        }
        catch(InvalidDataException){return Array.Empty<byte>();}
    }
    internal static int Lookup(int layout,float x,float z,bool operating)
    {
        int col=(int)MathF.Round(x*100)+120,row=(int)MathF.Round(z*100)+212;
        if((uint)col>=Side||(uint)row>=Side||cells.Length==0)return 0;
        return (cells[(layout*Side+row)*Side+col]>>(operating?2:0))&3;
    }
}
