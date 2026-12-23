using System.Collections;
using System.Reflection;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using UnityEngine;
using NativeIterator = Il2CppSystem.Collections.IEnumerator;

namespace ERRFO;

// Wrap a unique coroutine FACTORY, never a shared empty Dispose/OnDestroy.
internal static class AircraftCampaignPreload
{
    private static Harmony? harmony;
    [ThreadStatic] private static IBattle? loadingBattle;
    internal static void Initialize()
    {
        harmony = new Harmony(Plugin.Id + ".campaignpreload");
        try
        {
            // Vanilla skips the custom-prop stage. Its factory is also inlined
            // for custom missions. The outer iterator calls this factory at
            // RVA 0x550430 for BOTH routes, before actual scene loading.
            var matches=typeof(LoadingScreen2).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
                .Where(t=>t.Name.StartsWith("_Start_d__",StringComparison.Ordinal)&&t.GetMethod("MoveNext")?.ReturnType==typeof(bool))
                .SelectMany(t=>t.GetProperties().Select(p=>(Type:t,Holder:p,Battle:p.PropertyType.GetProperty("battleToStart"))))
                .Where(p=>p.Battle!=null&&typeof(IBattle).IsAssignableFrom(p.Battle.PropertyType)).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException("Loading Start iterator/battle holder contract changed; spawn prewarm remains active");
            holder=matches[0].Holder;battleProperty=matches[0].Battle!;
            harmony.Patch(matches[0].Type.GetMethod("MoveNext"),
                prefix:new HarmonyMethod(typeof(AircraftCampaignPreload),nameof(CaptureBattle)),
                finalizer:new HarmonyMethod(typeof(AircraftCampaignPreload),nameof(RestoreBattle)));
            harmony.Patch(AccessTools.Method(typeof(LoadingScreen2), "InstantiateSceneAsync"),
                postfix: new HarmonyMethod(typeof(AircraftCampaignPreload), nameof(AfterFactory)));
        }
        catch { harmony.UnpatchSelf(); throw; }
    }
    private static PropertyInfo holder=null!,battleProperty=null!;
    private static void CaptureBattle(object __instance,out IBattle? __state)
    {
        __state=loadingBattle;
        try{var h=holder.GetValue(__instance);loadingBattle=h==null?null:battleProperty.GetValue(h) as IBattle;}
        catch(Exception e){loadingBattle=null;Compatibility.Error("CampaignPreload","battle-holder",e);}
    }
    private static Exception? RestoreBattle(IBattle? __state, Exception? __exception)
    { loadingBattle = __state; return __exception; }
    private static void AfterFactory(string __0, ref NativeIterator __result)
    {
        if (__result == null) return;
        // Returning to the menu may leave the previous loadedBattle populated.
        if (__0 == LoadingScreen2.Scene_MainMenu || __0 == LoadingScreen2.Scene_Loading
            || __0 == LoadingScreen2.Scene_MapEditor) return;
        try
        {
            var battle = loadingBattle ?? MatchData.data?.loadedBattle;
            if (battle == null)
            { return; }
            __result = Run(__result, battle, __0).WrapToIl2Cpp();
        }
        catch (Exception error) { Plugin.Logger.LogWarning("Campaign audio preload wrapper skipped; native loading retained: " + error.Message); }
    }
    internal static IEnumerator Run(NativeIterator original, IBattle battle, string scene = "")
    {
        // Resource bundles and battle data are ready here, but the original
        // scene-loading iterator has not started. Cancellation disposes both.
        try
        {
            if(AircraftAudio.Enabled||AircraftProtection.Enabled||GroundCampaignPreload.Enabled)
            {
                var preparation = PrepareBattle(battle, scene);
                try
                {
                    while (true)
                    {
                        bool more; object? item;
                        try { more = preparation.MoveNext(); item = more ? preparation.Current : null; }
                        catch (Exception error)
                        { Plugin.Logger.LogWarning("Campaign preparation stopped; native scene load retained: " + error.Message); break; }
                        if (!more) break;
                        yield return item;
                    }
                }
                finally { (preparation as IDisposable)?.Dispose(); }
            }
            while (original.MoveNext())
            {
                MountedMachineGunCases.PreparePending();
                yield return original.Current;
            }
            var inventory=InventoryCampaignPreload.Prepare(battle,scene);
            try
            {
                while(true)
                {
                    bool more;object? current;
                    try{more=inventory.MoveNext();current=more?inventory.Current:null;}
                    catch(Exception e){Plugin.Logger.LogWarning("Inventory preparation deferred: "+e.Message);break;}
                    if(!more)break;
                    yield return current;
                }
            }
            finally{(inventory as IDisposable)?.Dispose();}
            // Live supports bind real vehicle/skin transforms only after the
            // native scene has instantiated them. Drain before yielding control.
            while(MountedMachineGunCases.PreparationPending)
            {MountedMachineGunCases.PreparePending();yield return null;}
            var debrisPool=MountedMachineGunCases.PreparePool(scene);
            try
            {
                while(true)
                {
                    bool more;object? current;
                    try{more=debrisPool.MoveNext();current=more?debrisPool.Current:null;}
                    catch(Exception e){Plugin.Logger.LogWarning("Debris pool preparation deferred; native loading retained: "+e.Message);break;}
                    if(!more)break;
                    yield return current;
                }
            }
            finally{(debrisPool as IDisposable)?.Dispose();}
        }
        finally { original.TryCast<Il2CppSystem.IDisposable>()?.Dispose(); }
    }
    private static IEnumerator PrepareBattle(IBattle battle, string scene)
    {
        var ground=GroundCampaignPreload.Prepare(battle,scene);
        try
        {
            while(true)
            {
                bool more;object? current;
                try{more=ground.MoveNext();current=more?ground.Current:null;}
                catch(Exception e){Plugin.Logger.LogWarning("Ground preparation stopped; native loading retained: "+e.Message);break;}
                if(!more)break;
                yield return current;
            }
        }
        finally{(ground as IDisposable)?.Dispose();}
        CampaignAircraft.SetBattle(battle);
        var ids = CollectSafely(battle);
        var deferredClips = new HashSet<IntPtr>();
        foreach (var id in ids)
        {
            Action[] armorJobs;
            try{armorJobs=AircraftArmorMeshes.Jobs(id);}
            catch(Exception error){armorJobs=Array.Empty<Action>();Plugin.Logger.LogWarning($"CAMPAIGN ARMOR DEFERRED: {id}; {error.Message}; spawn fallback retained.");}
            foreach(var job in armorJobs)
            {
                try{job();}catch(Exception error){Plugin.Logger.LogWarning($"CAMPAIGN ARMOR DEFERRED: {id}; {error.Message}; spawn fallback retained.");}
                yield return null;
            }
            var work = AircraftAudio.Enabled?PrepareAircraft(id):null;
            if (work == null) continue;
            foreach (var job in work)
            {
                // AudioClip.LoadAudioData may load in the background. Give it
                // real loading frames before touching PCM; failed clips defer
                // to the already existing Start/first-fire preparation.
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!job.Clips.Any(c => deferredClips.Contains(c.Pointer))
                    && job.Clips.Any(c => c.loadState == AudioDataLoadState.Loading)
                    && Time.realtimeSinceStartup < deadline) yield return null;
                try
                {
                    if (job.Clips.Any(c => c.loadState != AudioDataLoadState.Loaded))
                    {
                        foreach (var clip in job.Clips.Where(c => c.loadState != AudioDataLoadState.Loaded))
                            deferredClips.Add(clip.Pointer);
                        throw new InvalidOperationException("Audio data not ready; spawn preparation retained.");
                    }
                    if (job.Spec is AircraftAudioSpec spec)
                    {
                        bool fullSingle = spec.SoundFamily == "NS37Alternate";
                        var near = fullSingle ? job.Weapon.fireSound : job.Weapon.fireSound_loop;
                        var far = fullSingle ? job.Weapon.fireSound_distance : job.Weapon.fireSound_distance_loop;
                        if (near == null || far == null || (!fullSingle && (job.Weapon.fireSound_tail == null
                            || job.Weapon.fireSound_distance_tail == null)))
                            throw new InvalidOperationException("Missing loop/tail; spawn preparation retained.");
                        if (spec.Weapon == AircraftAudioPolicy.Thirty.Weapon)
                            near = AircraftThirtyTone.Loop(AircraftAudioAssets.ThirtyNearLoop(), spec);
                        AircraftAudioBank.Get(job.Weapon, spec, near, far, spec.Weapon == "ER2_TWD_Type99_fixed");
                    }
                }
                catch (Exception error) { Plugin.Logger.LogWarning($"Campaign air preload deferred: {id}/{job.Weapon.data?.name}: {error.Message}"); }
                yield return null; // Never batch every family into one frame.
            }
            yield return null;
        }
    }
    internal static string[] CollectSafely(IBattle battle)
    {
        try
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            void Add(string? id)
            {
                if (!string.IsNullOrWhiteSpace(id) && AircraftVolleyPolicy.CanonicalPlane(id).Length != 0) ids.Add(id);
            }
            var editor = battle.TryCast<MissionEditorBattleData.MissionEditorBattle>();
            if (editor != null)
            {
                if (editor.vphases != null) foreach (var phase in editor.vphases)
                {
                    if (phase == null) continue;
                    if (phase.vehicle_spawns != null) foreach (var vehicle in phase.vehicle_spawns) Add(vehicle?.vehicle_id);
                    if (phase.unit_spawns != null) foreach (var unit in phase.unit_spawns)
                        if (unit?.spawnOnVehicle != null) foreach (var vehicle in unit.spawnOnVehicle) Add(vehicle?.vehicle_id);
                }
                if (editor.placed_objects != null) foreach (var prop in editor.placed_objects)
                    if (prop != null && AircraftVolleyPolicy.CanonicalPlane(prop.prop_id).Length != 0) Add(prop.prop_id);
            }
            else
            {
                // Older scene missions can expose their configured spawners
                // here; otherwise the original spawn path remains authoritative.
                var manager = battle.TryCast<BattleManager>();
                if (manager?.phases != null) foreach (var phase in manager.phases)
                {
                    if (phase == null) continue;
                    foreach (var group in new[] { phase.alliedSpawns, phase.axisSpawns, phase.civilianSpawns })
                        if (group != null) foreach (var spawn in group)
                            if (spawn?.spawnOnVehicle != null) foreach (var vehicle in spawn.spawnOnVehicle) Add(vehicle?.vehiclePrefabID);
                }
            }
            if(P51CampaignMix.NeedsPreload(battle))Add(P51CampaignMix.Target);
            return ids.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }
        catch (Exception error)
        { Plugin.Logger.LogWarning("Campaign aircraft list unavailable; Start fallback retained: " + error.Message); return Array.Empty<string>(); }
    }
    internal sealed record Job(TurretWeapon Weapon, AircraftAudioSpec? Spec, AudioClip[] Clips);
    internal static List<Job>? PrepareAircraft(string id)
    {
        // Filter before asking the database to load any workshop/unknown prefab.
        if (AircraftVolleyPolicy.CanonicalPlane(id).Length == 0) return null;
        try
        {
            var prefab = ItemsDatabase.GetPropPrefabCached(id);
            var plane = prefab?.GetComponentInChildren<VehiclePlane>(true);
            if (plane == null) return null;
            string canonical = AircraftVolleyPolicy.CanonicalPlane(plane.name_id ?? "");
            if (canonical.Length == 0) canonical = AircraftVolleyPolicy.CanonicalPlane(id);
            canonical=AircraftVolleyPolicy.ResolvePlane(canonical);
            var source = prefab!.GetComponentsInChildren<TurretGun>(true)
                .Where(g => g != null && g.weapons != null).SelectMany(g => g.weapons)
                .Where(w => w?.data != null).ToArray();
            var jobs = new List<Job>();
            // Detached plain TurretWeapon data objects only. Never ApplyData
            // on a prefab's actual weapon, register a gun or instantiate a plane.
            foreach (var template in source)
            {
                var copy = new TurretWeapon { data = template.data }; copy.ApplyData();
                jobs.Add(new(copy, null, LoadClips(copy)));
            }
            foreach (var row in AircraftVolleyPolicy.Profiles.Where(p => p.Plane == canonical && p.Spec.AudioEnabled))
            {
                string donor = Donor(canonical, row.Spec.Weapon);
                var template = source.FirstOrDefault(w => w.data.name == donor);
                if(template==null&&canonical=="A6M2"&&row.Spec.Weapon==AircraftCannonData.Type99FixedWeapon)
                    template=CampaignAircraft.CannonTemplate();
                if (template == null) { Plugin.Logger.LogWarning($"Campaign weapon donor missing: {id}/{row.Spec.Weapon}; spawn fallback retained."); continue; }
                var copy = new TurretWeapon { data = template.data }; copy.ApplyData();
                AircraftAudioAssets.Prepare(copy, row.Spec);
                if (!AircraftAudioPolicy.TryGet(canonical, row.Spec.Weapon, out var spec, row.Spec.Barrels)) continue;
                if (spec.Weapon == AircraftAudioPolicy.Thirty.Weapon)
                    copy.fireSound_loop = AircraftAudioAssets.ThirtyNearLoop();
                // Dedicated alternating NS37 borrows complete single shots; its
                // bank retains them without building extracted loops or tails.
                jobs.Add(new(copy, spec, LoadClips(copy)));
            }
            return jobs;
        }
        catch (Exception error)
        { Plugin.Logger.LogWarning($"Campaign prefab preload deferred: {id}: {error.Message}"); return null; }
    }
    internal static string Donor(string plane, string weapon) => weapon switch
    {
        AircraftVariantPolicy.I16WingWeapon => "TWD_dp28_mag49_multi",
        AircraftCannonData.MacWeapon => "TWD_Browning30Cal_multi",
        AircraftCannonData.BredaWeapon => "TWD_breda_SAFATs_belt_multi",
        AircraftCannonData.MgffWeapon or AircraftCannonData.MgffMWeapon => "TWD_MG151_20_mag40_multi",
        AircraftCannonData.Mk103Weapon => "TWD_30mm_mk108_multi",
        AircraftCannonData.Type99FixedWeapon => "TWD_type97_at_mag7",
        AircraftCannonData.Type99RearWeapon => "TWD_type99_20mm_mag20",
        JapaneseAircraftPolicy.Ki30FrontWeapon or JapaneseAircraftPolicy.Ki30RearWeapon => "TWD_type97_belt",
        _ => weapon
    };
    private static AudioClip[] LoadClips(TurretWeapon weapon)
    {
        var clips = new[] { weapon.fireSound, weapon.fireSound_start, weapon.fireSound_loop, weapon.fireSound_tail,
            weapon.fireSound_distance, weapon.fireSound_distance_loop, weapon.fireSound_distance_tail }
            .OfType<AudioClip>().DistinctBy(c => c.Pointer).ToArray();
        foreach (var clip in clips) clip.LoadAudioData();
        return clips;
    }
}
