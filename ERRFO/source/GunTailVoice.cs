// A release is a finite sound, never part of the transport stopped on the
// next trigger pull. One extra component per material, on the same muzzle;
// neither a new GameObject per shot nor a timer that can fire more shots.
using UnityEngine;

namespace ERRFO;

internal sealed class GunTailVoice
{
    private readonly AudioSource voice;
    private bool active, paused;
    internal bool Active => active;

    internal GunTailVoice(AudioSource owner)
    {
        voice = owner.gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.loop = false;
        voice.volume = 0;
        voice.outputAudioMixerGroup = owner.outputAudioMixerGroup;
        voice.rolloffMode = owner.rolloffMode;
        if (owner.rolloffMode == AudioRolloffMode.Custom)
            voice.SetCustomCurve(AudioSourceCurveType.CustomRolloff, owner.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
        voice.minDistance = owner.minDistance;
        voice.maxDistance = owner.maxDistance;
        voice.panStereo = owner.panStereo;
        voice.spread = owner.spread;
        voice.dopplerLevel = owner.dopplerLevel;
        voice.reverbZoneMix = owner.reverbZoneMix;
        voice.bypassEffects = owner.bypassEffects;
        voice.bypassListenerEffects = owner.bypassListenerEffects;
        voice.bypassReverbZones = owner.bypassReverbZones;
        voice.ignoreListenerPause = owner.ignoreListenerPause;
        voice.ignoreListenerVolume = owner.ignoreListenerVolume;
    }

    internal void Play(AudioSource owner, AudioClip clip, float level, float pitch, float gain = 1f)
    {
        Apply(owner, level, pitch);
        // Only a release edge can enqueue a tail. Rapid taps leave the prior
        // decay playing, with headroom for the overlap.
        voice.PlayOneShot(clip, gain * (active && voice.isPlaying ? .75f : 1f));
        active = true;
    }

    private void Apply(AudioSource owner, float level, float pitch)
    {
        voice.volume = Math.Clamp(level, 0, 1);
        voice.pitch = pitch;
        voice.spatialBlend = owner.spatialBlend;
        voice.priority = owner.priority;
        voice.mute = owner.mute;
    }

    internal void Tick(AudioSource owner, float level, float pitch, bool pause)
    {
        if (!active) return;
        if (pause != paused)
        {
            if (pause) voice.Pause(); else voice.UnPause();
            paused = pause;
        }
        if (paused) return;
        if (!voice.isPlaying) { active = false; return; }
        Apply(owner, level, pitch);
    }
}
