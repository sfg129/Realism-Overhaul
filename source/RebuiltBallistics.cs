using Corvostudio.Weapons;
using HarmonyLib;
using UnityEngine;
using V=System.Numerics.Vector3;

namespace ERRFO;

// Exact, table-bound ammunition identities; infantry's shared M1919 donor is
// never tagged. The flight implementation stays independent of carrier type.
internal static partial class RebuiltBallistics
{
    internal readonly record struct Profile(int Id,string Name,double Drag,bool DragMachineGun=false);
    internal sealed partial class Flight
    {
        internal readonly DragFlightPath Path=new();
        internal IntPtr Pointer,Ammo;
        internal float ShotTime,LastHitTime;
        internal Vector3 Origin,Horizontal;
        internal Profile Profile;
        internal double Gravity;
        internal bool Finished,AirGun;
        internal AirRocketProfile? Rocket;
        private AirRocketPath? rocketPath;
        internal float DirectPen;
        private void ResetRocket(AirRocketProfile spec,Vector3 native,V carrier,bool reflected)
        {
            Rocket=spec;
            exhaustLit=null;
            rocketPath=rocketPool.TryPop(out var path)?path:new AirRocketPath();
            rocketPath.Reset(spec,new V(native.x,native.y,native.z),carrier,(float)Gravity,reflected);
        }
        internal void ReturnPath()
        {
            if(rocketPath!=null && rocketPool.Count<64)rocketPool.Push(rocketPath);
            rocketPath=null;Rocket=null;
        }
        private Vector3 World(V p)=>new(){x=Origin.x+p.X,y=Origin.y+p.Y,z=Origin.z+p.Z};
        private static Vector3 Unity(V v)=>new(){x=v.X,y=v.Y,z=v.Z};
        internal void Reset(BulletInstance b,Profile profile,double gravity,IntPtr ammo,AirRocketProfile? rocket,V carrier,bool reflected,bool airGun)
        {
            Pointer=ProjectileFrameRead.Id(b);Ammo=ammo;ShotTime=ProjectileFrameRead.TimeOf(b);Origin=b.startPosition;
            var v=b.startVelocity;
            AirGun=airGun && rocket==null;
            if(AirGun && !reflected)
            {
                // Native dispersion has already rotated the muzzle-relative vector.
                v=Unity(AirGunMotion.Launch(new V(v.x,v.y,v.z),carrier));
                b.startVelocity=v;
                b.curVelocity=v;
            }
            double h=Math.Sqrt((double)v.x*v.x+(double)v.z*v.z);
            Horizontal=h>1e-12?new((float)(v.x/h),0,(float)(v.z/h)):Vector3.right;
            Profile=profile;Gravity=gravity;Finished=false;LastHitTime=float.NaN;
            DirectPen=float.NaN;
            if(rocket!=null)ResetRocket(rocket,v,carrier,reflected);
            else Path.Reset(h,v.y,gravity,profile.Drag);
        }
        // Avoid multiple generated Unity operator calls for every interpolated sample.
        private static Vector3 Point(Vector3 o,Vector3 h,float x,float y)
            =>new(){x=(o.x+h.x*x)+0f*y,y=(o.y+h.y*x)+y,z=(o.z+h.z*x)+0f*y};
        private static Vector3 Speed(Vector3 h,float u,float v)
            =>new(){x=h.x*u+0f*v,y=h.y*u+v,z=h.z*u+0f*v};
        internal Vector3 Position(float time)
        {if(rocketPath!=null)return World(rocketPath.Sample(time).Offset);var s=Path.Sample(time);return Point(Origin,Horizontal,(float)s.X,(float)s.Y);}
        internal Vector3 Velocity(float time)
        {if(rocketPath!=null)return Unity(rocketPath.Sample(time).Velocity);var s=Path.Sample(time);return Speed(Horizontal,(float)s.U,(float)s.V);}
        internal void PositionVelocity(float time,out Vector3 position,out Vector3 velocity)
        {
            if(rocketPath!=null)
            {
                var sample=rocketPath.Sample(time);
                position=World(sample.Offset);velocity=Unity(sample.Velocity);
                return;
            }
            var s=Path.Sample(time);
            position=Point(Origin,Horizontal,(float)s.X,(float)s.Y);
            velocity=Speed(Horizontal,(float)s.U,(float)s.V);
        }
        internal void Slow(float time,float ratio)
        {Path.Slow(float.IsFinite(LastHitTime)?LastHitTime:time,ratio);}
    }
    internal sealed record Host(TurretGun Gun,Vehicle? Vehicle,VehiclePlane? Plane)
    {
        internal bool Solved;
    }
    internal readonly record struct Launch(Profile? Profile,IntPtr Ammo,Vector3 Position,AirRocketProfile? Rocket=null,V Carrier=default,bool AirGun=false);
    internal readonly record struct Scope(Flight? Flight,float Start,float End);
    internal readonly record struct Bounce(Profile? Profile,IntPtr Ammo,double Gravity,AirRocketProfile? Rocket,bool AirGun);
    private static readonly Stack<AirRocketPath> rocketPool=new(64);
    private static readonly Dictionary<IntPtr,Host?> hosts=new(1024);
    private const int WarmFlights=1024,MaximumFlights=16384;
    private static readonly Dictionary<IntPtr,Flight> flights=new(MaximumFlights);
    private static readonly Dictionary<IntPtr,Profile?> profiles=new(2048);
    private static readonly Stack<Flight> pool=new(MaximumFlights);
    [ThreadStatic]private static Launch launch;
    [ThreadStatic]private static Scope current;
    [ThreadStatic]private static Bounce bounce;
    private static Harmony? harmony;
    private static bool enabled,accepting,reported,capacityReported,rocketWarned;
    private static int created;
    internal static bool Enabled=>enabled&&accepting;
    internal static void Initialize()
    {
        var h=new Harmony(Plugin.Id+".rebuiltballistics");
        try
        {
            if(!FinalAmmoTables.Active)throw new InvalidOperationException("Rebuilt flight requires the final ammunition table");
            var first=new string[]{Plugin.Id,Plugin.Id+".projectilepass",Plugin.Id+".projectilericochetfuse",P51Volley.Owner};
            HarmonyMethod Hook(string name,int priority=Priority.Normal,string[]? before=null)
                =>new(typeof(RebuiltBallistics),name){priority=priority,before=before};
            foreach(var name in new[]{nameof(Projectile.Shoot),nameof(Projectile.FakeShoot)})
                h.Patch(AccessTools.DeclaredMethod(typeof(Projectile),name),prefix:Hook(nameof(BeforeShot),Priority.Last),finalizer:Hook(nameof(EndShot)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance),nameof(BulletInstance.ProcessFrame)),
                prefix:Hook(nameof(BeforeFrame),Priority.First,first),postfix:Hook(nameof(AfterFrame),Priority.Last),finalizer:Hook(nameof(EndFrame),Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance),nameof(BulletInstance.ProcessPosition)),
                prefix:Hook(nameof(BeforePosition),Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance),nameof(BulletInstance.OnHit)),
                prefix:Hook(nameof(BeforeHit),Priority.First,first),finalizer:Hook(nameof(EndHit),Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance),nameof(BulletInstance.TryRichochet)),
                prefix:Hook(nameof(BeforeBounce),Priority.First,first),finalizer:Hook(nameof(EndBounce)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ProjectilesManager),nameof(ProjectilesManager.Awake)),prefix:Hook(nameof(Clear)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Vehicle),nameof(Vehicle.OnDestroy)),prefix:Hook(nameof(Forget)));
            LoadProfiles();PatchAim(h);
            for(int i=0;i<12;i++)rocketPool.Push(new AirRocketPath());
            for(int i=0;i<WarmFlights;i++)pool.Push(new Flight());created=WarmFlights;
            harmony=h;enabled=accepting=true;reported=capacityReported=false;
            Compatibility.Report("RebuiltBallistics","startup","ENABLED",
                $"exact ammo definitions={definitions.Count}; aircraft guns and six private air rockets inherit point velocity; pooled RK4/Hermite; fixed-Cx approximation, not WT Mach curve; mass/speed share final ammo table; infantry M1919 donor excluded");
        }
        catch{h.UnpatchSelf();Clear();throw;}
    }
    private static Host? Resolve(TurretGun mount)
    {
        if(!enabled||mount==null)return null;
        if(hosts.TryGetValue(mount.Pointer,out var saved))return saved;
        var vehicle=mount.rootVehicle??mount.GetRootVehicle();
        Host host=new(mount,vehicle,vehicle!=null?NativeVehicleViews.As<VehiclePlane>(vehicle):null);
        if(vehicle!=null && hosts.Count<2048)hosts[mount.Pointer]=host;
        return host;
    }
    private static void BeforeShot(Vector3 __0,BulletData __4,out Launch __state)
    {
        __state=launch;launch=default;if(!accepting||__4==null)return;
        // Priority.Last sees the actual mixed-belt round after owner anchors.
        if(P51Volley.CurrentDispatch is {OnPlane:true,CurrentBarrel:>=0,IsRocket:true} rack)
        {
            try
            {
                if(rack.Vehicle==null || AircraftRocketData.AmmoName(__4)==null ||
                    AirRocketProfile.For(FinalAmmoTables.BoundAmmoId(__4)) is not {} spec)return;
                // Only the actor's resolved private round can inherit motion.
                // Shared inventory keys are also used on the ground.
                var body=rack.Vehicle.GetRigidbody();
                var v=body!=null?body.GetPointVelocity(__0):Vector3.zero;
                if(!float.IsFinite(v.sqrMagnitude))return;
                launch=new(new Profile(-1,spec.Id,0),__4.Pointer,__0,spec,new V(v.x,v.y,v.z));
            }
            catch(Exception e)
            {
                if(!rocketWarned){rocketWarned=true;Compatibility.Error("RebuiltBallistics","air rocket launch retained native flight",e);}
            }
            return;
        }
        try
        {
            var profile=FindProfile(__4);
            if(profile!=null)launch=new(profile,__4.Pointer,__0);
            if(bounce.Profile!=null || State.Impact!=null)return;
            var dispatch=P51Volley.CurrentDispatch;
            var mount=AircraftMgGroundImpact.MountedGun;
            Vehicle? aircraft;
            if(dispatch!=null && (mount is null || mount.Pointer==dispatch.Gun.Pointer))
            {
                if(!dispatch.OnPlane || dispatch.IsRocket)return;
                aircraft=dispatch.Vehicle;
            }
            else aircraft=mount is null?null:Resolve(mount)?.Plane;
            if(aircraft==null || __4.shellType==ShellType.Rocket || __4.IsFire())return;
            if(!PointVelocity(aircraft,__0,out var velocity))return;
            // Unmapped vanilla guns keep gravity without borrowing another belt's drag.
            launch=new(profile??new Profile(-2,"air-native",0),__4.Pointer,__0,null,velocity,true);
        }
        catch(Exception e){WarnAir(e);}
    }
    private static Exception? EndShot(Exception? __exception,Launch __state){launch=__state;return __exception;}
    internal static double Gravity()=>Math.Abs(Physics.gravity.y)*(MatchData.Difficulty is {} d?(float)d.bulletGravityMultiplier:1);
    private static bool Find(BulletInstance b,out Flight flight)
    {
        flight=null!;if(!flights.TryGetValue(ProjectileFrameRead.Id(b),out var f))return false;
        if(f.ShotTime==ProjectileFrameRead.TimeOf(b)){flight=f;return true;}
        Release(ProjectileFrameRead.Id(b));return false;
    }
    internal static Flight? Motion(BulletInstance b)
        =>current.Flight is {} f&&f.Pointer==ProjectileFrameRead.Id(b)?f:flights.Count!=0&&Find(b,out var other)?other:null;
    private static void BeforeFrame(BulletInstance __instance,float __0,out Scope __state)
    {
        __state=current;current=default;
        if(!enabled||(flights.Count==0&&launch.Profile==null&&bounce.Profile==null))return;
        try
        {
            if(!Find(__instance,out var f))
            {
                if(launch.Profile==null&&bounce.Profile==null)return;
                var ammo=ProjectileFrameRead.AmmoId(__instance);if(ammo==IntPtr.Zero)return;
                Profile? profile=null;double gravity=0;bool reflected=false;
                if(bounce.Profile is {} bp&&ammo==bounce.Ammo&&__state.Flight?.Pointer!=ProjectileFrameRead.Id(__instance))
                {profile=bp;gravity=bounce.Gravity;reflected=true;}
                else if(launch.Profile is {} lp&&ammo==launch.Ammo
                    &&(__instance.startPosition-launch.Position).sqrMagnitude<.000001f
                    &&__state.Flight?.Pointer!=ProjectileFrameRead.Id(__instance))
                {profile=lp;gravity=Gravity();}
                if(profile==null||!double.IsFinite(gravity)||gravity<0||gravity>200)return;
                if(pool.Count==0&&created>=MaximumFlights)
                {if(!capacityReported){capacityReported=true;Compatibility.Report("RebuiltBallistics","flight capacity","NATIVE_RETAINED",$"{MaximumFlights} concurrent paths exhausted; this new round retains native flight; existing rebuilt paths finish");}return;}
                if(pool.Count!=0)f=pool.Pop();else{f=new Flight();created++;}
                f.Reset(__instance,profile.Value,gravity,ammo,reflected?bounce.Rocket:launch.Rocket,launch.Carrier,reflected,
                    reflected?bounce.AirGun:launch.AirGun);
                flights[ProjectileFrameRead.Id(__instance)]=f;
            }
            f.DirectPen=float.NaN;
            current=new(f,Math.Max(0,__instance.nextUpdate-f.ShotTime),Time.time-f.ShotTime+__0);
        }
        catch(Exception e){Fail(ProjectileFrameRead.Id(__instance),e);}
    }
    private static bool BeforePosition(BulletInstance __instance,float __0,ref Vector3 __result)
    {
        if(!enabled)return true;
        var f=Motion(__instance);if(f==null)return true;
        try{__result=f.Position(__0);return false;}catch(Exception e){Fail(ProjectileFrameRead.Id(__instance),e);return true;}
    }
    private static void BeforeHit(BulletInstance __instance,ref Vector3 __0,ref float __1,RaycastHit __3,out Vector3? __state)
    {
        __state=null;
        SampleHit(__instance,ref __0,ref __1,__3);
        if(current.Flight is not { AirGun:true } f || f.Pointer!=ProjectileFrameRead.Id(__instance))return;
        try
        {
            if(!TargetVelocity(__3,out var target))return;
            var world=__instance.curVelocity;
            var relative=AirGunMotion.Impact(new V(world.x,world.y,world.z),target);
            // OnHit and CalculateDamage see relative speed. Armor ray continuation
            // and the native reflection work on the original world-space ray.
            __state=world;
            __instance.curVelocity=new Vector3(relative.X,relative.Y,relative.Z);
            __1=relative.Length();
        }
        catch(Exception e){WarnAir(e);}
    }
    private static Exception? EndHit(BulletInstance __instance,Vector3? __state,Exception? __exception)
    {
        if(__state is {} world)__instance.curVelocity=world;
        return __exception;
    }
    private static void SampleHit(BulletInstance __instance,ref Vector3 __0,ref float __1,RaycastHit __3)
    {
        var f=current.Flight;if(!enabled||f==null||f.Pointer!=ProjectileFrameRead.Id(__instance))return;
        try
        {
            float a=current.Start,b=current.End;
            // Solve contact time on the already-returned ray, without another ray.
            // A monotone projection also covers continuation queries after cover.
            var pa=f.Position(a);var pb=f.Position(b);var axis=(pb-pa).normalized;
            float wanted=Vector3.Dot(__3.point-pa,axis);
            float span=Math.Max(.000001f,Vector3.Dot(pb-pa,axis));float t=a+(b-a)*Math.Clamp(wanted/span,0,1);
            for(int i=0;i<3;i++)
            {f.PositionVelocity(t,out var p,out var v);float derivative=Vector3.Dot(v,axis);if(Math.Abs(derivative)<.00001f)break;
                t=Math.Clamp(t-(Vector3.Dot(p-pa,axis)-wanted)/derivative,a,b);}
            f.LastHitTime=t;var velocity=f.Velocity(t);__instance.curVelocity=velocity;__instance.curPos=__3.point;
            __0=velocity.normalized;__1=velocity.magnitude;
            if(f.Rocket!=null && f.Rocket==AirRocketProfile.Rbs)
                f.DirectPen=AirRocketProfile.RbsDirect(__1);
        }
        catch(Exception e){Fail(ProjectileFrameRead.Id(__instance),e);}
    }
    // Limit the speed override to the actual hit and its armor-view copies.
    // Nested ProcessFrame calls save/restore their own flight scope.
    internal static bool DirectRocketPen(BulletData data,out float value)
    {
        value=0;
        if(current.Flight is not {} f || f.Rocket==null || !float.IsFinite(f.DirectPen) ||
            (f.Ammo!=data.Pointer && FinalAmmoTables.BoundAmmoId(data)!=AirRocketProfile.Rbs.Id))return false;
        value=f.DirectPen;
        return true;
    }
    private static void BeforeBounce(BulletInstance __instance,ref float __0,ref Vector3 __1,ref float __2,BulletData __3,RaycastHit __4,out Bounce __state)
    {
        __state=bounce;bounce=default;
        var f=Motion(__instance);if(f!=null&&__3!=null)
        {
            var saved=__instance.curVelocity;
            SampleHit(__instance,ref __1,ref __2,__4);
            if(f.AirGun)__instance.curVelocity=saved;
            __0=Vector3.Angle(-__1,__4.normal);bounce=new(f.Profile,__3.Pointer,f.Gravity,f.Rocket,f.AirGun);
        }
    }
    private static Exception? EndBounce(Exception? __exception,Bounce __state){bounce=__state;return __exception;}
    private static void AfterFrame(BulletInstance __instance,bool __result)
    {
        var f=current.Flight;if(f==null||f.Pointer!=ProjectileFrameRead.Id(__instance))return;
        f.Finished=__result;
        if(f.Rocket!=null)f.SyncExhaust(__instance);
        if(!__result)try{__instance.curVelocity=f.Velocity(current.End);}catch(Exception e){Fail(ProjectileFrameRead.Id(__instance),e);}
    }
    private static Exception? EndFrame(BulletInstance __instance,Exception? __exception,Scope __state)
    {
        var f=current.Flight;
        if(f!=null&&f.Pointer==ProjectileFrameRead.Id(__instance)&&(f.Finished||__exception!=null))Release(f.Pointer);
        current=__state;return __exception;
    }
    private static void Release(IntPtr pointer)
    {if(flights.Remove(pointer,out var f)){f.ReturnPath();f.Pointer=IntPtr.Zero;pool.Push(f);}}
    private static void Fail(IntPtr pointer,Exception error)
    {
        accepting=false;Release(pointer);
        if(!reported){reported=true;Compatibility.Error("RebuiltBallistics","stopped new trials; existing supported paths finish",error);}
    }
    private static void Forget(Vehicle __instance)
    {
        var pointer=__instance.Pointer;
        foreach(var key in hosts.Where(k=>k.Value?.Vehicle?.Pointer==pointer).Select(k=>k.Key).ToArray())hosts.Remove(key);
        ForgetAim(pointer);
    }
    private static void Clear()
    {
        foreach(var f in flights.Values){f.ReturnPath();f.Pointer=IntPtr.Zero;pool.Push(f);}flights.Clear();
        hosts.Clear();profiles.Clear();ClearAim();launch=default;current=default;bounce=default;
    }
    internal static void Shutdown(){accepting=enabled=false;harmony?.UnpatchSelf();harmony=null;Clear();definitions.Clear();pool.Clear();rocketPool.Clear();created=0;}
}
