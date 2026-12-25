using Corvostudio.Weapons;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class VehicleRicochetPolicy
{
    internal const float MaxOrdinaryImpactCaliber = 30f,Range = 600f,Near = 20f,Volume = .85f;
    internal static bool DedicatedSound(float caliber) => float.IsFinite(caliber) && caliber > MaxOrdinaryImpactCaliber;
    internal static bool WithinRange(float squaredDistance) => float.IsFinite(squaredDistance)
        && squaredDistance >= 0 && squaredDistance <= Range * Range;
    internal static Vehicle? HitVehicle(Collider? collider)
    {
        // A crewman's or passenger's body must not count as vehicle armor merely
        // because it is parented to a seat in a moving vehicle hierarchy.
        if (collider == null || collider.GetComponentInParent<Soldier>() != null) return null;
        var part = collider.GetComponentInParent<VehicleDamagablePart>();
        return part != null && part.rootVeh != null ? part.rootVeh : collider.GetComponentInParent<Vehicle>();
    }
    internal static bool OriginalMaterial(string bundle, IEnumerable<string> sounds)
    {
        if (bundle != "er2bundle") return false;
        var ids = sounds.ToArray();
        return ids.Length == 2 && ids.Contains("tank_ricochet_1") && ids.Contains("tank_ricochet_2");
    }
}

// An actual successful bounce emits audio directly. Particle visibility and
// particle pooling no longer determine whether a vehicle ricochet is audible.
internal static class VehicleRicochetAudio
{
    private const string Owner = Plugin.Id + ".vehiclericochetaudio";
    private static Harmony? harmony;
    private static bool enabled;
    private static readonly Dictionary<string,AudioClip> clips=new();
    private static readonly Dictionary<string,List<Vector3>> pending=new();
    private static int generation;
    internal static void Initialize()
    {
        if (enabled) return;
        var h = new Harmony(Owner);
        try
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(BulletInstance), nameof(BulletInstance.TryRichochet)),
                postfix: new HarmonyMethod(typeof(VehicleRicochetAudio), nameof(AfterBounce)));
            h.Patch(AccessTools.DeclaredMethod(typeof(SoundPlayerOptimized), nameof(SoundPlayerOptimized.OnEnable)),
                prefix: new HarmonyMethod(typeof(VehicleRicochetAudio), nameof(BeforePrefabSound)));
            harmony = h; enabled = true;
        }
        catch { h.UnpatchSelf(); throw; }
    }
    private static void AfterBounce(BulletData __3, RaycastHit __4, bool __result)
    {
        if (!enabled || __3 == null || !__result) return;
        try
        {
            bool dedicatedSound = VehicleRicochetPolicy.DedicatedSound(__3.caliber);
            VehiclePenetrationAudio.Bounced(dedicatedSound);
            if (!dedicatedSound) return;

            var collider = __4.collider;
            if (VehicleRicochetPolicy.HitVehicle(collider) == null) return;
            var camera = ResourcesManager.mainCamera;
            if (camera == null || ResourcesManager.instance == null) return;
            Vector3 point = __4.point;
            if (!VehicleRicochetPolicy.WithinRange((camera.transform.position - point).sqrMagnitude)) return;
            string id=UnityEngine.Random.Range(0,2)==0?"tank_ricochet_1":"tank_ricochet_2";
            if(clips.TryGetValue(id,out var cached)&&cached!=null){Play(cached,point);return;}
            if(pending.TryGetValue(id,out var queue)){if(queue.Count<32)queue.Add(point);return;}
            pending[id]=new(){point};int ticket=generation;
            var callback=Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action<UnityEngine.Object>>(
                (System.Action<UnityEngine.Object>)(asset=>
                {
                    if(!enabled||ticket!=generation)return;
                    try
                    {
                        var clip=asset?.TryCast<AudioClip>();
                        if(clip==null)throw new InvalidOperationException("Missing ricochet clip: "+id);
                        clips[id]=clip;
                        if(pending.Remove(id,out var positions))foreach(var p in positions)Play(clip,p);
                    }
                    catch(Exception e){Disable(e);}
                }));
            ResourcesManager.instance.StartCoroutine(ItemsDatabase.LoadAsync(id,"er2bundle",true,callback,null!));
        }
        catch (Exception e) { Disable(e); }
    }
    private static void Play(AudioClip clip,Vector3 point)
    {
        var camera=ResourcesManager.mainCamera;
        if(camera==null||!VehicleRicochetPolicy.WithinRange((camera.transform.position-point).sqrMagnitude))return;
        // Acquire only after loading. Async loads must never hold a shared pool slot.
        var source=ResourcesManager.impactFxPool?.GetNext(point);
        if(source==null)return;
        source.gameObject.SetActive(true);source.enabled=true;source.mute=false;
        source.loop=false;source.playOnAwake=false;source.spatialBlend=1;source.dopplerLevel=0;
        source.rolloffMode=AudioRolloffMode.Linear;source.minDistance=VehicleRicochetPolicy.Near;source.maxDistance=VehicleRicochetPolicy.Range;
        source.volume=VehicleRicochetPolicy.Volume*SavableData.Settings.system.fxsVolume;
        source.pitch=UnityEngine.Random.Range(.6f,1.4f);source.clip=clip;source.Play();
    }
    private static bool BeforePrefabSound(SoundPlayerOptimized __instance)
    {
        if (!enabled) return true;
        try
        {
            var near = __instance.near_sound;
            return near == null || !VehicleRicochetPolicy.OriginalMaterial(__instance.bundle, near);
        }
        catch (Exception e) { Disable(e); return true; }
    }
    private static void Disable(Exception e)
    {
        if (!enabled) return;
        enabled = false;
        Plugin.Logger.LogWarning("Vehicle ricochet event audio fallback;original audio restored,other changes retained: " + e);
    }
    internal static void Shutdown()
    {
        enabled = false;generation++;pending.Clear();clips.Clear();
        harmony?.UnpatchSelf(); harmony = null;
    }
}
