using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class AircraftAudioAssets
{
    // This verified prefab references TWD_Browning30Cal and its ordinary loop.
    // Loading the asset resolves dependencies only; never instantiate/modify it.
    internal const string OrdinaryThirtyPrefab = "assets/er2 assets/prefabs/vehicles/tanks/m4 sherman.prefab";
    private static AudioClip? thirty;
    private static readonly Dictionary<IntPtr, AudioClip> fastLoops = new();
    private static readonly Dictionary<string, AudioClip> sources = new();
    private const string BrenPrefab = "assets/er2 assets/prefabs/vehicles/tanks/bren carrier 100rnd.prefab";
    // Ordinary IL-2 has neither of these single-shot clips. Load actual
    // referring prefabs even in missions that contain no Yak-9T or Stuka.
    internal const string HeavyNearPrefab = "assets/er2 assets/prefabs/vehicles/planes/yak-9t.prefab";
    internal const string HeavyFarPrefab = "assets/er2 assets/prefabs/vehicles/planes/stukag2.prefab";
    internal static void PrepareNativeAA(TurretWeapon weapon)
    {
        if(!SoundOverride.Enabled)return;
        const string donor = "assets/er2 assets/prefabs/vehicles/planes/p51.prefab";
        var loop=FindLoaded("Multi_M2Browning_Fire_Loop", donor);
        var tail=FindLoaded("M2Browning_Fire_End", donor);
        var distant=FindLoaded("Dist_MG_1100RPM_Loop", donor);
        var end=FindLoaded("Dist_MG_1100RPM_Tail", donor);
        weapon.fireSound_loop=loop;weapon.fireSound_tail=tail;
        weapon.fireSound_distance_loop=distant;weapon.fireSound_distance_tail=end;
    }
    internal static void Prepare(TurretWeapon weapon, AircraftVolleySpec spec)
    {
        if(!SoundOverride.Enabled || (!spec.AudioEnabled && spec.SoundFamily!="HeavySingle"))return;
        var old=SoundOverride.Sounds.Read(weapon);
        try
        {
            if(spec.AudioEnabled && spec.SoundFamily is ("JapanMulti" or "JapanSingle" or ""))
                SoundOverride.Native(weapon).Write(weapon);
            Bind(weapon,spec);
        }
        catch{old.Write(weapon);throw;}
    }
    private static void Bind(TurretWeapon weapon, AircraftVolleySpec spec)
    {
        const string planeDonor = "assets/er2 assets/prefabs/vehicles/planes/il-2.prefab";
        if (spec.SoundFamily is "IL2Rifle" or "PV1")
        {
            weapon.fireSound_loop = FindLoaded("Multi_Maxim_Fire_Loop", planeDonor);
            weapon.fireSound_tail = FindLoaded("Multi_Maxim_Fire_End", planeDonor);
            weapon.fireSound_distance_loop = DoubleSpeed(FindLoaded("Dist_MG_520RPM_Loop", planeDonor));
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_520RPM_Tail", planeDonor);
        }
        else if (spec.SoundFamily == "MaximQuad")
        {
            weapon.fireSound_loop = FindLoaded("Multi_Maxim_Fire_Loop", planeDonor);
            weapon.fireSound_tail = FindLoaded("Multi_Maxim_Fire_End", planeDonor);
            weapon.fireSound_distance_loop = DoubleSpeed(FindLoaded("Dist_MG_520RPM_Loop", planeDonor));
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_520RPM_Tail", planeDonor);
        }
        else if (spec.SoundFamily == "MAC1934")
        {
            // Complete Bren family; loop playback uses measured 8/9 pulses
            // at the MAC1934's 1350rpm. Natural tails remain at original speed.
            weapon.fireSound_loop = FindLoaded("Bren_Fire_Loop", BrenPrefab);
            weapon.fireSound_tail = FindLoaded("Bren_Fire_Tail", BrenPrefab);
            weapon.fireSound_distance_loop = FindLoaded("Dist_MG_520RPM_Loop", BrenPrefab);
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_520RPM_Tail", BrenPrefab);
        }
        // JapanMulti/JapanSingle retain their complete original near AND far
        // families; playback adjusts their separately measured pulse counts.
        else if (spec.SoundFamily == "JapanLewis")
        {
            weapon.fireSound_loop = FindLoaded("Bren_Fire_Loop", BrenPrefab);
            weapon.fireSound_tail = FindLoaded("Bren_Fire_Tail", BrenPrefab);
            weapon.fireSound_distance_loop = FindLoaded("Dist_MG_520RPM_Loop", BrenPrefab);
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_520RPM_Tail", BrenPrefab);
        }
        else if (spec.SoundFamily == "Fifty") PrepareNativeAA(weapon);
        else if (spec.SoundFamily is "Cannon20" or "SpitHispano" or CrusaderCannonSoundPolicy.Family)
        {
            // VYa's prefab mistakenly references NEAR material for its far
            // loop/tail. Bind the complete verified family, not just a name.
            string donor = spec.SoundFamily == "SpitHispano" ? "assets/er2 assets/prefabs/vehicles/planes/spitfire.prefab" : "assets/er2 assets/prefabs/vehicles/planes/p38.prefab";
            weapon.fireSound_loop = FindLoaded("FLAK38_Fire_Loop", donor);
            weapon.fireSound_tail = FindLoaded("FLAK38_Fire_End", donor);
            weapon.fireSound_distance_loop = FindLoaded("Dist_Flak38_440RPM_Loop", donor);
            weapon.fireSound_distance_tail = FindLoaded("Dist_Flak38_440RPM_Tail", donor);
        }
        else if (spec.SoundFamily is "MG42" or "MG81" or "MG34")
        {
            string family = spec.SoundFamily == "MG34" ? "MG34" : "MG42";
            const string donor = "assets/er2 assets/prefabs/vehicles/planes/bf-109e1.prefab";
            weapon.fireSound_loop = FindLoaded(family + "_Fire_Loop", donor);
            weapon.fireSound_tail = FindLoaded(family + "_Fire_End", donor);
            weapon.fireSound_distance_loop = FindLoaded(family == "MG34" ? "Dist_MG_520RPM_Loop" : "Dist_MG_1100RPM_Loop", donor);
            weapon.fireSound_distance_tail = FindLoaded(family == "MG34" ? "Dist_MG_520RPM_Tail" : "Dist_MG_1100RPM_Tail", donor);
        }
        else if (spec.SoundFamily == "HeavySingle")
        {
            // Existing clean single shot, no new near attack extraction.
            weapon.fireSound = SoundOverride.Voice(FindLoaded("Bofors_Fire_Single", HeavyNearPrefab));
            weapon.fireSound_loop = null; weapon.fireSound_start = null; weapon.fireSound_tail = null;
            weapon.fireSound_distance = SoundOverride.Voice(FindLoaded("cannon_fire_distance_3", HeavyFarPrefab));
            SoundOverride.NativeReport(weapon.fireSound);
            weapon.fireSound_distance_loop = null; weapon.fireSound_distance_tail = null;
        }
        if (spec.Weapon == "TWD_cal303_belt_x8")
        {
            weapon.fireSound_loop = FindLoaded("Bren_Fire_Loop", BrenPrefab);
            weapon.fireSound_tail = FindLoaded("Bren_Fire_Tail", BrenPrefab);
            weapon.fireSound_distance_loop = FindLoaded("Dist_MG_520RPM_Loop", BrenPrefab);
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_520RPM_Tail", BrenPrefab);
        }
        else if (spec == AircraftVolleyPolicy.M15Fifty)
        {
            const string donor = "assets/er2 assets/prefabs/vehicles/planes/p51.prefab";
            weapon.fireSound_loop = FindLoaded("Multi_M2Browning_Fire_Loop", donor);
            weapon.fireSound_tail = FindLoaded("M2Browning_Fire_End", donor);
            weapon.fireSound_distance_loop = FindLoaded("Dist_MG_1100RPM_Loop", donor);
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_1100RPM_Tail", donor);
        }
        else if (spec == AircraftVolleyPolicy.BeauK || spec == AircraftVolleyPolicy.CrusaderK)
        {
            weapon.fireSound_loop = FindLoaded("Bren_Fire_Loop", BrenPrefab);
            weapon.fireSound_tail = FindLoaded("Bren_Fire_Tail", BrenPrefab);
            weapon.fireSound_distance_loop = FindLoaded("Dist_MG_520RPM_Loop", BrenPrefab);
            weapon.fireSound_distance_tail = FindLoaded("Dist_MG_520RPM_Tail", BrenPrefab);
        }
    }
    internal static AudioClip FindLoaded(string name, string dependency)
    {
        if (sources.TryGetValue(name, out var cached) && cached != null) return cached;
        AudioClip? Find() => Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => SoundOverride.Stock(c,name));
        var found = Find();
        if (found == null && dependency.Length>0)
            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles_Native())
            {
                if (!bundle.Contains(dependency)) continue;
                if (bundle.LoadAsset(dependency, Il2CppType.Of<GameObject>()) == null)
                    throw new InvalidOperationException("Weapon audio dependency unavailable: " + dependency);
                found = Find(); break;
            }
        if (found == null) throw new InvalidOperationException("Weapon audio source unavailable: " + name);
        AircraftAudioLifetime.RetainSource(found);
        found.LoadAudioData(); sources[name] = found; return found;
    }
    private static AudioClip DoubleSpeed(AudioClip original)
    {
        if (fastLoops.TryGetValue(original.Pointer, out var ready) && ready != null) return ready;
        var pcm = new Il2CppStructArray<float>(original.samples * original.channels);
        if (!original.GetData(pcm, 0)) throw new InvalidOperationException("Cannot prepare distant complete loop");
        float[] output = AircraftLoopSpeedPolicy.DoubleSpeed(pcm.ToArray(), original.channels);
        var clip = AudioClip.Create("ER2_WholeLoop_2x_" + original.name, output.Length / original.channels,
            original.channels, original.frequency, false);
        if (!clip.SetData(new Il2CppStructArray<float>(output), 0))
        { UnityEngine.Object.Destroy(clip); throw new InvalidOperationException("Cannot write distant complete loop"); }
        AircraftAudioLifetime.ProtectOwned(clip);
        fastLoops[original.Pointer] = clip;
        return clip;
    }
    internal static void Clear()
    { StingerAudio.Clear(); AircraftMacLoop.Clear(); AircraftThirtyTone.Clear(); foreach (var clip in fastLoops.Values) if (clip != null) UnityEngine.Object.Destroy(clip); fastLoops.Clear(); sources.Clear(); thirty = null; }
    internal static AudioClip ThirtyNearLoop()
    {
        if (thirty != null) return thirty;
        thirty = FindThirty();
        if (thirty == null)
            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles_Native())
            {
                if (!bundle.Contains(OrdinaryThirtyPrefab)) continue;
                var prefab = bundle.LoadAsset(OrdinaryThirtyPrefab, Il2CppType.Of<GameObject>());
                if (prefab == null) throw new InvalidOperationException("Ordinary M1919 source prefab could not be loaded");
                thirty = FindThirty();
                break;
            }
        if (thirty == null) throw new InvalidOperationException("Verified ordinary M1919 loop is unavailable; refusing duplicated Multi recording");
        AircraftAudioLifetime.RetainSource(thirty);
        return thirty;
    }
    private static AudioClip? FindThirty()
    {
        foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            if (SoundOverride.Stock(clip,"M1919 Browning_Fire_Loop")
                && clip.channels == 2 && clip.frequency == 48000 && MathF.Abs(clip.length - .987875f) < .002f)
                return clip;
        return null;
    }
}
