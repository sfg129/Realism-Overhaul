using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class SightAdjustmentAudio
{
    private const string Owner = Plugin.Id + ".sightaudio";
    private static Harmony? harmony;
    private static GameObject? root;
    private static AudioSource? source;
    private static bool warned;
    [ThreadStatic] private static int zeroingDepth;

    internal static bool Matches(int depth, string sound) => depth > 0 && sound == "fire_selector";
    internal static IEnumerable<MethodBase> ZeroingMethods() => new[] {
        AccessTools.DeclaredMethod(typeof(PlayerController), nameof(PlayerController.ZeroingUp)),
        AccessTools.DeclaredMethod(typeof(PlayerController), nameof(PlayerController.ZeroingDown))
    };
    internal static MethodBase LoadMethod() => AccessTools.DeclaredMethod(typeof(ResourcesManager),
        nameof(ResourcesManager.LoadAndPlaySound), new[] { typeof(AudioSource), typeof(string),
            typeof(float), typeof(float), typeof(bool), typeof(string), typeof(float), typeof(string) });

    internal static void Initialize()
    {
        if (harmony != null) return;
        var h = new Harmony(Owner);
        try
        {
            foreach (var method in ZeroingMethods()) h.Patch(method,
                prefix: new HarmonyMethod(typeof(SightAdjustmentAudio), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(SightAdjustmentAudio), nameof(End)));
            h.Patch(LoadMethod(), prefix: new HarmonyMethod(typeof(SightAdjustmentAudio), nameof(Route)));
            harmony = h;
        }
        catch { h.UnpatchSelf(); throw; }
    }

    private static void Begin(out int __state) { __state = zeroingDepth; zeroingDepth++; }
    private static void End(int __state) => zeroingDepth = __state;

    internal static void Configure(AudioSource target, AudioSource original)
    {
        target.playOnAwake = false; target.loop = false;
        target.outputAudioMixerGroup = original.outputAudioMixerGroup;
        target.volume = original.volume; target.pitch = original.pitch;
        target.mute = original.mute; target.priority = original.priority;
        target.ignoreListenerPause = original.ignoreListenerPause;
        target.ignoreListenerVolume = original.ignoreListenerVolume;
        target.bypassEffects = original.bypassEffects;
        target.bypassListenerEffects = original.bypassListenerEffects;
        target.bypassReverbZones = original.bypassReverbZones;
        target.spatialBlend = 0; target.panStereo = 0;
        target.spatialize = false; target.spatializePostEffects = false;
        target.dopplerLevel = 0; target.spread = 0;
    }

    private static void Route(ref AudioSource __0, string __1, ref float __2)
    {
        if (!Matches(zeroingDepth, __1) || __0 == null) return;
        try
        {
            if (source == null)
            {
                var go = new GameObject("ERRFO_CenteredSightAudio");
                try { source = go.AddComponent<AudioSource>(); UnityEngine.Object.DontDestroyOnLoad(go); root = go; }
                catch { UnityEngine.Object.Destroy(go); source = null; throw; }
            }
            Configure(source, __0);
            __0 = source;
            // Native SoundManager.LoadAndPlaySoundCR writes spatialBlend from
            // maxHearDistance AFTER its asynchronous load. Changing blend on
            // the original source alone would be undone and affect other FX.
            __2 = 0;
        }
        catch (Exception e)
        {
            if (!warned) { warned = true; Plugin.Logger.LogWarning("Sight audio uses original playback after routing failure: " + e); }
        }
    }

    internal static void Shutdown()
    {
        harmony?.UnpatchSelf(); harmony = null; zeroingDepth = 0;
        if (root != null) UnityEngine.Object.Destroy(root);
        source = null; root = null; warned = false;
    }
}
