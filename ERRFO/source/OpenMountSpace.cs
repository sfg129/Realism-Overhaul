using System.Numerics;
namespace ERRFO;

// Offline-measured interior footprints, inset for boots/hips. All coordinates
// are in the hull (halftracks) or the rotating native turret (Greyhound).
internal static class OpenMountSpace
{
    internal readonly record struct Room(float MinX,float MaxX,float MinZ,float MaxZ,bool Oval=false,float BodyClearance=.04f,bool AlignBearing=false,bool RightLvtSide=false)
    {
        // Only the starboard LVT-4 gun may share the forward operator's lane.
        // The inner hull along this section is at X=1.167 in AnimatedBoad.
        internal bool SharesLane(float yaw)=>RightLvtSide && MathF.IEEERemainder(yaw,360f)>0;
        internal Room AtYaw(float yaw)=>SharesLane(yaw)
            ? this with { MaxX=1.12f,MaxZ=-.39f } : this;
        // At steep elevation the pelvis follows the receiver towards the side.
        // Keep both boots on the platform (edge X=1.097), preserving their spacing.
        internal float BootShift(float stanceX)=>RightLvtSide?Math.Min(0,.91f-stanceX):0;
        internal Room Inset(float n)=>new(MinX+n,MaxX-n,MinZ+n,MaxZ-n,Oval);
        internal Vector3 Fit(Vector3 p)
        {
            if(!Oval)return new(Math.Clamp(p.X,MinX,MaxX),p.Y,Math.Clamp(p.Z,MinZ,MaxZ));
            float x=(MinX+MaxX)*.5f,z=(MinZ+MaxZ)*.5f,rx=(MaxX-MinX)*.5f,rz=(MaxZ-MinZ)*.5f;
            float dx=(p.X-x)/rx,dz=(p.Z-z)/rz,len=MathF.Sqrt(dx*dx+dz*dz);
            return len<=1?p:new(x+(p.X-x)/len,p.Y,z+(p.Z-z)/len);
        }
    }
    internal static Vector3 Facing(Vector3 feet,Vector3 grip,Vector3 forward)
    {
        var toward=grip-feet;toward.Y=0;forward.Y=0;forward=Vector3.Normalize(forward);
        if(toward.LengthSquared()<.01f)return forward;
        float angle=MathF.Atan2(Vector3.Cross(forward,toward).Y,Vector3.Dot(forward,toward));
        return Vector3.Transform(forward,Quaternion.CreateFromAxisAngle(Vector3.UnitY,Math.Clamp(angle,-70*MathF.PI/180,70*MathF.PI/180)));
    }
    // Fit the upper body as well as the feet. Keep a small shoulder clearance;
    // at the rim, reduce the lean instead of pushing the torso through the wall.
    internal static (Vector3 Pelvis,float Lean) Body(Room room,Vector3 feet,Vector3 facing,float hip,bool cover)
    {
        var inside=room.Inset(room.BodyClearance);
        var pelvis=inside.Fit(feet+facing*(cover?0:.025f));pelvis.Y=feet.Y+hip;
        float lean=cover?24:6;
        var offset=facing*(.55f*MathF.Sin(lean*MathF.PI/180));
        bool Fits(float f)=>Vector3.DistanceSquared(inside.Fit(pelvis+offset*f),pelvis+offset*f)<.00000001f;
        if(!Fits(1))
        {
            float lo=0,hi=1;
            for(int i=0;i<10;i++){float mid=(lo+hi)*.5f;if(Fits(mid))lo=mid;else hi=mid;}
            lean=MathF.Asin(MathF.Sin(lean*MathF.PI/180)*lo)*180/MathF.PI;
        }
        return (pelvis,lean);
    }
    internal static Room? For(string id)=>id switch
    {
        "M3HALFTRACKARMED" or "M3HALFTRACKM2M1917"=>new(-.76f,.76f,-1.35f,-.08f),
        "M4A1HALFTRACK"=>new(-.54f,.64f,-1.25f,-.18f),
        // The narrow Greyhound rim needs extra room for the back/pouches, not
        // just the animated body's centre. Keep the existing foot envelope.
        "M8GRAYHOUND"=>new(-.46f,.46f,-.68f,.39f,true,.12f),
        _=>null
    };
    // LVT coordinates use the animated deck, never a world-space boat pose.
    // Keep separate neutral stances. The right side gun can move forward when aiming aft.
    internal readonly record struct Deck(Room Area,float Min,float Max,bool Side,int BodyOnlySign);
    internal static Deck? Landing(string id,string node)
    {
        bool two=id is "LVT2MGS" or "LVT2MGSDRIVABLE";
        if(!two && id is not ("LVT4MGS" or "LVT4MGSDRIVABLE"))return null;
        if(node is "MG1" or "MG2")
        {
            bool left=node=="MG1";
            var room=new Room(left?-.91f:.18f,left?-.18f:.91f,two?-.18f:-.79f,two?.81f:-.04f,AlignBearing:true);
            // Avoid sweeping across the other receiver or sharing the same hand space.
            float outer=two?27:62;
            return new(room,left?-outer:-62,left?62:outer,false,left?1:-1);
        }
        if(id=="LVT4MGSDRIVABLE" && node is ("BROWNING30CALSTATIONARY" or "BROWNING30CALSTATIONARY1"))
        {
            bool left=node.EndsWith('1');
            return new(new(left?-.87f:.20f,left?-.20f:.87f,-2.22f,-1.19f,RightLvtSide:!left),-60,60,true,left?0:1);
        }
        return null;
    }
    internal readonly record struct Geometry(Vector3 Origin,Vector3 Pitch,Vector3 Grip,Quaternion Basis,float Floor)
    {
        internal (Vector3 Grip,Vector3 Forward) At(float yaw,float pitch)
        {
            var y=Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180);
            var p=Quaternion.CreateFromAxisAngle(Vector3.UnitX,pitch*MathF.PI/180);
            return (Origin+Vector3.Transform(Vector3.Transform(Pitch+Vector3.Transform(Grip,p),y),Basis),
                Vector3.Transform(Vector3.Transform(Vector3.UnitZ,y),Basis));
        }
    }
    internal static bool Solve(Room room,Geometry geometry,float yaw,float pitch,out Vector3 feet,bool bodyOnly=false)
    {
        room=room.AtYaw(yaw);
        bodyOnly|=room.SharesLane(yaw);
        var (grip,forward)=geometry.At(yaw,pitch);
        var stance=grip-forward*.43f;
        feet=room.Fit(stance);
        // Body-only travel requires the full stance, with no lateral arm extension.
        bool clipped=bodyOnly && Vector3.DistanceSquared(stance,feet)>1e-8f;
        feet.Y=geometry.Floor;
        if(clipped)return false;
        var delta=grip-feet;delta.Y=0;
        var facing=room.AlignBearing?forward:Facing(feet,grip,forward);
        var body=Body(room,feet,facing,0,false);
        // A fitted pelvis or a reduced lean also shifts the hands relative to the torso.
        if(bodyOnly && (body.Lean<5.999f ||
            Vector3.DistanceSquared(body.Pelvis,feet+new Vector3(facing.X,0,facing.Z)*.025f)>1e-8f))return false;
        var shoulder=body.Pelvis+facing*(.55f*MathF.Sin(body.Lean*MathF.PI/180));
        var reach=grip-shoulder;reach.Y=0;
        return delta.LengthSquared()<=.67f*.67f && reach.LengthSquared()<=.67f*.67f
            && Vector3.Dot(delta,forward)>=-.08f;
    }
    internal static (float Min,float Max) Limits(Room room,Geometry geometry,float pitch,Deck? deck=null,int nativeYaw=0)
    {
        if(!Solve(room,geometry,0,pitch,out _))throw new InvalidDataException("Neutral MG stance outside audited interior");
        float Edge(float sign)
        {
            bool bodyOnly=deck is {} d && d.BodyOnlySign==sign;
            // The entire rightward arc is body-driven, including the first 35 degrees.
            float floor=bodyOnly && !room.RightLvtSide?nativeYaw:0;
            float previous=floor;
            float cap=deck is {} station?(sign<0?-station.Min:station.Max):179;
            for(float a=floor+1;a<=cap;a++)
            {
                if(!Solve(room,geometry,a*sign,pitch,out _,bodyOnly))
                {
                    float lo=previous,hi=a;
                    for(int i=0;i<10;i++){float mid=(lo+hi)*.5f;if(Solve(room,geometry,mid*sign,pitch,out _,bodyOnly))lo=mid;else hi=mid;}
                    return Math.Max(floor,lo-.5f)*sign;
                }
                previous=a;
            }
            return Math.Max(floor,cap)*sign;
        }
        return (Edge(-1),Edge(1));
    }
}
