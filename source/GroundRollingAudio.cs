using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// TankTrucksSound is the native running-gear component (also used for wheels).
// Keep its per-vehicle clip, transform, mixer and attenuation; only replace the
// engineStarted gate while a vehicle is physically coasting without power.
internal static class GroundRollingAudio
{
    internal sealed class Lease
    {
        internal readonly AudioSource Source;
        internal readonly IntPtr SourceId;
        internal readonly Transform Transform;internal readonly GameObject Object;
        internal readonly float Pitch,Volume,Blend;
        internal float NextCheck;
        internal Lease(AudioSource source)
        {Source=source;SourceId=source.Pointer;Transform=source.transform;Object=source.gameObject;Pitch=source.pitch;Volume=source.volume;Blend=source.spatialBlend;}
        internal void Release()
        {
            if(Source==null)return;
            Source.Stop();Source.pitch=Pitch;Source.volume=Volume;Source.spatialBlend=Blend;
        }
    }
    private static bool Powered(GroundMotion.State state)
    {
        // Same conjunction as the shared power rule, cheap rejecting fields
        // first. Vitals has no mutation side effect and need not be read when
        // this source cannot be engine-powered in the first place.
        if(!state.Engine.Requested||!state.Vehicle.engineStarted||state.Vehicle.vehicleDisabled)
        {return false;}
        return GroundDriver.Vitals(state).Alive;
    }
    internal static bool BeforeUpdate(TankTrucksSound emitter)
    {
        var state=GroundMotion.Find(emitter.connectedVehicle);
        if(state==null||state.RollingAudioFailed)return true;
        try
        {
            var v=state.Vehicle;var key=emitter.Pointer;
            if(Powered(state))
            {
                if(state.RollingSources.Remove(key,out var old)){old.Release();emitter.nextUpdate=0;}
                return true;
            }
            var source=emitter.tracksAudioSource;
            // Keep source replacement/destruction and powered handoff live.
            // Clip, range, motion and contact sampling share the original 50ms cadence.
            if(source==null)return true;
            float now=Time.unscaledTime;
            bool same=state.RollingSources.TryGetValue(key,out var lease)&&lease.SourceId==source.Pointer;
            if(same&&now<lease!.NextCheck)
            {return false;}
            if(source.clip==null)return true;
            if(!same)
            {
                lease?.Release();lease=new Lease(source);state.RollingSources[key]=lease;
            }
            lease!.NextCheck=now+.05f;
            var body=v.rb;
            bool audible=!state.NativeMenuDisable&&!ResourcesManager.IsMainMenu
                &&Time.timeScale>0&&!Pause.IsTimePaused()&&v.gameObject.activeInHierarchy
                &&body!=null&&!v.drivingSimple&&lease.Object.activeInHierarchy;
            if(audible)
            {
                var camera=ResourcesManager.mainCamera;
                float range=source.maxDistance;
                audible=camera!=null&&(lease.Transform.position-camera.transform.position).sqrMagnitude<range*range;
            }
            float speed=0;
            if(audible)
            {
                var up=v.transform.up;
                speed=Vector3.ProjectOnPlane(body!.velocity,up).magnitude;
                speed=Math.Max(speed,Math.Abs(Vector3.Dot(body.angularVelocity,up))*state.TrackSpacing*.5f);
            }
            bool grounded=false;
            if(audible&&speed>.08f)foreach(var wheel in state.Wheels)
                if(wheel.Collider.enabled&&wheel.Collider.isGrounded){grounded=true;break;}
            if(!grounded||speed<=.08f)
            {
                if(source.isPlaying)source.Stop();
                return false;
            }
            // Native running-gear pitch uses clamp(4 * movementMult, .4, 1).
            // Use measured travel/pivot speed here, never retained driver input.
            float movement=(float)Math.Sqrt(Math.Clamp(speed/Math.Max(1,v.maxKmhSpeed/3.6f),0,1));
            source.pitch=Math.Clamp(4*movement,.4f,1);
            source.volume=Math.Clamp(SavableData.Settings.system.fxsVolume,0,1);
            source.spatialBlend=1;
            if(!source.isPlaying)source.Play();
            if(state.RollingReports<4&&state.RollingReason!=source.clip.name)
            {
                state.RollingReports++;state.RollingReason=source.clip.name;
            }
            return false;
        }
        catch(Exception error)
        {
            state.RollingAudioFailed=true;Dispose(state);
            Compatibility.Error("GroundMotion","native-running-gear-audio-disabled",error);return true;
        }
    }
    internal static void Dispose(GroundMotion.State state)
    {
        foreach(var lease in state.RollingSources.Values)
            try{lease.Release();}catch(Exception error){Compatibility.Error("GroundMotion","restore-running-gear-source",error);}
        state.RollingSources.Clear();
    }
}

[HarmonyPatch(typeof(TankTrucksSound),nameof(TankTrucksSound.Update))]
internal static class GroundRollingAudioPatch
{
    private static bool Prefix(TankTrucksSound __instance)=>GroundRollingAudio.BeforeUpdate(__instance);
}
