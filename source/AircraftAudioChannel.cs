using UnityEngine;

namespace ERRFO;

internal sealed class AircraftAudioChannel
{
    internal AircraftAudioPhase Phase { get; private set; }
    internal bool Active => Phase != AircraftAudioPhase.Idle;
    private readonly AudioSource source;
    private readonly AudioClip? attack,tail;
    private readonly AudioClip loop;
    private readonly bool eventShots,autoRelease;
    private readonly float eventAttackGain, releaseGain;
    private bool paused, released;
    private float lastLevel;
    private double releaseAt, pausedAt;
    private readonly GunTailVoice? decay;
    private readonly AircraftScheduledShots? scheduledShots;
    internal AircraftAudioChannel(AudioSource source, AudioClip? attack, AudioClip loop, AudioClip? tail, bool eventShots = false, float eventAttackGain = 1f, bool autoRelease = false, bool useScheduledShots = true)
    { this.source = source; this.attack = SoundOverride.Optional(attack); this.loop = SoundOverride.Voice(loop); this.tail = SoundOverride.Optional(tail); this.eventShots = eventShots; this.eventAttackGain = eventAttackGain; this.autoRelease = autoRelease;
        // The clean cannon tail starts well after the recorded burst.
        // Compensate the lower level of this late section only.
        releaseGain = tail != null && tail.name.EndsWith("FLAK38_Fire_End", StringComparison.Ordinal) ? 1.8f : 1f;
        if (tail != null) decay = new GunTailVoice(source);
        if(useScheduledShots && eventShots && (loop.name is "FLAK38_Fire_Loop" or "Dist_Flak38_440RPM_Loop"))scheduledShots=new(source);
    }
    internal void Prime(AudioClip? shot)
    {PrimeSource(source,shot);if(shot!=null)scheduledShots?.Prime(shot);}
    private float ShotVolume(float stock) => MathF.Min(.95f, stock * eventAttackGain);
    internal static void PrimeSource(AudioSource source, AudioClip? oneShot)
    {
        bool mute = source.mute,loop = source.loop; float volume = source.volume;
        try
        {
            source.mute = true; source.volume = 0; source.loop = false;
            if (oneShot != null) source.PlayOneShot(oneShot, 0); else source.Play();
            source.Stop();
        }
        finally { source.Stop(); source.mute = mute; source.loop = loop; source.volume = volume; }
    }

    internal void Begin(float pitch, double scheduled = 0)
    {
        paused = false;
        released = false;
        source.pitch = pitch;
        Enter(AircraftAudioPolicy.Begin(attack != null), scheduled);
    }
    // Only a real projectile event calls this method. Cannon overlap slots
    // retain complete attacks while sharing the volley's DSP start; other
    // existing single-shot materials keep PlayOneShot. Never a repeating loop.
    internal void BeginShot(AudioClip shot, float pitch, float volume, double scheduled = 0)
    {
        if (!eventShots) throw new InvalidOperationException("Loop channel cannot emit cannon shot events");
        if (source == null || shot == null) throw new InvalidOperationException("Aircraft cannon source or finite shot asset was destroyed");
        released = false;
        paused = false; Phase = AircraftAudioPhase.Loop;
        source.loop = false; source.pitch = pitch; source.volume = ShotVolume(volume);
        bool onClock = scheduledShots != null && scheduled > 0;
        // Keep the decay behind the transient, including the 20 ms lead
        // used to align real scheduled cannon shots. A fast repeat may
        // merge the two release edges, but cannot play a tail before a shot.
        if (tail != null)
            releaseAt = (onClock ? scheduled : AudioSettings.dspTime)
                + Math.Min(.065, shot.length * .65) / Math.Max(.001f, Math.Abs(pitch));
        if (onClock) scheduledShots!.Begin(shot, pitch, ShotVolume(volume), scheduled);
        else source.PlayOneShot(shot);
    }
    internal void EndLoop(double end)
    {
        if (!eventShots && Phase == AircraftAudioPhase.Loop && source != null)
            source.SetScheduledEndTime(end);
    }

    internal void Release()
    {
        if (released || tail == null || Phase is AircraftAudioPhase.Idle or AircraftAudioPhase.Tail) return;
        if (eventShots && AudioSettings.dspTime < releaseAt) return;
        released = true;
        decay!.Play(source, tail, lastLevel, ResourcesManager.TimeScalePitch, releaseGain);
    }

    private void Enter(AircraftAudioPhase next, double scheduled = 0)
    {
        if (next == AircraftAudioPhase.Tail) Release();
        source.Stop(); Phase = next;
        if (next is AircraftAudioPhase.Idle or AircraftAudioPhase.Tail) return;
        source.clip = next == AircraftAudioPhase.Attack ? attack : loop;
        source.loop = next == AircraftAudioPhase.Loop;
        // Delayed copies of the SAME recording cause comb filtering. Start
        // every barrel at sample zero on the shared DSP timestamp; gun count
        // changes level, while preserving the full loop's spectral shape.
        source.timeSamples = 0;
        if (scheduled > 0) source.PlayScheduled(scheduled); else source.Play();
    }
    internal void Tick(float pitch, float volume, bool stop, float fade, bool pause)
    {
        if (!Active) { source.volume = 0; return; }
        lastLevel = volume;
        if (decay?.Active == true) decay.Tick(source, volume, ResourcesManager.TimeScalePitch, pause);
        if (Phase == AircraftAudioPhase.Tail)
        {
            if (decay?.Active != true) Phase = AircraftAudioPhase.Idle;
            return;
        }
        source.pitch = pitch;
        if (pause != paused)
        {
            if (pause) { pausedAt = AudioSettings.dspTime; source.Pause(); }
            else
            {
                if (releaseAt > pausedAt) releaseAt += AudioSettings.dspTime - pausedAt;
                source.UnPause();
            }
            paused = pause;
        }
        if (eventShots)
        {
            scheduledShots?.Tick(pitch,Phase==AircraftAudioPhase.Loop?ShotVolume(volume):0,pause);
            bool shotsPlaying=source.isPlaying||(scheduledShots?.Active??false);
            // Never stop an emitted shot. Start the residual under its last
            // pulse, without waiting for every overlapping slot to fall idle.
            if (!pause && (stop || (autoRelease && !shotsPlaying)))
            {
                Release();
                if (!shotsPlaying && (released || tail == null)) Phase = decay?.Active == true ? AircraftAudioPhase.Tail : AircraftAudioPhase.Idle;
            }
            source.volume = Phase == AircraftAudioPhase.Loop ? ShotVolume(volume) : 0;
            return;
        }
        // A short trigger press must not truncate the attack before its first
        // transient. Let the FULL original attack finish, then play the tail.
        if (!pause)
        {
            if (stop && Phase == AircraftAudioPhase.Loop && fade < 1f) Release();
            var next = AircraftAudioPolicy.Advance(Phase, !source.isPlaying, stop, fade <= 0, tail != null);
            if (next != Phase) Enter(next);
        }
        source.volume = Phase is AircraftAudioPhase.Idle or AircraftAudioPhase.Tail ? 0 : volume * (Phase == AircraftAudioPhase.Loop && stop ? fade : 1);
    }
}

