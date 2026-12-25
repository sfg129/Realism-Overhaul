using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static partial class RebuiltBallistics
{
    [ThreadStatic]private static Host? aim;
    private static readonly Dictionary<IntPtr,Host?> aiHosts=new(1024);
    private readonly record struct AimKey(int Profile,int Speed,int Gravity,int Range,int Height);
    private readonly record struct AimValue(double Angle,double Time,bool Reachable);
    private const int AimCapacity=4096;
    private static readonly Dictionary<AimKey,AimValue> aimValues=new(AimCapacity);
    private static readonly AimKey[] aimOrder=new AimKey[AimCapacity];
    private static int aimCursor;
    [ThreadStatic]private static int predictionDepth;
    private static void PatchAim(Harmony h)
    {
        h.Patch(AccessTools.DeclaredMethod(typeof(TurretGun),nameof(TurretGun.GetSetZeroingAngle)),
            prefix:new HarmonyMethod(typeof(RebuiltBallistics),nameof(BeforeZeroing)),
            finalizer:new HarmonyMethod(typeof(RebuiltBallistics),nameof(EndAim)));
        if(!HotNativeHooks.IsReplaced("RebuiltBallisticAutoPilot"))
            h.Patch(AccessTools.DeclaredMethod(typeof(TurretAI),nameof(TurretAI.AutoPilot)),
                prefix:new HarmonyMethod(typeof(RebuiltBallistics),nameof(BeforeAi)),
                finalizer:new HarmonyMethod(typeof(RebuiltBallistics),nameof(EndAim)));
        h.Patch(AccessTools.DeclaredMethod(typeof(Corvostudio.Weapons.BulletInstance),nameof(Corvostudio.Weapons.BulletInstance.CalculateTrajectory)),
            prefix:new HarmonyMethod(typeof(RebuiltBallistics),nameof(BeforeTrajectory)));
        // This override actually uses distance / speed. Creature and static
        // Vehicle implementations only return the center and need no hook.
        h.Patch(AccessTools.DeclaredMethod(typeof(MovableVehicle),nameof(MovableVehicle.PredictCenterOfUnit)),
            prefix:new HarmonyMethod(typeof(RebuiltBallistics),nameof(BeforePrediction)),
            postfix:new HarmonyMethod(typeof(RebuiltBallistics),nameof(AfterPrediction)),
            finalizer:new HarmonyMethod(typeof(RebuiltBallistics),nameof(EndPrediction)));
    }
    private static void BeforeZeroing(TurretGun __instance,out Host? __state)
    {__state=aim;aim=null;try{if(enabled)aim=Resolve(__instance);}catch(Exception e){Fail(IntPtr.Zero,e);}}
    internal static bool TryFastSkipAi(IntPtr id)=>!enabled||(aim==null&&aiHosts.TryGetValue(id,out var h)&&h==null);
    internal static void EnterAi(TurretAI ai,out object? state){BeforeAi(ai,out var h);state=h;}
    internal static void ExitAi(object? state)=>aim=(Host?)state;
    private static void BeforeAi(TurretAI __instance,out Host? __state)
    {
        __state=aim;aim=null;if(!enabled)return;
        if(aiHosts.TryGetValue(__instance.Pointer,out var host)){aim=host;if(host!=null)host.Solved=false;return;}
        try{
            var turret=__instance.turret?.TryCast<TurretGun>();host=turret==null?null:Resolve(turret);
            if(host!=null)host.Solved=false;
            if(host?.Vehicle!=null&&aiHosts.Count<2048)aiHosts[__instance.Pointer]=host;aim=host;
        }catch(Exception e){Fail(IntPtr.Zero,e);}
    }
    private static Exception? EndAim(Exception? __exception,Host? __state){aim=__state;return __exception;}
    private static Profile? AimProfile()=>aim?.Gun.NextSelectedAmmo() is {} data?FindProfile(data):null;
    private static AimValue AimNode(Profile p,float speed,float gravity,int range,float height)
    {
        var key=new AimKey(p.Id,(int)Math.Round(speed*100),(int)Math.Round(gravity*10000),range,(int)Math.Round(height*10));
        if(aimValues.TryGetValue(key,out var value))return value;
        var result=DragFlightPath.Solve(key.Speed/100.0,p.Drag,key.Gravity/10000.0,range,key.Height/10.0);
        value=new(result.Angle,result.Time,result.Reachable);
        if(aimValues.Count==AimCapacity)aimValues.Remove(aimOrder[aimCursor]);
        aimOrder[aimCursor]=key;aimCursor=(aimCursor+1)%AimCapacity;aimValues[key]=value;return value;
    }
    private static AimValue AimAt(Profile p,float speed,float gravity,float range,float height=0)
    {
        if(!float.IsFinite(range)||range<=0||range>10000||!float.IsFinite(speed)||speed<=0
            ||!float.IsFinite(gravity)||gravity<0||gravity>200)return default;
        int lower=Math.Max(10,(int)Math.Floor(range/10)*10),upper=lower+10;
        if(range<10){var s=DragFlightPath.Solve(speed,p.Drag,gravity,range,height);return new(s.Angle,s.Time,s.Reachable);}
        var a=AimNode(p,speed,gravity,lower,height);if(range==lower)return a;
        var b=AimNode(p,speed,gravity,upper,height);if(!a.Reachable||!b.Reachable)return default;
        double f=(range-lower)/10;return new(a.Angle+(b.Angle-a.Angle)*f,a.Time+(b.Time-a.Time)*f,true);
    }
    private static bool BeforeTrajectory(float __0,float __1,float __2,ref bool __3,ref float __result)
    {
        if(!enabled||aim==null)return true;
        try{
            if(AimProfile() is not {} p)return true;
            var s=AimAt(p,__1,Math.Abs(__2),__0);if(!s.Reachable){__3=false;__result=0;return false;}
            __result=(float)s.Angle;__3=true;return false;
        }catch(Exception e){Fail(IntPtr.Zero,e);return true;}
    }
    private static AimValue LeadAt(Profile p,float speed,float gravity,float range,float height)
    {
        if(!float.IsFinite(height))return default;
        if(range<100)return AimAt(p,speed,gravity,range,height);
        // A moving aircraft must not make every gun solve a new trajectory for
        // each 10 cm of altitude. Interpolate shared 10 m height / 10 m range
        // nodes for AI flight time only; the actual projectile is never rounded.
        float lower=(float)(Math.Floor(height/10)*10);
        var a=AimAt(p,speed,gravity,range,lower);if(height==lower)return a;
        var b=AimAt(p,speed,gravity,range,lower+10);
        if(!a.Reachable||!b.Reachable)return AimAt(p,speed,gravity,range,height);
        double f=(height-lower)/10;return new(a.Angle+(b.Angle-a.Angle)*f,a.Time+(b.Time-a.Time)*f,true);
    }
    // One time-of-flight correction for both ground AA and pilots. Interop
    // may call the original directly or re-enter the virtual prediction hook.
    private static float LeadDistance(Profile p,Vector3 origin,MovableVehicle target,float distance,float speed)
    {
        float height=target.GetCenterOfUnit().y-origin.y;
        float range=MathF.Sqrt(Math.Max(0,distance*distance-height*height));
        if(range<1)return distance;
        var s=LeadAt(p,speed,(float)Gravity(),range,height);
        return s.Reachable?(float)(s.Time*speed):distance;
    }
    internal static Vector3 PilotLead(VehiclePlane plane,TurretGun gun,TurretWeapon? weapon,VehiclePlane target,float distance)
    {
        var round=weapon?.BulletData;
        // TurretAI's unarmed fallback keeps tracking while reloading.
        float speed=round?.ActualSpeed??500f;
        if(!float.IsFinite(speed)||speed<=0)speed=500f;
        predictionDepth++;
        try
        {
            var native=target.PredictCenterOfUnit(distance,speed);
            if(Enabled && weapon!=null && round!=null)
            {
                try
                {
                    if(AirLead(plane,gun,weapon,round,speed,distance,target.GetCenterOfUnit(),native,true,out var result))
                        return result;
                }
                catch(Exception e){WarnAir(e);}
            }
            return native;
        }
        finally{predictionDepth--;}
    }
    private static void BeforePrediction(MovableVehicle __instance,ref float __0,float __1,out int __state)
    {
        __state=-1;if(!enabled||aim==null)return;
        __state=predictionDepth++;if(__state!=0)return;
        if(aim.Plane!=null){aim.Solved=false;return;}
        try{
            if(AimProfile() is not {} p)return;
            var origin=aim.Gun.selectedWeapon?.firePos?.position??aim.Gun.LookPos();
            __0=LeadDistance(p,origin,__instance,__0,__1);
        }catch(Exception e){Fail(IntPtr.Zero,e);}
    }
    private static void AfterPrediction(MovableVehicle __instance,float __0,float __1,ref Vector3 __result,int __state)
    {
        if(__state!=0 || !Enabled || aim is not {} host || host.Plane==null)return;
        try
        {
            var weapon=host.Gun.selectedWeapon;
            var round=weapon?.BulletData;
            if(weapon!=null && round!=null && AirLead(host.Plane,host.Gun,weapon,round,__1,__0,
                __instance.GetCenterOfUnit(),__result,false,out var predicted))
            {__result=predicted;host.Solved=true;}
        }
        catch(Exception e){WarnAir(e);}
    }
    private static Exception? EndPrediction(Exception? __exception,int __state)
    {if(__state>=0)predictionDepth=__state;return __exception;}
    private static void ForgetAim(IntPtr vehicle)
    {foreach(var key in aiHosts.Where(k=>k.Value?.Vehicle?.Pointer==vehicle).Select(k=>k.Key).ToArray())aiHosts.Remove(key);}
    private static void ClearAim(){aim=null;predictionDepth=0;aiHosts.Clear();aimValues.Clear();Array.Clear(aimOrder,0,aimOrder.Length);aimCursor=0;}
}
