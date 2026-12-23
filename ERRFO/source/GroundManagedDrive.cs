using System.Runtime.InteropServices;
using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

// Own the affected near-physics step, rather than undoing the parking branch
// after it has already run. Vehicle.FixedUpdate is nonvirtual in both current
// game and interop, so this preserves its ownership/driver/network refresh once
// without recursively entering VehicleWithWheels.FixedUpdate.
internal static class GroundManagedDrive
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float ReadDamping(IntPtr wheel);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void WriteDamping(IntPtr wheel,float value);
    private static ReadDamping? readDamping;
    private static WriteDamping? writeDamping;
    private static bool dampingUnavailable;
    private static bool available;
    internal static void Initialize()
    {
        var refresh=typeof(Vehicle).GetMethod(nameof(Vehicle.FixedUpdate),BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly);
        available=refresh!=null&&!refresh.IsVirtual;
        Compatibility.Report("GroundMotion","near-controller",available?"APPLIED":"CHANGED_BLOCKED",
            available?"nonvirtual Vehicle.FixedUpdate verified;affected tracked chassis use one owner for near movement":"base driver/network refresh is missing or virtual;native controller retained");
    }

    internal static bool OwnsPhysics(GroundMotion.State state)
    {
        var q=state.DriverQueries;
        if(q.Depth==0)return ReadOwnsPhysics(state);
        if(!q.PhysicsRead){q.Physics=ReadOwnsPhysics(state);q.PhysicsRead=true;}
        return q.Physics;
    }
    private static bool ReadOwnsPhysics(GroundMotion.State state)
    {
        var v=state.Vehicle;
        return !state.NativeMenuDisable&&!ResourcesManager.IsMainMenu&&Time.timeScale>0&&!Pause.IsTimePaused()
            &&state.OwnerObject.activeInHierarchy&&v.IsPhysicsEnabled&&!v.drivingSimple&&v.rb is {} body&&body!=null&&!body.isKinematic
            &&GroundDriver.Owns(state)
            &&!(v.floatingObject is {} water&&(water.OnWater||water.IsEnteringWater()))
            &&(v.simpleDrive is not {} simple||simple==null||!v.IsLodded(simple.lodSwitchDistance));
    }
    internal static bool Powered(GroundMotion.State state)
    {
        var v=state.Vehicle;
        return GroundDriver.Vitals(state).Alive
            &&!v.vehicleDisabled&&v.engineStarted&&state.Engine.Requested;
    }
    internal static bool ShouldOwn(GroundMotion.State state)
    {
        var v=state.Vehicle;
        // An untouched engine awaiting its original automatic startup must keep
        // the native controller. Do not strand newly spawned AI vehicles.
        bool need=state.AnyBroken||state.AiThrottleBlocked&&!GroundMotion.PlayerDriving(state)||!state.Engine.Requested||!GroundDriver.Vitals(state).Alive
            ||(!GroundDriver.HasLiveControl(state)&&(v.engineStarted||v.rb!=null&&v.rb.velocity.sqrMagnitude>.01f));
        return available&&need&&OwnsPhysics(state);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static bool Prepare(GroundMotion.State state)
    {
        using var queries=GroundDriver.Query(state);
        var v=state.Vehicle;
        GroundDriver.Observe(state);
        if(!ShouldOwn(state))
        {
            if(state.ManagedNative)state.NativeReleasePending=true;
            if(state.ManagedNative||state.RollingLease||state.DragLease)Release(state);
            if(state.NativeReleasePending&&OwnsPhysics(state))ReleaseParking(state);
            return false;
        }
        bool entering=!state.ManagedNative;
        state.ManagedNative=true;state.NativeReleasePending=false;
        GroundDriver.Invalidate(state);
        ((Vehicle)v).FixedUpdate();
        GroundDriver.Invalidate(state);
        GroundDriver.Observe(state);
        if(entering)v.SetWheelsEnabled(true);
        if(v.wheelReseats is {} reseats&&reseats.Count>0)v.TickWheelReseat();
        ReadContact(state);
        int brokenMask=(state.Left?.Broken==true?1:0)|(state.Right?.Broken==true?2:0);
        var tangent=Vector3.ProjectOnPlane(v.rb.velocity,state.MotionNormal);
        state.TrackStop.Observe(brokenMask,tangent.magnitude,Time.time,state.MotionGrounded);
        bool driver=GroundDriver.HasControl(state);
        if(state.DeathInputActive&&!GroundDriver.HasLiveControl(state))v.movingDir=state.DeathInput;
        if(GroundMotion.PlayerDriving(state))
        {
            var input=state.PlayerInput;GroundMotion.FilterInput(v,ref input,false,state);v.movingDir=input;
        }
        if(!GroundMotion.PlayerDriving(state)&&GroundDamagedAim.Command(state,out var pivot))v.movingDir=pivot;
        if(!driver||state.AiThrottleBlocked&&!GroundMotion.PlayerDriving(state)||state.PlayerThrottleCut&&GroundMotion.PlayerDriving(state))
            v.movingDir=Vector2.zero;
        if(GroundDriver.HasLiveControl(state)&&state.Engine.Requested&&!state.Engine.ForcedOff&&GroundDriver.Vitals(state).Alive
            &&!v.engineStarted&&!v.engineStarting){v.StartEngine();GroundDriver.Invalidate(state);}
        if(Powered(state)&&driver)v.RefreshCurTorque();else v.curTorque=0;
        state.ManagedCommand=v.movingDir;state.ManagedDriveTorque=v.curTorque;
        GroundDriver.Remember(state);
        return true;
    }
    private static bool WheelDamping(WheelCollider wheel,out float value)
    {
        value=0;if(dampingUnavailable)return false;
        try
        {
            readDamping??=IL2CPP.ResolveICall<ReadDamping>("UnityEngine.WheelCollider::get_wheelDampingRate");
            writeDamping??=IL2CPP.ResolveICall<WriteDamping>("UnityEngine.WheelCollider::set_wheelDampingRate");
            if(readDamping==null||writeDamping==null)throw new MissingMethodException("Wheel damping calls unavailable");
            value=readDamping(wheel.Pointer);return float.IsFinite(value)&&value>=0;
        }
        catch(Exception error){dampingUnavailable=true;Compatibility.Error("GroundMotion","free-wheel-damping-unavailable",error);return false;}
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static void Rolling(GroundMotion.State state,bool coast)
    {
        bool free=state.ManagedNative&&(coast||state.SingleBrokenTrack);
        if(!free&&!state.RollingLease&&!state.DragLease)return;
        foreach(var row in state.Wheels)
        {
            if(!free&&!row.DampingLease)continue;
            if(!WheelDamping(row.Collider,out float value))continue;
            if(free)
            {
                if(!row.DampingLease){row.OriginalDamping=value;row.AppliedDamping=Math.Min(value,.02f);row.DampingLease=true;}
                if(value!=row.AppliedDamping)writeDamping!(row.Collider.Pointer,row.AppliedDamping);
            }
            else
            {
                if(Math.Abs(value-row.AppliedDamping)<.00001f)writeDamping!(row.Collider.Pointer,row.OriginalDamping);
                row.DampingLease=false;
            }
        }
        state.RollingLease=free;
        var body=state.Vehicle.rb;if(body==null)return;
        if(state.ManagedNative&&coast)
        {
            if(!state.DragLease){state.OriginalDrag=body.drag;state.AppliedDrag=Math.Min(state.OriginalDrag,.08f);state.DragLease=true;}
            body.drag=state.AppliedDrag;
        }
        else if(state.DragLease)
        {
            if(Math.Abs(body.drag-state.AppliedDrag)<.00001f)body.drag=state.OriginalDrag;
            state.DragLease=false;
        }
    }
    internal static void AfterWheeled(GroundMotion.State state)
    {
        using var queries=GroundDriver.Query(state);
        if(state.Tank||!state.ManagedNative||!OwnsPhysics(state))return;
        var v=state.Vehicle;v.RefreshWheelsRPM();
        if(state.BrokenTrack){AfterTracked(state,state.NativeRotationSpeed);return;}
        if(!state.MotionGrounded)return;
        var body=v.rb;
        var velocity=Vector3.ProjectOnPlane(body.velocity,state.MotionNormal);
        bool drive=Powered(state)&&GroundDriver.HasControl(state)&&Math.Abs(state.ManagedCommand.y)>.01f
            &&!(GroundMotion.PlayerDriving(state)?state.PlayerThrottleCut:state.AiThrottleBlocked);
        if(!drive&&velocity.sqrMagnitude>.000001f)
        {
            float speed=velocity.magnitude;
            body.AddForce(-velocity.normalized*GroundMotionPolicy.ResistanceForce(body.mass,speed,GroundMotionPolicy.CoastDeceleration(speed),Time.fixedDeltaTime),ForceMode.Force);
        }
    }
    private static void ReadContact(GroundMotion.State state)
    {
        // WheelHit contains an object reference and is a boxed ValueType in
        // current interop. Its generated out wrapper passes only an IntPtr
        // slot to the native struct writer. Never call GetGroundHit through
        // that wrapper: it corrupts the managed stack. isGrounded is scalar.
        state.MotionGrounded=false;state.DamagedTrackGrounded=false;
        int damagedSide=state.SingleBrokenTrack?(state.Left?.Broken==true?0:1):-1;
        foreach(var row in state.Wheels)
        {
            if(damagedSide>=0&&state.MotionGrounded&&row.Side!=damagedSide)continue;
            if(!row.Collider.enabled||!row.Collider.isGrounded)continue;
            state.MotionGrounded=true;
            if(row.Side==damagedSide&&row.Tire==null)state.DamagedTrackGrounded=true;
            if(damagedSide<0||state.DamagedTrackGrounded)break;
        }
        // Approximate the supporting plane with chassis attitude. Do not add
        // another native struct-out call just to refine rolling resistance.
        state.MotionNormal=state.Chassis.up;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static void AfterTank(VehicleTank vehicle,float originalRotation,GroundMotion.State? knownState=null)
    {
        var state=knownState??GroundMotion.Find(vehicle);
        if(state!=null)AfterTracked(state,originalRotation);
    }
    private static void AfterTracked(GroundMotion.State state,float originalRotation)
    {
        using var queries=GroundDriver.Query(state);
        if(!state.ManagedNative)return;
        var vehicle=state.Vehicle;var tank=state.Tracked;
        if(tank!=null)tank.curRotationSpeed=0;
        if(!OwnsPhysics(state)||!state.MotionGrounded)return;
        try
        {
            var body=vehicle.rb;float dt=Time.fixedDeltaTime;
            var chassis=state.Chassis;
            Vector3 up=state.MotionNormal;
            Vector3 tangent=Vector3.ProjectOnPlane(body.velocity,up);
            float speed=tangent.magnitude,signedSpeed=Vector3.Dot(tangent,chassis.forward);
            var input=GroundMotion.PlayerDriving(state)?state.PlayerInput:vehicle.movingDir;
            bool drive=Powered(state)&&GroundDriver.HasControl(state)
                &&!(GroundMotion.PlayerDriving(state)?state.PlayerThrottleCut:state.AiThrottleBlocked)
                &&!GroundMotion.ManualBrake(state)&&!state.HoldingTrack;
            float throttle=drive?Math.Clamp(input.y,-1,1):0;
            if(state.Tank&&drive&&Math.Abs(throttle)<.01f)throttle=Math.Clamp(input.x,-1,1)*(state.Left?.Broken==true?-1:1);
            bool command=drive&&Math.Abs(throttle)>.01f;
            float deceleration=0;
            if(state.StoppingTrack)deceleration=state.TrackStop.Deceleration(speed,Time.time,dt);
            else if(state.BrokenTrack&&!command)deceleration=Math.Max(2.5f,speed/.2f);
            else if(!command)deceleration=GroundMotionPolicy.CoastDeceleration(speed);
            if(speed>.0001f&&deceleration>0)
                body.AddForce(-tangent.normalized*GroundMotionPolicy.ResistanceForce(body.mass,speed,deceleration,dt),ForceMode.Force);
            if(!state.BrokenTrack&&!state.DeathInputActive)return;
            float target=0;
            if(!state.BrokenTrack&&drive)
                target=Math.Clamp(input.x,-1,1)*Math.Max(0,originalRotation)*40
                    *(1+Math.Clamp(Math.Abs(signedSpeed)/Math.Max(1,vehicle.maxKmhSpeed/3.6f),0,1))*.0174532925f;
            if(state.SingleBrokenTrack)
            {
                bool leftBroken=state.Left?.Broken==true;
                if(state.StoppingTrack)
                {
                    float limit=GroundMotionPolicy.ImpactYawLimit(state.TrackStop.EntrySpeed,state.TrackSpacing)*.0174532925f
                        *GroundMotionPolicy.DamagedTrackYawLimitScale*Math.Clamp(speed/Math.Max(.1f,state.TrackStop.EntrySpeed),0,1);
                    target=GroundMotionPolicy.SingleTrackImpactYaw(leftBroken,signedSpeed,state.TrackSpacing,limit)*state.TrackStop.Ramp(Time.time);
                }
                else if(command)
                    target=GroundMotionPolicy.SingleTrackPoweredYaw(leftBroken,throttle,state.TrackSpacing,vehicle.maxKmhSpeed/3.6f,originalRotation);
            }
            // A dynamic body turns through a bounded angular acceleration. Do
            // not teleport its rotation each step or overwrite pitch/roll.
            float yaw=Vector3.Dot(body.angularVelocity,up);
            if(state.DamagedTrackGrounded&&command&&!state.StoppingTrack)
            {
                Vector3 anchor=chassis.TransformPoint(state.Left?.Broken==true?state.LeftTrackCenter:state.RightTrackCenter);
                Vector3 offset=Vector3.ProjectOnPlane(body.worldCenterOfMass-anchor,up);
                // Only the speed of a pivot about the grounded track is wanted.
                // Cancel downhill acceleration and damp velocity at the anchor.
                Vector3 rotation=up*GroundMotionPolicy.SingleTrackRollingYaw(yaw,target);
                Vector3 pivotVelocity=Vector3.Cross(rotation,offset);
                Vector3 correction=(pivotVelocity-tangent)/Math.Max(.15f,dt)+Vector3.Cross(rotation,pivotVelocity);
                if(body.useGravity)correction-=Vector3.ProjectOnPlane(Physics.gravity,up);
                body.AddForce(Vector3.ClampMagnitude(correction,12f),ForceMode.Acceleration);
            }
            float acceleration=state.SingleBrokenTrack&&state.StoppingTrack
                ?GroundMotionPolicy.ImpactYawAcceleration(yaw,target,dt,state.TrackStop.EntrySpeed,state.TrackSpacing)
                :GroundMotionPolicy.YawAcceleration(yaw,target,dt);
            if(Math.Abs(acceleration)>.0001f)body.AddTorque(up*acceleration,ForceMode.Acceleration);
            if(tank!=null)tank.curRotationSpeed=target*57.29578f/40;
        }
        catch(Exception error){GroundMotion.Fail(state,error);}
    }
    // Native driving can assume that its parkedBrakeApplied flag agrees with
    // the wheel brakes. Our stopped-state brakes are not owned by that flag,
    // so hand them back explicitly before the native movement step runs.
    private static void ReleaseParking(GroundMotion.State state)
    {
        var v=state.Vehicle;
        foreach(var row in state.Wheels){row.Collider.brakeTorque=0;row.Collider.motorTorque=0;}
        v.isBraking=false;v.parkedBrakeApplied=false;v.curTorque=0;state.DamagedTrackTorque=0;
        if(GroundMotion.PlayerDriving(state))
        {var input=state.PlayerInput;GroundMotion.FilterInput(v,ref input,false,state);v.movingDir=input;}
        state.NativeReleasePending=false;v.rb.WakeUp();
    }
    internal static void Release(GroundMotion.State state)
    {
        state.ManagedNative=false;state.ManagedCommand=Vector2.zero;state.ManagedDriveTorque=0;state.TrackStop.Reset();
        state.MotionGrounded=false;state.DamagedTrackGrounded=false;
        try
        {
            // Water mode may have saved our temporary drag before taking over.
            // Preserve its active drag, but restore its eventual land baseline.
            RestoreWaterBaseline(state);
            Rolling(state,false);
        }
        catch(Exception error){Compatibility.Error("GroundMotion","restore-rolling-settings",error);}
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void RestoreWaterBaseline(GroundMotion.State state)
    {
        if(state.DragLease&&state.Vehicle.floatingObject is {} water&&water.OnWater
            &&Math.Abs(water.previousDrag-state.AppliedDrag)<.00001f)water.previousDrag=state.OriginalDrag;
    }
}
