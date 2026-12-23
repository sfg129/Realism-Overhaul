using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class GroundAccelerationTrial
{
    internal sealed record Entry(VehicleWithWheels Vehicle,GroundAccelerationPolicy.Spec Spec,float PreviousSpeed,float InverseRadii)
    {
        internal float LossCoefficient;
        internal float PreviousTorque,PreviousResponse,AppliedTorque,AppliedResponse;
        internal WheelCollider[] Wheels=Array.Empty<WheelCollider>();
        internal bool Envelope;
        internal readonly GroundAccelerationEnvelope.Feedback Feedback=new();
    }
    private static readonly Dictionary<IntPtr,Entry> entries=new();
    private static bool enabled;
    internal static void Initialize()
    {
        foreach(var name in new[]{nameof(GroundAccelerationStart),nameof(GroundAccelerationTorque),nameof(GroundAccelerationSimple)})
            if(!Compatibility.HasHook(name))throw new InvalidOperationException("Missing acceleration hook: "+name);
        enabled=true;
    }
    internal static void Register(Vehicle vehicle)
    {
        if(!enabled||entries.ContainsKey(vehicle.Pointer)||GroundAccelerationPolicy.For(vehicle.name_id??"")is not {} spec)return;
        if(vehicle.TryCast<LandingCraft>()!=null)return;
        try
        {
            GroundMobilityTrial.Apply(vehicle);
            if(GroundMobilityTrial.Find(vehicle)==null)throw new InvalidOperationException("Base mobility/reverse isolation unavailable");
            var v=vehicle.TryCast<VehicleWithWheels>()??throw new InvalidOperationException("Ground vehicle missing");
            if(v.rb==null||!float.IsFinite(v.rb.mass)||v.rb.mass<=0)throw new InvalidOperationException("Invalid body mass");
            var ids=new HashSet<IntPtr>();var wheels=new List<WheelCollider>();float inverse=0;
            foreach(var track in new[]{v.leftTrack,v.rightTrack})
                if(track!=null)foreach(var wheel in track)if(wheel!=null&&ids.Add(wheel.Pointer))
                {float radius=wheel.radius;if(!float.IsFinite(radius)||radius<.05f)throw new InvalidOperationException("Invalid wheel radius");inverse+=1/radius;wheels.Add(wheel);}
            if(inverse<=0)throw new InvalidOperationException("No driving wheels");
            // Use the untouched chassis drag, not the temporary coasting drag.
            if(!float.IsFinite(v.rb.drag)||!float.IsFinite(v.maxMotorTorque)||v.maxMotorTorque<=0
                ||!float.IsFinite(v.accelerationSpeed)||v.accelerationSpeed<=0)throw new InvalidOperationException("Invalid drag/power response");
            var entry=new Entry(v,spec,v.maxKmhSpeed,inverse){LossCoefficient=Math.Clamp(v.rb.drag+.05f,.05f,1),
                PreviousTorque=v.maxMotorTorque,PreviousResponse=v.accelerationSpeed,Wheels=wheels.ToArray(),Envelope=GroundAccelerationEnvelope.Applies(v.name_id??"")};
            // Reserve enough native torque to overcome drag at the chosen cap.
            // The per-step limiter still defines acceleration, not this ceiling.
            float maximum=Math.Max(spec.Speed,GroundMobilityTrial.ReverseLimit(v))/3.6f;
            entry.AppliedTorque=Math.Max(entry.PreviousTorque,v.rb.mass*(spec.Acceleration+entry.LossCoefficient*maximum+GroundAccelerationPolicy.MaxGradeAllowance)/inverse);
            entry.AppliedResponse=entry.PreviousResponse*entry.AppliedTorque/entry.PreviousTorque;
            entries.Add(v.Pointer,entry);v.maxKmhSpeed=spec.Speed;
            v.maxMotorTorque=entry.AppliedTorque;v.accelerationSpeed=entry.AppliedResponse;
            Compatibility.Report("GroundAcceleration",v.name_id??"","APPLIED",$"speed={spec.Speed}km/h;a0={spec.Acceleration}m/s2;curve={(entry.Envelope?"net-v1":"tail-v4")};stages={GroundAccelerationStages.Label(spec.Stages)};referenceTonnes={spec.ReferenceTonnes};tailStrength={spec.TailStrength};lossCoefficient={entry.LossCoefficient};grade=85% capped 3m/s2;bodyMass={v.rb.mass};sumInverseWheelRadii={inverse};near/simple/damaged/reverse covered");
        }
        catch(Exception error){Fail(vehicle,error);}
    }
    internal static void Forget(IntPtr pointer)=>entries.Remove(pointer);
    internal static void AfterTorque(VehicleWithWheels vehicle)
    {
        if(enabled&&entries.ContainsKey(vehicle.Pointer))vehicle.curTorque=LimitTorque(vehicle,vehicle.curTorque);
    }
    private static void Fail(Vehicle vehicle,Exception error)
    {
        if(entries.Remove(vehicle.Pointer,out var e))try{Restore(e);}catch{}
        Compatibility.Error("GroundAcceleration",vehicle.name_id??"",error);
    }
    internal static float LimitTorque(VehicleWithWheels v,float torque,GroundMotion.State? knownState=null)
    {
        if(!enabled||torque==0||!entries.TryGetValue(v.Pointer,out var e))return torque;
        try
        {
            var body=v.rb;
            if(body==null||v.drivingSimple||body.isKinematic||ResourcesManager.IsMainMenu||Time.timeScale<=0
                ||v.floatingObject is {} water&&(water.OnWater||water.IsEnteringWater())){e.Feedback.Reset();return torque;}
            var forward=v.transform.forward;
            float speed=Vector3.Dot(body.velocity,forward);
            if(speed*Math.Sign(torque)<0){e.Feedback.Reset();return torque;}
            float limit=(torque<0?GroundMobilityTrial.ReverseLimit(v):e.Spec.Speed)/3.6f;
            float grade=0;
            bool canAccelerate=v.engineStarted&&!v.vehicleDisabled&&!v.brakeInput&&!v.isBraking;
            var command=canAccelerate?v.movingDir:Vector2.zero;
            bool? groundContact=null;
            float? uphillRead=null;
            if(canAccelerate&&command.y*Math.Sign(torque)>.01f)
            {
                float uphill=-Vector3.Dot(Physics.gravity,forward)*Math.Sign(torque);
                uphillRead=uphill;
                if(uphill>.02f)
                {
                    groundContact=false;
                    foreach(var wheel in e.Wheels)if(wheel!=null&&wheel.enabled&&wheel.isGrounded)
                    {groundContact=true;grade=GroundAccelerationPolicy.GradeAllowance(uphill);break;}
                }
            }
            float mass=body.mass;
            float result=GroundAccelerationPolicy.Torque(torque,mass,e.InverseRadii,e.Spec.Acceleration,speed,limit,e.Spec.ReferenceTonnes,e.Spec.TailStrength,e.LossCoefficient,grade);
            if(e.Envelope)
            {
                float along=speed*Math.Sign(torque);
                float target=GroundAccelerationEnvelope.Acceleration(e.Spec,along,limit);
                float uphill=uphillRead??-Vector3.Dot(Physics.gravity,forward)*Math.Sign(torque);
                float cap=GroundAccelerationEnvelope.Torque(Math.Sign(torque)*float.MaxValue,mass,e.InverseRadii,e.Spec,speed,limit,e.LossCoefficient,grade,e.Feedback.Correction);
                bool stable=along>.5f&&along<limit&&canAccelerate
                    &&command.y*Math.Sign(torque)>.5f&&Math.Abs(command.x)<.05f
                    &&body.angularVelocity.sqrMagnitude<.01f&&(knownState??GroundMotion.Find(v))?.HasDamage!=true
                    &&Math.Abs(torque)>=Math.Abs(cap)*.98f;
                bool grounded=false;
                if(stable)
                {
                    if(groundContact.HasValue)grounded=groundContact.Value;
                    else foreach(var wheel in e.Wheels)if(wheel!=null&&wheel.enabled&&wheel.isGrounded){grounded=true;break;}
                }
                float correction=e.Feedback.Sample(Time.fixedTime,along,target+grade-uphill,uphill,Math.Sign(torque),stable&&grounded,e.Spec.Acceleration);
                result=GroundAccelerationEnvelope.Torque(torque,mass,e.InverseRadii,e.Spec,speed,limit,e.LossCoefficient,grade,correction);
            }
            return result;
        }
        catch(Exception error){Fail(v,error);return torque;}
    }
    internal static void Simple(VehicleSimpleDrive simple,ref float throttle,float brake)
    {
        var v=simple.veh;
        if(!enabled||v==null||Math.Abs(throttle)<=.01f||brake>.01f||!entries.TryGetValue(v.Pointer,out var e))return;
        try
        {
            e.Feedback.Reset();
            if(!v.engineStarted||v.vehicleDisabled||v.rb==null||ResourcesManager.IsMainMenu||Time.timeScale<=0
                ||v.floatingObject is {} water&&(water.OnWater||water.IsEnteringWater()))return;
            float speed=Vector3.Dot(v.rb.velocity,v.transform.forward);
            float maximum=Math.Min(v.maxKmhSpeed,throttle<0?GroundMobilityTrial.ReverseLimit(e.Vehicle):e.Spec.Speed)/3.6f;
            var motion=GroundMotion.Find(v);
            float mobility=(motion?.DriveFactor??1)*(motion?.SingleBrokenTrack==true?.5f:1);
            throttle=e.Envelope?GroundAccelerationEnvelope.SimpleThrottle(throttle,speed,maximum,e.Spec,Time.fixedDeltaTime,mobility)
                :GroundAccelerationPolicy.SimpleThrottle(throttle,speed,maximum,e.Spec.Acceleration,Time.fixedDeltaTime,e.Spec.ReferenceTonnes,e.Spec.TailStrength,mobility);
        }
        catch(Exception error){Fail(v,error);}
    }
    internal static void Clear()
    {
        enabled=false;
        foreach(var e in entries.Values)try{Restore(e);}catch{}
        entries.Clear();
    }
    private static void Restore(Entry e)
    {
        if(e.Vehicle==null)return;
        if(e.Vehicle.maxKmhSpeed==e.Spec.Speed)e.Vehicle.maxKmhSpeed=e.PreviousSpeed;
        if(e.Vehicle.maxMotorTorque==e.AppliedTorque)e.Vehicle.maxMotorTorque=e.PreviousTorque;
        if(e.Vehicle.accelerationSpeed==e.AppliedResponse)e.Vehicle.accelerationSpeed=e.PreviousResponse;
    }
    internal static bool WaterOriginal(VehicleWithWheels vehicle,out float torque,out float response)
    {
        torque=response=0;if(!entries.TryGetValue(vehicle.Pointer,out var e))return false;
        torque=e.PreviousTorque;response=e.PreviousResponse;return true;
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class GroundAccelerationStart
{
    [HarmonyPriority(Priority.Last-20)]
    private static void Postfix(Vehicle __instance)=>GroundAccelerationTrial.Register(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundAccelerationDestroy
{private static void Prefix(Vehicle __instance)=>GroundAccelerationTrial.Forget(__instance.Pointer);}
[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.RefreshCurTorque))]
internal static class GroundAccelerationTorque
{private static void Postfix(VehicleWithWheels __instance)=>GroundAccelerationTrial.AfterTorque(__instance);}
[HarmonyPatch(typeof(VehicleSimpleDrive),nameof(VehicleSimpleDrive.Tick))]
internal static class GroundAccelerationSimple
{
    [HarmonyPriority(Priority.Last-20)]
    private static void Prefix(VehicleSimpleDrive __instance,ref float __0,float __2,out float __state)
    {
        __state=float.NaN;float input=__0,limited=input;
        GroundAccelerationTrial.Simple(__instance,ref limited,__2);
        if(limited==input||input==0||__instance.veh==null)return;
        // Native Tick treats |throttle| <= .01 as coasting. A small normalized
        // target must change the temporary speed limit, not fall into that deadzone.
        __state=__instance.veh.maxKmhSpeed;
        __instance.veh.maxKmhSpeed=__state*Math.Abs(limited/input);
    }
    [HarmonyPriority(Priority.First+20)]
    private static Exception? Finalizer(VehicleSimpleDrive __instance,float __state,Exception? __exception)
    {if(float.IsFinite(__state)&&__instance.veh!=null)__instance.veh.maxKmhSpeed=__state;return __exception;}
}
