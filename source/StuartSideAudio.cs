using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// The native paired recording has one transport, but needs two spatial origins.
// Keep native attack/loop/tail/LOD scheduling and mirror its current playback.
internal static class StuartSideAudio
{
    private sealed class Pair
    {
        internal readonly TurretGun Gun;
        internal readonly Vehicle Vehicle;
        internal readonly AudioSource Master;
        internal readonly bool OriginalMute;
        internal readonly AudioSource[] Voices;
        private readonly GunTailVoice[] decays;
        private readonly AircraftAudioBank bank;
        private readonly IntPtr nearEnd, farEnd;
        private bool inRelease;
        private float lastLevel;
        internal Pair(TurretGun gun,Vehicle vehicle,AudioSource master,AudioSource[] voices,TurretWeapon weapon)
        {
            Gun=gun;Vehicle=vehicle;Master=master;OriginalMute=master.mute;Voices=voices;
            // Actual paired M1919 recording, not the filtered AN/M2 loop.
            bank=AircraftAudioBank.Get(weapon, AircraftAudioPolicy.Thirty with { Rpm=400, Barrels=2 },
                weapon.fireSound_loop, weapon.fireSound_distance_loop);
            var sounds=SoundOverride.Sounds.Read(weapon).Protected();
            sounds.Write(weapon);
            nearEnd=weapon.fireSound_tail.Pointer;farEnd=weapon.fireSound_distance_tail.Pointer;
            decays=voices.Select(v=>new GunTailVoice(v)).ToArray();
        }
        internal void Tick()
        {
            if(Gun.audioSource?.Pointer!=Master.Pointer)throw new InvalidOperationException("Native sound source replaced");
            Master.mute=true;
            bool pause=Time.timeScale<=.001f;
            bool playing=Master.isPlaying;
            var clip=playing ? Master.clip?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
            bool ending=clip==nearEnd || clip==farEnd;
            if(playing)lastLevel=SoundOverride.Gain(Master.volume,SavableData.Settings.system.fxsVolume,.25f)*.5f;
            for(int i=0;i<Voices.Length;i++)
            {
                var voice=Voices[i];
                if(!ending)Mirror(Master,voice,false);
                else
                {
                    if(voice.isPlaying)voice.Stop();
                    voice.mute=false;voice.spatialBlend=Master.spatialBlend;voice.priority=Master.priority;
                    if(!pause && !inRelease)
                        decays[i].Play(voice,clip==nearEnd?bank.NearTail:bank.FarTail,lastLevel,ResourcesManager.TimeScalePitch);
                }
                if(decays[i].Active && (!ending || inRelease || pause))decays[i].Tick(voice,lastLevel,ResourcesManager.TimeScalePitch,pause);
            }
            if(!pause)inRelease=ending;
        }
        internal void Dispose()
        {
            if(Master!=null)Master.mute=OriginalMute;
            foreach(var voice in Voices)if(voice!=null){voice.Stop();UnityEngine.Object.Destroy(voice.gameObject);}
        }
    }
    private static readonly List<Pair> pairs=new();
    private static readonly HashSet<IntPtr> known=new();
    private static bool ready;
    internal static bool Matches(string vehicle,string gun,string weapon,int barrels)
        =>vehicle=="M3A0 1941 Stuart"&&gun=="FrontMGL"&&weapon=="TWD_Browning30Cal_multi"&&barrels==2;
    internal static void Initialize()
    {
        foreach(var hook in new[]{nameof(StuartSideAudioStartPatch),nameof(StuartSideAudioFxPatch),nameof(StuartSideAudioDestroyPatch)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException(hook);
        ready=true;
    }
    internal static void Prepare(TurretGun gun)
    {
        if(!ready||known.Contains(gun.Pointer)||gun.gameObject.name!="FrontMGL")return;
        var vehicle=gun.rootVehicle??gun.GetRootVehicle();
        if(vehicle==null||gun.weapons?.Length!=1)return;
        var weapon=gun.weapons[0];var positions=weapon?.firePosMulti;
        if(!Matches(vehicle.name_id,gun.gameObject.name,weapon?.data?.name??"",positions?.Length??0))return;
        var master=gun.audioSource;
        if(master==null||positions![0]==null||positions[1]==null)return; // Retry on first real fire.
        known.Add(gun.Pointer);
        var voices=new List<AudioSource>();
        try
        {
            var left=vehicle.transform.InverseTransformPoint(positions[0].position);
            var right=vehicle.transform.InverseTransformPoint(positions[1].position);
            if(left.x*right.x>=0||Math.Abs(left.x-right.x)<1)throw new CompatibilityMismatchException("Side gun muzzle layout changed");
            foreach(var muzzle in positions)voices.Add(Create(master,muzzle));
            SoundOverride.Native(weapon!).Write(weapon!);
            var pair=new Pair(gun,vehicle,master,voices.ToArray(),weapon!);
            Compatibility.Report("StuartSideAudio",vehicle.name_id,"APPLIED",$"paired native recording;two physical emitters X={left.x:F3}/{right.x:F3};gain=0.5 each;native timing/rate/ammunition retained");
            // Do not silence native playback until both voices have been created.
            master.mute=true;
            pairs.Add(pair);
        }
        catch(Exception error)
        {
            foreach(var voice in voices)if(voice!=null)UnityEngine.Object.Destroy(voice.gameObject);
            Compatibility.Error("StuartSideAudio",vehicle.name_id,error);
        }
    }
    private static AudioSource Create(AudioSource master,Transform muzzle)
    {
        var go=new GameObject("ERRFO_StuartSideMG_Audio");
        try
        {
            var voice=go.AddComponent<AudioSource>();voice.playOnAwake=false;voice.volume=0;
            voice.rolloffMode=master.rolloffMode;
            foreach(var curve in new[]{AudioSourceCurveType.CustomRolloff,AudioSourceCurveType.SpatialBlend,AudioSourceCurveType.Spread,AudioSourceCurveType.ReverbZoneMix})
            {var value=master.GetCustomCurve(curve);if(value!=null&&value.length>0)voice.SetCustomCurve(curve,value);}
            voice.minDistance=master.minDistance;voice.maxDistance=master.maxDistance;
            voice.spread=master.spread;voice.dopplerLevel=master.dopplerLevel;voice.reverbZoneMix=master.reverbZoneMix;
            voice.bypassEffects=master.bypassEffects;voice.bypassListenerEffects=master.bypassListenerEffects;
            voice.bypassReverbZones=master.bypassReverbZones;voice.ignoreListenerPause=master.ignoreListenerPause;
            SoundOverride.Isolate(voice);
            AircraftAudioSpatial.Bind(voice,muzzle);
            return voice;
        }
        catch{UnityEngine.Object.Destroy(go);throw;}
    }
    internal static void Mirror(AudioSource master,AudioSource voice,bool originalMute)
    {
        voice.mute=originalMute;voice.volume=SoundOverride.Gain(master.volume,SavableData.Settings.system.fxsVolume,.25f)*.5f;voice.pitch=master.pitch;
        voice.spatialBlend=master.spatialBlend;voice.panStereo=0;voice.priority=master.priority;
        if(!master.isPlaying||master.clip==null){if(voice.isPlaying)voice.Stop();return;}
        var clip=master.clip;bool changed=voice.clip?.Pointer!=clip.Pointer;
        if(changed){voice.Stop();voice.clip=clip;}
        voice.loop=master.loop;
        int sample=master.timeSamples;
        if(changed||!voice.isPlaying){voice.timeSamples=sample;voice.Play();}
        else if(StuartSideAudioPhase.Resync(sample,voice.timeSamples,clip.samples,clip.frequency,master.loop))voice.timeSamples=sample;
    }
    internal static void Tick()
    {
        for(int i=pairs.Count-1;i>=0;i--)
        {
            var pair=pairs[i];
            try
            {
                if(pair.Gun!=null&&pair.Vehicle!=null&&pair.Master!=null){pair.Tick();continue;}
            }
            catch(Exception error){Compatibility.Error("StuartSideAudio","playback-fallback",error);}
            pair.Dispose();pairs.RemoveAt(i);
        }
    }
    internal static void SyncShot(TurretGun gun)
    {
        if(!known.Contains(gun.Pointer))return;
        for(int i=pairs.Count-1;i>=0;i--)if(pairs[i].Gun.Pointer==gun.Pointer)
        {
            try{pairs[i].Tick();}
            catch(Exception error){pairs[i].Dispose();pairs.RemoveAt(i);Compatibility.Error("StuartSideAudio","shot-fallback",error);}
            return;
        }
    }
    internal static void Forget(Vehicle vehicle)
    {
        for(int i=pairs.Count-1;i>=0;i--)if(pairs[i].Vehicle.Pointer==vehicle.Pointer)
        {var pair=pairs[i];known.Remove(pair.Gun.Pointer);pair.Dispose();pairs.RemoveAt(i);}
    }
    internal static void Clear(){ready=false;foreach(var pair in pairs)pair.Dispose();pairs.Clear();known.Clear();}
}
internal static class StuartSideAudioPhase
{
    internal static bool Resync(int master,int voice,int samples,int frequency,bool loop)
    {
        int gap=Math.Abs(master-voice);
        if(loop&&samples>0)gap=Math.Min(gap,Math.Max(0,samples-gap));
        return gap>Math.Max(1,frequency/50); // Correct restarts/clip jumps, not normal mixer jitter.
    }
}
public sealed class StuartSideAudioRunner:MonoBehaviour
{
    public StuartSideAudioRunner(IntPtr pointer):base(pointer){}
    private void LateUpdate()=>StuartSideAudio.Tick();
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class StuartSideAudioStartPatch
{
    private static void Postfix(TurretGun __instance)
    {try{StuartSideAudio.Prepare(__instance);}catch(Exception e){Compatibility.Error("StuartSideAudio","prepare",e);}}
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.PlayFireFX))]
internal static class StuartSideAudioFxPatch
{
    private static void Prefix(TurretGun __instance,TurretWeapon __0)
    {try{if(__0?.firePosMulti?.Length==2)StuartSideAudio.Prepare(__instance);}catch(Exception e){Compatibility.Error("StuartSideAudio","prepare",e);}}
    // Start the copies in the firing callback itself, so the first transient
    // does not have to wait for LateUpdate. Later native loop/tail transitions
    // are followed by the runner without starting extra firing events.
    private static void Postfix(TurretGun __instance)=>StuartSideAudio.SyncShot(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class StuartSideAudioDestroyPatch
{
    private static void Prefix(Vehicle __instance)=>StuartSideAudio.Forget(__instance);
}
