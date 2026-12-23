using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class IncendiaryImpactFx
{
    internal const string Id = "errfo_incendiary_impact_small",Donor = "impactFX_autocannon";
    internal const float Scale = .8f;
    private sealed record Request(Vector3 Position, Quaternion Rotation, bool Water, bool RenderOffscreen,
        string Bundle, int Distance, bool Force, Il2CppSystem.Action<GameObject>? Callback)
    {
        internal void Play()
        {
            // This request already passed admission before its prefab was loaded.
            bool previous=AircraftMgGroundImpact.Replay;
            try
            {
                AircraftMgGroundImpact.Replay=true;
                ResourcesManager.PlayImpactEffect(Position,Rotation,Id,Water,RenderOffscreen,Bundle,Distance,Force,Callback!);
            }
            finally { AircraftMgGroundImpact.Replay=previous; }
        }
    }
    private static readonly List<Request> pending = new();
    private static Harmony? harmony;
    private static GameObject? holder,template;
    private static Vector3 spawnScale;
    private static bool enabled,ready,loading,failed;
    private static int generation;
    private static Il2CppSystem.Action<GameObject>? scaleOnly;
    private static Il2CppSystem.Action<GameObject> Callback(Il2CppSystem.Action<GameObject>? original,int ticket)
        => DelegateSupport.ConvertDelegate<Il2CppSystem.Action<GameObject>>((System.Action<GameObject>)(go =>
        {
            if (enabled && ticket == generation && go != null) go.transform.localScale = spawnScale;
            original?.Invoke(go!);
        })) ?? throw new InvalidOperationException("Private incendiary spawn callback unavailable");
    internal static string Resolve(string effect, float caliber) => enabled && effect == Donor && caliber > 0 && caliber < 20 ? Id : effect;
    internal static bool Smoke(string name) => name.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) >= 0;
    internal static bool RemovedLayer(string name) => Smoke(name)
        || name.Equals("Rock", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Ground", StringComparison.OrdinalIgnoreCase);
    // The native impact path reads the FX id independently of explosion behaviour.
    // A zero-radius, zero-damage visual must not invoke Explosion.CreateExplosion.
    internal static BulletBehaviour Behaviour(bool visual, string effect, float radius, float damage)
        => !visual || ((effect == Id || effect == Donor) && radius == 0 && damage == 0)
            ? (BulletBehaviour)0 : BulletBehaviour.ExplodeOnImpact;
    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Plugin.Id + ".incendiaryimpactfx");
        try
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ResourcesManager), nameof(ResourcesManager.PlayImpactEffect)),
                prefix: new HarmonyMethod(typeof(IncendiaryImpactFx), nameof(BeforeImpact)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PrefabPool), nameof(PrefabPool.Clear)),
                prefix: new HarmonyMethod(typeof(IncendiaryImpactFx), nameof(Clear)));
            harmony = h; enabled = true;
        }
        catch { h.UnpatchSelf(); throw; }
    }
    private static bool BeforeImpact(Vector3 __0, Quaternion __1, string __2, bool __3, bool __4,
        string __5, int __6, bool __7, ref Il2CppSystem.Action<GameObject> __8, bool __runOriginal)
    {
        if (!__runOriginal) return false; // HarmonyX also invokes prefixes after a skip.
        if (!enabled || __2 != Id || __3) return true; // Native water splash substitution stays stock.
        if (ready)
        {
            __8 = __8 is null ? (scaleOnly ??= Callback(null,generation)) : Callback(__8,generation);
            return true; // Native pool handles activation, lifetime and reuse.
        }
        if (failed || ResourcesManager.instance == null) return false;
        if (pending.Count < 64) pending.Add(new(__0, __1, __3, __4, __5, __6, __7, __8));
        if (loading) return false;
        loading = true; int ticket = generation;
        try
        {
            var callback = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<GameObject>>(
                (System.Action<GameObject>)(prefab => Loaded(ticket, prefab)));
            ResourcesManager.instance.StartCoroutine(PrefabPool.GetPrefabReferenceAsync(Donor, callback, "er2fxs", null!));
        }
        catch (Exception e) { Fail(e); }
        return false;
    }
    private static void Loaded(int ticket, GameObject donor)
    {
        if (!enabled || ticket != generation) return;
        try
        {
            if (donor == null) throw new InvalidOperationException("Original autocannon impact prefab missing");
            // Parenting during Instantiate prevents every OnEnable/audio callback.
            // The template stays activeSelf=true under an inactive hidden root;
            // native pool clones activate normally after leaving this parent.
            holder = new GameObject(Id + "_template_holder"); holder.SetActive(false);
            holder.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(holder);
            template = UnityEngine.Object.Instantiate(donor, holder.transform, false);
            template.name = Id;
            spawnScale = donor.transform.localScale * Scale;
            Configure(template);
            template.transform.localScale = spawnScale;
            template.SetActive(true);
            if (!PrefabPool.HasPrefabPool(Id)) PrefabPool.AddPrefabReferenceToPool(Id, template);
            var pool = PrefabPool.GetPrefabPool(Id);
            if (pool.HasReference && pool.prefab_reference.Pointer != template.Pointer)
                throw new InvalidOperationException("Private incendiary prefab ID collision");
            pool.prefab_reference = template; pool.IsPinned = true;
            ready = true; loading = false;
            var requests = pending.ToArray(); pending.Clear();
            foreach (var request in requests)
                try { request.Play(); }
                catch (Exception e) { Plugin.Logger.LogWarning("Small incendiary visual request skipped: " + e.Message); }
        }
        catch (Exception e) { Fail(e); }
    }
    internal static void Configure(GameObject copy)
    {
        var transforms = copy.GetComponentsInChildren<Transform>(true);
        int smoke = 0,particles = 0;
        foreach (var t in transforms)
        {
            if (RemovedLayer(t.gameObject.name)) { t.gameObject.SetActive(false); if (Smoke(t.gameObject.name)) smoke++; }
        }
        foreach (var sound in copy.GetComponentsInChildren<ImpactFXManager>(true))
        { sound.enabled = false; sound.sound_effects = new Il2CppStringArray(Array.Empty<string>()); }
        foreach (var sound in copy.GetComponentsInChildren<SoundPlayerOptimized>(true))
        { sound.enabled = false; sound.volume = 0; sound.near_sound = new Il2CppStringArray(Array.Empty<string>()); sound.far_sound = new Il2CppStringArray(Array.Empty<string>()); }
        foreach (var sound in copy.GetComponentsInChildren<ExplosionManager>(true))
        { sound.enabled = false; sound.volume = 0; sound.ExplodeAudio_near = null!; sound.ExplodeAudio_distant = null!; }
        foreach (var source in copy.GetComponentsInChildren<AudioSource>(true))
        { source.Stop(); source.playOnAwake = false; source.mute = true; source.enabled = false; }
        foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            // The retained flash systems already use Hierarchy in the original
            // prefab. Preserve their native settings: the legacy ParticleSystem
            // setters forward to stripped MainModule members at runtime.
            // The spawn callback restores the configured80% root transform.
            particles++;
        }
        if (smoke < 2 || particles < 4) throw new InvalidOperationException("Autocannon impact hierarchy changed; private FX not published");
    }
    private static void Fail(Exception e)
    {
        loading = ready = false; failed = true; pending.Clear();
        if (holder != null) UnityEngine.Object.Destroy(holder);
        holder = template = null;
        Plugin.Logger.LogWarning("Small incendiary visual unavailable this scene;damage and other effects retained: " + e);
    }
    private static void Clear()
    {
        generation++; scaleOnly=null; ready = loading = failed = false; pending.Clear();
        if (holder != null) UnityEngine.Object.Destroy(holder);
        holder = template = null;
    }
    internal static void Shutdown()
    {
        enabled = false; harmony?.UnpatchSelf(); harmony = null;
        if (template != null && PrefabPool.HasPrefabPool(Id))
        {
            var pool = PrefabPool.GetPrefabPool(Id);
            if (pool.prefab_reference?.Pointer == template.Pointer)
            { pool.CleanupAllNow(); PrefabPool.prop_prefab_cache.Remove(Id); }
        }
        Clear();
    }
}
