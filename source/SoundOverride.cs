using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

// Only RO-selected emitters borrow these clips. Never rename a game asset
// or remove another plugin's patches on AudioSource.
internal static class SoundOverride
{
    internal static bool Enabled=true;
    internal static bool AudioOnly(Type t)=>t==typeof(StingerPlayback)||t==typeof(StingerAudio)||t==typeof(GroundRollingAudioPatch)
        || t==typeof(StuartSideAudioStartPatch)||t==typeof(StuartSideAudioFxPatch)||t==typeof(StuartSideAudioDestroyPatch)
        || t==typeof(DestroyerCrewSpeech)||t==typeof(DestroyerCrewSpeechSeat)||t==typeof(DestroyerCrewSpeechDestroy)
        || t==typeof(MixedBeltMissImpact)||t==typeof(MixedBeltMissSpeech)||t==typeof(MixedBeltMissNetworkSpeech);

    private static readonly Dictionary<IntPtr,(AudioClip Original,AudioClip Private)> copies=new();
    private static readonly HashSet<IntPtr> retained=new();
    private static readonly HashSet<IntPtr> nativeReports=new();
    internal static void NativeReport(AudioClip? clip)
    {
        if(clip!=null)nativeReports.Add(clip.Pointer);
    }
    // Only single-weapon mounts. Stuart's intentionally muted master is not registered.
    internal static void CheckEmitter(TurretGun gun,TurretWeapon weapon)
    {
        if(nativeReports.Count==0)return;
        var report=weapon.fireSound_loop??weapon.fireSound;
        if(report==null || !nativeReports.Contains(report.Pointer) || gun.weapons?.Length!=1)return;
        var source=gun.audioSource;
        if(source!=null && (source.mute||source.outputAudioMixerGroup!=null))Isolate(source);
    }
    internal static bool Matches(string name,int channels,int rate,int frames)
    {
        var fmt=SoundCatalog.Format(name);
        return fmt.Channels>0 && channels==fmt.Channels && rate==fmt.Rate && Math.Abs(frames-fmt.Frames)<=2;
    }
    internal static bool Stock(AudioClip? clip,string name)
    {
        if(clip==null || clip.name!=name || !Matches(name,clip.channels,clip.frequency,clip.samples))return false;
        // EasyRed2CustomAudio marks its dynamically created WAVs DontUnloadUnusedAsset.
        // Only accept this flag for a source already identified before RO pinned it.
        return (clip.hideFlags&HideFlags.DontUnloadUnusedAsset)==0 || retained.Contains(clip.Pointer);
    }
    internal static void Remember(AudioClip clip)
    {
        if((clip.hideFlags&HideFlags.DontUnloadUnusedAsset)==0)retained.Add(clip.Pointer);
    }
    internal static AudioClip Original(string name,AudioClip? hint=null)
        =>Stock(hint,name)?hint!:AircraftAudioAssets.FindLoaded(name,"");

    // Copy once per original recording, not once per gun. Original names
    // remain available to the bank's validation, slicing and pitch code.
    internal static AudioClip Voice(AudioClip clip)
    {
        if(!Enabled || clip==null)return clip!;
        if(copies.TryGetValue(clip.Pointer,out var row) && row.Original!=null && row.Private!=null)return row.Private;
        if(SoundCatalog.Format(clip.name).Channels==0)return clip; // already a derived RO asset
        clip=Original(clip.name,clip);
        if(copies.TryGetValue(clip.Pointer,out row) && row.Original!=null && row.Private!=null)return row.Private;
        clip.LoadAudioData();
        var pcm=new Il2CppStructArray<float>(checked(clip.samples*clip.channels));
        if(!clip.GetData(pcm,0))throw new InvalidOperationException("Cannot read original weapon sound "+clip.name);
        var result=AudioClip.Create("RO_Protected_"+clip.name,clip.samples,clip.channels,clip.frequency,false);
        try
        {
            if(!result.SetData(pcm,0))throw new InvalidOperationException("Cannot copy weapon sound "+clip.name);
            AircraftAudioLifetime.ProtectOwned(result);
            AircraftAudioLifetime.RetainSource(clip);
            copies[clip.Pointer]=(clip,result);
            return result;
        }
        catch{UnityEngine.Object.Destroy(result);throw;}
    }
    internal static AudioClip? Optional(AudioClip? clip)=>clip==null?null:Voice(clip);
    internal readonly record struct Sounds(AudioClip? Single,AudioClip? Start,AudioClip? Loop,AudioClip? End,
        AudioClip? Far,AudioClip? FarLoop,AudioClip? FarEnd)
    {
        internal static Sounds Read(TurretWeapon w)=>new(w.fireSound,w.fireSound_start,w.fireSound_loop,w.fireSound_tail,
            w.fireSound_distance,w.fireSound_distance_loop,w.fireSound_distance_tail);
        internal Sounds Protected()=>new(Optional(Single),Optional(Start),Optional(Loop),Optional(End),
            Optional(Far),Optional(FarLoop),Optional(FarEnd));
        internal void Write(TurretWeapon w)
        {
            w.fireSound=Single;w.fireSound_start=Start;w.fireSound_loop=Loop;w.fireSound_tail=End;
            w.fireSound_distance=Far;w.fireSound_distance_loop=FarLoop;w.fireSound_distance_tail=FarEnd;
        }
        internal void Write(TurretWeaponData w)
        {
            w.fireSound=Single;w.fireSound_start=Start;w.fireSound_loop=Loop;w.fireSound_tail=End;
            w.fireSound_distance=Far;w.fireSound_distance_loop=FarLoop;w.fireSound_distance_tail=FarEnd;
        }
    }
    internal static Sounds Native(TurretWeapon w)
    {
        var d=w.data;
        if(d==null || SoundCatalog.Bank(d.name) is not {} names)return Sounds.Read(w);
        AudioClip? Get(int index,AudioClip? value)=>names[index] is {} name?Original(name,value):null;
        return new(Get(0,d.fireSound),Get(1,d.fireSound_start),Get(2,d.fireSound_loop),Get(3,d.fireSound_tail),
            Get(4,d.fireSound_distance),Get(5,d.fireSound_distance_loop),Get(6,d.fireSound_distance_tail));
    }
    internal static void Isolate(AudioSource source)
    {
        source.mute=false;
        source.ignoreListenerPause=false;
        source.ignoreListenerVolume=false;
        source.outputAudioMixerGroup=null;
    }
    internal static float Gain(float volume,float slider,float scale)
        =>slider<=0?0:float.IsFinite(volume)&&volume>0?Math.Min(slider,volume):Math.Clamp(slider*scale,0,1);
    internal static void Clear()
    {
        foreach(var row in copies.Values)if(row.Private!=null)UnityEngine.Object.Destroy(row.Private);
        copies.Clear();retained.Clear();nativeReports.Clear();
    }
}
