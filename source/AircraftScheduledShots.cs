using UnityEngine;

namespace ERRFO;

// Fixed, prewarmed overlap slots keep complete cannon attacks, with the SAME
// DSP start across a volley. No runtime GameObject allocation or repeating loop.
internal sealed class AircraftScheduledShots
{
    private readonly AudioSource owner;
    private readonly AudioSource[] slots=new AudioSource[3];
    private readonly double[] ends=new double[3];
    private int cursor;
    private bool paused;
    private double pauseStart;
    private float lastPitch=float.NaN,lastVolume=float.NaN,lastBlend=float.NaN;
    private int lastPriority=-1;
    private bool lastMute;
    internal AircraftScheduledShots(AudioSource owner)
    {
        this.owner=owner;
        for(int i=0;i<slots.Length;i++)
        {
            var go=new GameObject("ERRFO_CannonShotSlot"+i);go.transform.SetParent(owner.transform,false);
            var source=slots[i]=go.AddComponent<AudioSource>();source.playOnAwake=false;source.loop=false;
            source.outputAudioMixerGroup=owner.outputAudioMixerGroup;source.rolloffMode=owner.rolloffMode;
            if(owner.rolloffMode==AudioRolloffMode.Custom)source.SetCustomCurve(AudioSourceCurveType.CustomRolloff,owner.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            source.minDistance=owner.minDistance;source.maxDistance=owner.maxDistance;source.panStereo=0;source.spread=0;
            source.dopplerLevel=owner.dopplerLevel;source.reverbZoneMix=owner.reverbZoneMix;
            source.bypassEffects=owner.bypassEffects;source.bypassListenerEffects=owner.bypassListenerEffects;
            source.bypassReverbZones=owner.bypassReverbZones;source.ignoreListenerVolume=owner.ignoreListenerVolume;
            source.volume=0;
        }
    }
    internal bool Active
    {
        get
        {
            if(paused)return true;
            double now=AudioSettings.dspTime;
            for(int i=0;i<slots.Length;i++)if(ends[i]>now||slots[i].isPlaying)return true;
            return false;
        }
    }
    internal void Prime(AudioClip clip)
    {foreach(var slot in slots){slot.clip=clip;AircraftAudioChannel.PrimeSource(slot,null);}}
    internal void Begin(AudioClip clip,float pitch,float volume,double start)
    {
        int index=cursor++%slots.Length;var source=slots[index];source.Stop();
        source.clip=clip;source.pitch=pitch;source.volume=volume;source.spatialBlend=owner.spatialBlend;
        source.priority=owner.priority;source.mute=owner.mute;source.timeSamples=0;
        ends[index]=start+clip.length/Math.Max(.001,Math.Abs(pitch));
        source.PlayScheduled(start);
    }
    internal void Tick(float pitch,float volume,bool pause)
    {
        if(pause!=paused)
        {
            if(pause){pauseStart=AudioSettings.dspTime;foreach(var slot in slots)slot.Pause();}
            else{double delay=AudioSettings.dspTime-pauseStart;for(int i=0;i<slots.Length;i++){if(ends[i]>pauseStart)ends[i]+=delay;slots[i].UnPause();}}
            paused=pause;
        }
        float blend=owner.spatialBlend;int priority=owner.priority;bool mute=owner.mute;
        if(pitch==lastPitch&&volume==lastVolume&&blend==lastBlend&&priority==lastPriority&&mute==lastMute)return;
        double now=AudioSettings.dspTime;
        for(int i=0;i<slots.Length;i++)
        {
            var slot=slots[i];
            if(!paused&&ends[i]<=now&&!slot.isPlaying)continue;
            if(pitch!=lastPitch)slot.pitch=pitch;
            if(volume!=lastVolume)slot.volume=volume;
            if(blend!=lastBlend)slot.spatialBlend=blend;
            if(priority!=lastPriority)slot.priority=priority;
            if(mute!=lastMute)slot.mute=mute;
        }
        lastPitch=pitch;lastVolume=volume;lastBlend=blend;lastPriority=priority;lastMute=mute;
    }
}
