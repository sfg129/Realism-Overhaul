using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

internal static class VehiclePenetrationAudioPolicy
{
    internal static bool Eligible(ShellType shell, float caliber,bool antiTank=false) => float.IsFinite(caliber) && (caliber >= 20f||antiTank)
        && shell is ShellType.AP or ShellType.APHE;
    internal static string Prefab(ShellType shell) => shell == ShellType.APHE ? "explosion_small" : "explosion_ap";
    internal static bool InRange(float squared, float range) => float.IsFinite(squared) && squared >= 0
        && float.IsFinite(range) && range > 0 && squared <= range * range;
}

// Capture the projectile before APHE is temporarily converted to AP for armor.
// One actual armor contact emits a hit sound, including blocked AT-rifle hits.
// No damage, projectile lifetime, particle or ammunition definition is changed.
internal static class VehiclePenetrationAudio
{
    internal sealed class Hit
    {
        internal ShellType Shell;
        internal Vector3 Point;
        internal string VisualEffect = "";
        internal bool Emitted,Bounced,PlayImpactOnBounce;
    }
    private sealed class SoundProfile
    {
        internal AudioClip Near = null!,Far = null!;
        internal float Switch,Range,Volume;
        internal bool Delay;
    }
    [ThreadStatic] private static Hit? current;
    private static readonly Dictionary<ShellType, SoundProfile> profiles = new();
    private static readonly Dictionary<ShellType, List<Vector3>> loading = new();
    private static readonly Dictionary<IntPtr, (AudioClip Clip, HideFlags Flags)> held = new();
    private static readonly Dictionary<IntPtr, (ExplosionManager Manager, float Volume)> mutedFx = new();
    private static Harmony? harmony;
    private static bool enabled;
    private static int generation;
    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Plugin.Id + ".vehiclepenetrationaudio");
        try
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.OnHit)),
                prefix: new HarmonyMethod(typeof(VehiclePenetrationAudio), nameof(BeforeHit)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(VehiclePenetrationAudio), nameof(AfterHit)),
                finalizer: new HarmonyMethod(typeof(VehiclePenetrationAudio), nameof(FinishHit)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ResourcesManager), nameof(ResourcesManager.PlayImpactEffect)),
                prefix: new HarmonyMethod(typeof(VehiclePenetrationAudio), nameof(BeforeFx)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ExplosionManager), nameof(ExplosionManager.OnEnable)),
                prefix: new HarmonyMethod(typeof(VehiclePenetrationAudio), nameof(RestoreFx)));
            harmony = h; enabled = true;
        }
        catch { h.UnpatchSelf(); throw; }
    }
    private static void BeforeHit(BulletData __2, RaycastHit __3, out Hit? __state)
    {
        __state = current; current = null;
        if (!enabled || __2 == null) return;
        var shell=__2.shellType;
        if(shell is not (ShellType.AP or ShellType.APHE))return;
        var caliber=__2.caliber;
        if(!VehiclePenetrationAudioPolicy.Eligible(shell,caliber,caliber<20f&&AircraftProtection.IsAntiTank(__2)))return;
        try
        {
            var c = __3.collider;
            if (c == null || c.GetComponentInParent<Soldier>() != null) return;
            var part = c.GetComponentInParent<VehicleDamagablePart>();
            var vehicle = part?.rootVeh ?? c.GetComponentInParent<Vehicle>();
            if (vehicle == null) return;
            current = new Hit { Shell = shell, Point = __3.point, VisualEffect = __2.explosion_particle_prefab ?? "" };
        }
        catch (Exception e) { Disable(e); }
    }
    internal static void Bounced(bool dedicatedSound)
    {
        var hit = current;
        if (!enabled || hit == null) return;
        hit.Bounced = true;
        if (dedicatedSound) return;
        var camera = ResourcesManager.mainCamera;
        hit.PlayImpactOnBounce = camera != null && ResourcesManager.instance != null
            && VehiclePenetrationAudioPolicy.InRange((camera.transform.position - hit.Point).sqrMagnitude, 500);
    }

    private static void AfterHit()
    {
        var hit = current;
        if (!enabled || hit == null || hit.Emitted || (hit.Bounced && !hit.PlayImpactOnBounce)) return;
        hit.Emitted = true;
        try { Request(hit.Bounced ? ShellType.AP : hit.Shell, hit.Point); }
        catch (Exception e) { Disable(e); }
    }
    private static Exception? FinishHit(Exception? __exception, Hit? __state)
    { current = __state; return __exception; }
    private static void BeforeFx(Vector3 __0, string __2, string __5, ref Il2CppSystem.Action<GameObject> __8)
    {
        var hit = current;
        if (!enabled || hit == null || __5 != "er2fxs" || (__0 - hit.Point).sqrMagnitude > .0001f) return;
        bool muteMaterialSound = hit.Bounced && hit.PlayImpactOnBounce
            && __2.StartsWith("ImpactFX_", StringComparison.OrdinalIgnoreCase);
        bool muteRicochetBlastSound = hit.Bounced && !hit.PlayImpactOnBounce && __2 == "explosion_small";
        if (!muteMaterialSound && !muteRicochetBlastSound && (hit.Bounced || !profiles.ContainsKey(hit.Shell)
            || __2 != hit.VisualEffect || !__2.StartsWith("explosion_", StringComparison.Ordinal)
            || __2 == "explosion_ricochet")) return;
        try
        {
            if(__8 is not null)__8=WrapFx(__8,generation,muteMaterialSound);
            else if(muteMaterialSound)__8=materialOnly??=WrapFx(null,generation,true);
            else __8=blastOnly??=WrapFx(null,generation,false);
        }
        catch (Exception e) { Disable(e); }
    }
    // Keep closures off the common no-op path. Never retain caller callbacks.
    private static Il2CppSystem.Action<GameObject>? materialOnly,blastOnly;
    private static Il2CppSystem.Action<GameObject> WrapFx(Il2CppSystem.Action<GameObject>? original,int ticket,bool muteMaterialSound)
        => DelegateSupport.ConvertDelegate<Il2CppSystem.Action<GameObject>>((System.Action<GameObject>)(go =>
            {
                original?.Invoke(go);
                if (!enabled || ticket != generation || go == null) return;
                try
                {
                    if (muteMaterialSound)
                    {
                        // ImpactFXManager starts its only coroutine on enable and
                        // waits a frame before playback. Cancel that sound only.
                        go.GetComponent<ImpactFXManager>()?.StopAllCoroutines();
                        return;
                    }
                    var manager = go.GetComponent<ExplosionManager>();
                    // Native AP/Small/Medium explosion audio waits for acoustic travel
                    // before reading volume. This callback runs before that resume.
                    // Keep all visual effects and restore the pooled instance on reuse.
                    if (manager == null || !manager.delayWithDistance) return;
                    if (!mutedFx.ContainsKey(manager.Pointer)) mutedFx.Add(manager.Pointer, (manager, manager.volume));
                    manager.volume = 0;
                }
                catch (Exception e) { Disable(e); }
            })) ?? throw new InvalidOperationException("Native penetration FX callback unavailable");
    private static void RestoreFx(ExplosionManager __instance)
    {
        try { if (mutedFx.Remove(__instance.Pointer, out var old) && __instance != null) __instance.volume = old.Volume; }
        catch (Exception e) { Disable(e); }
    }
    private static void Request(ShellType shell, Vector3 point)
    {
        var camera = ResourcesManager.mainCamera;
        if (camera == null || ResourcesManager.instance == null
            || !VehiclePenetrationAudioPolicy.InRange((camera.transform.position - point).sqrMagnitude, 500)) return;
        if (profiles.TryGetValue(shell, out var cached) && cached.Near != null && cached.Far != null)
        { Schedule(cached, point); return; }
        profiles.Remove(shell);
        if (loading.TryGetValue(shell, out var pending))
        { if (pending.Count < 64) pending.Add(point); return; }
        loading.Add(shell, new List<Vector3> { point });
        int ticket = generation;
        // These clips are embedded prefab sub-assets, not independently loadable
        // sound IDs. Read the original template asynchronously without spawning it.
        var callback = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<GameObject>>(
            (System.Action<GameObject>)(prefab => Loaded(ticket, shell, prefab)));
        ResourcesManager.instance.StartCoroutine(PrefabPool.GetPrefabReferenceAsync(
            VehiclePenetrationAudioPolicy.Prefab(shell), callback, "er2fxs", null!));
    }
    private static void Loaded(int ticket, ShellType shell, GameObject prefab)
    {
        if (!enabled || ticket != generation) return;
        try
        {
            var manager = prefab == null ? null : prefab.GetComponent<ExplosionManager>();
            if (manager == null)throw new InvalidOperationException("Impact audio template missing");
            var profile = new SoundProfile { Near = manager.ExplodeAudio_near, Far = manager.ExplodeAudio_distant,
                Switch = manager.near_sound_distance, Range = manager.max_distance, Volume = manager.volume, Delay = manager.delayWithDistance };
            if (!float.IsFinite(profile.Volume) || profile.Volume <= 0 || !VehiclePenetrationAudioPolicy.InRange(0, profile.Range))
                throw new InvalidOperationException("Invalid native impact sound profile");
            if(profile.Near==null||profile.Far==null)
            {
                // Current builds moved both clips into ExplosionSoundSet. Resolve
                // once before leasing any emitter; the native loader caches assets.
                // Stable builds retain direct clips and have no soundSet member.
                // Resolve this optional beta API only when direct clips are absent.
                var set=AccessTools.Property(typeof(ExplosionManager),"soundSet")?.GetValue(manager);
                if(set==null)throw new InvalidOperationException("Impact sound set missing: "+shell);
                var near=DelegateSupport.ConvertDelegate<Il2CppSystem.Action<AudioClip>>((System.Action<AudioClip>)(clip=>
                {
                    if(!enabled||ticket!=generation)return;
                    if(clip==null){Disable(new InvalidOperationException("Near impact clip failed to load: "+shell));return;}
                    profile.Near=clip;CompleteLoad(ticket,shell,profile);
                }));
                var far=DelegateSupport.ConvertDelegate<Il2CppSystem.Action<AudioClip>>((System.Action<AudioClip>)(clip=>
                {
                    if(!enabled||ticket!=generation)return;
                    if(clip==null){Disable(new InvalidOperationException("Distant impact clip failed to load: "+shell));return;}
                    profile.Far=clip;CompleteLoad(ticket,shell,profile);
                }));
                var load=AccessTools.Method(set.GetType(),"Load",new[]{typeof(float),typeof(bool),typeof(Il2CppSystem.Action<AudioClip>)});
                if(load==null)throw new InvalidOperationException("Impact sound loader missing: "+shell);
                ResourcesManager.instance.StartCoroutine((Il2CppSystem.Collections.IEnumerator)load.Invoke(set,new object?[]{0f,true,near})!);
                ResourcesManager.instance.StartCoroutine((Il2CppSystem.Collections.IEnumerator)load.Invoke(set,new object?[]{(float)profile.Range,false,far})!);
                return;
            }
            CompleteLoad(ticket,shell,profile);
        }
        catch (Exception e) { Disable(e); }
    }
    private static void CompleteLoad(int ticket,ShellType shell,SoundProfile profile)
    {
        if(!enabled||ticket!=generation||profile.Near==null||profile.Far==null||!loading.ContainsKey(shell))return;
        try
        {
            foreach (var clip in new[] { profile.Near, profile.Far })
                if (!held.ContainsKey(clip.Pointer))
                { held.Add(clip.Pointer, (clip, clip.hideFlags)); clip.hideFlags |= HideFlags.DontUnloadUnusedAsset; }
            profiles[shell] = profile;
            Compatibility.Report("VehicleImpactAudio",shell.ToString(),"READY",profile.Near.name+" / "+profile.Far.name);
            var pending = loading[shell].ToArray(); loading.Remove(shell);
            foreach (var point in pending) Schedule(profile, point);
        }
        catch (Exception e) { Disable(e); }
    }
    private static void Schedule(SoundProfile profile, Vector3 point)
    {
        var camera = ResourcesManager.mainCamera;
        if (camera == null || ResourcesManager.instance == null) return;
        float squared = (camera.transform.position - point).sqrMagnitude;
        if (!VehiclePenetrationAudioPolicy.InRange(squared, profile.Range)) return;
        ResourcesManager.instance.StartCoroutine(Play(profile, point, profile.Delay ? MathF.Sqrt(squared) / 343f : 0).WrapToIl2Cpp());
    }
    private static IEnumerator Play(SoundProfile profile, Vector3 point, float delay)
    {
        if (delay > 0) yield return new WaitForSeconds(delay);
        if (!enabled) yield break;
        try
        {
            if (ResourcesManager.isLoadingScene || ResourcesManager.IsMainMenu) {  yield break; }
            var camera = ResourcesManager.mainCamera;
            if (camera == null) yield break;
            float squared = (camera.transform.position - point).sqrMagnitude;
            if (!VehiclePenetrationAudioPolicy.InRange(squared, profile.Range)) yield break;
            bool close = squared <= profile.Switch * profile.Switch;
            var clip = close ? profile.Near : profile.Far;
            var pool = close ? ResourcesManager.explosionPool_close : ResourcesManager.explosionPool_far;
            var source = pool?.GetNext(point);
            if (source == null || clip == null || ItemsDatabase.instance == null)
            {
                yield break;
            }
            source.gameObject.SetActive(true);source.enabled=true;source.loop = false; source.playOnAwake = false; source.mute = false; source.spatialBlend = 1;
            source.dopplerLevel = 0; source.minDistance = 1; source.maxDistance = profile.Range;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, ItemsDatabase.instance.loudSoundsCurve);
            source.volume = profile.Volume * SavableData.Settings.system.fxsVolume;
            source.pitch = UnityEngine.Random.Range(.6f, 1.4f);
            source.clip = clip; source.Play();
        }
        catch (Exception e)
        {
            Compatibility.Error("VehicleImpactAudio", "delayed playback skipped", e);
        }
    }
    private static void Disable(Exception e)
    {
        if (!enabled) return;
        enabled = false; loading.Clear(); RestoreMutedFx();
        Plugin.Logger.LogWarning("Vehicle penetration audio disabled;all gameplay data and original audio retained: " + e);
    }
    private static void RestoreMutedFx()
    {
        foreach (var entry in mutedFx.Values)
            try { if (entry.Manager != null) entry.Manager.volume = entry.Volume; } catch { }
        mutedFx.Clear();
    }
    internal static void Shutdown()
    {
        enabled = false; generation++; current = null; materialOnly=blastOnly=null;
        harmony?.UnpatchSelf(); harmony = null;
        profiles.Clear(); loading.Clear();
        RestoreMutedFx();
        foreach (var entry in held.Values) if (entry.Clip != null) entry.Clip.hideFlags = entry.Flags;
        held.Clear();
    }
}
