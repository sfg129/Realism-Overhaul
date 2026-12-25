using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Separate Harmony owner: an optional audio failure must not disable data changes.
internal static class AircraftAudio
{
    internal const string Owner = Plugin.Id + ".aircraftaudio";
    private static readonly Dictionary<IntPtr, AircraftAudioController> controllers = new();
    private static readonly AircraftAudioRetry retries = new();
    private static readonly RegistrySnapshot<IntPtr, AircraftAudioController> snapshot = new();
    private static Harmony? harmony;
    internal static bool Enabled => harmony!=null;
    internal const float VolumeScale=.65f;

    internal static void Initialize()
    {
        harmony = new Harmony(Owner);
        try
        {
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.PlayFireFX)),
                prefix: new HarmonyMethod(typeof(AircraftAudio), nameof(BeforeFx)){priority=Priority.First},
                postfix: new HarmonyMethod(typeof(AircraftAudio), nameof(AfterFx)));
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.OwnsFireSound)),
                prefix: new HarmonyMethod(typeof(AircraftAudio), nameof(OwnsSound)){priority=Priority.First});
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.StopFire)),
                postfix: new HarmonyMethod(typeof(AircraftAudio), nameof(StopSound)));
            harmony.Patch(AccessTools.Method(typeof(Vehicle), nameof(Vehicle.OnDestroy)),
                prefix: new HarmonyMethod(typeof(AircraftAudio), nameof(DestroyVehicle)));
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.Start)),
                postfix: new HarmonyMethod(typeof(AircraftAudio), nameof(WarmGun)));
            foreach (var method in new[] { nameof(TurretGun.HoldFire), nameof(TurretGun.HoldFireCombined) })
                harmony.Patch(AccessTools.Method(typeof(TurretGun), method),
                    prefix: new HarmonyMethod(typeof(AircraftAudio), nameof(HeldSound)));
        }
        catch
        {
            harmony.UnpatchSelf(); harmony = null;
            throw;
        }
    }

    private static void WarmGun(TurretGun __instance)
    {
        if (!Enabled) return;
        try
        {
            var vehicle = __instance.rootVehicle ?? __instance.GetRootVehicle();
            if (vehicle == null || __instance.weapons == null) return;
            string rawName=NativeNameReads.VehicleId(vehicle);
            string groundName=string.IsNullOrEmpty(rawName)?NativeNameReads.Name(vehicle.gameObject):rawName;
            if(GroundCombinedPolicy.Scout(groundName))
            {
                GroundCombinedFire.Prepare(__instance);
                // The 222 uses stock TurretGun sources even with separate selection.
                if(GroundWeaponPolicy.Normalize(groundName)!="SDKFZ250")return;
                foreach(var weapon in __instance.weapons)
                {
                    if(weapon?.data==null || !GroundCombinedPolicy.NativeSound(groundName,NativeNameReads.Name(weapon.data)))continue;
                    if(!controllers.TryGetValue(__instance.Pointer,out var groupController))
                    {groupController=new(__instance,vehicle);controllers.Add(__instance.Pointer,groupController);snapshot.Invalidate();}
                    groupController.Prepare(weapon,GroundCombinedPolicy.Sound(NativeNameReads.Name(weapon.data),weapon.roundPerMinute)).Prime();
                }
                return;
            }
            string vehicleName = AircraftVolleyPolicy.CanonicalPlane(rawName ?? "");
            if (vehicleName.Length == 0) vehicleName = AircraftVolleyPolicy.CanonicalPlane(NativeNameReads.Name(vehicle.gameObject));
            // Unknown/workshop units must not load clips, prime their shared
            // source or register effects just because they are aircraft.
            if (vehicleName.Length == 0) return;
            var nativeAA = __instance.weapons.Where(w => w != null && w.data != null
                && NativeAALoopPolicy.Matches(vehicleName, w.data.name)
                && w.firePosMulti != null && w.firePosMulti.Length == NativeAALoopPolicy.PhysicalBarrels(vehicleName)).ToArray();
            bool mustRegister=!vehicle.IsAirVehicle()&&!P51Volley.ForGun(__instance).Any()&&nativeAA.Length==0;
            P51Volley.PrepareGun(__instance);
            if(mustRegister)
            {
                if(!P51Volley.ForGun(__instance).Any())return;
                CannonWeaponExtension.RefreshPreparedSlots(__instance);
            }
            foreach (var state in P51Volley.ForGun(__instance))
            {
                try { AircraftAudioAssets.Prepare(state.Weapon, state.Spec); }
                catch(Exception error) { Plugin.Logger.LogWarning($"Aircraft audio material deferred for {state.Spec.Weapon}; other weapons continue: {error.Message}"); }
            }
            // Warm native resources only inside the explicit stock-unit scope.
            foreach (var weapon in __instance.weapons)
            {
                if (weapon == null) continue;
                foreach (var clip in new[] {weapon.fireSound, weapon.fireSound_start, weapon.fireSound_loop,
                    weapon.fireSound_tail, weapon.fireSound_distance, weapon.fireSound_distance_loop, weapon.fireSound_distance_tail})
                    if (clip != null) clip.LoadAudioData();
                if (!weapon.fireFx_loaded && !string.IsNullOrEmpty(weapon.fireFx_id))
                    weapon.LoadFireFx(weapon.firePosMulti != null && weapon.firePosMulti.Length > 0 ? weapon.firePosMulti[0] : weapon.firePos);
            }
            var states = P51Volley.ForGun(__instance).ToArray();
            foreach (var state in states) state.PrepareEffects();
            foreach (var state in states)
            {
                if (!AircraftAudioPolicy.TryGet(CampaignAircraft.ProfileName(vehicle), state.Spec.Weapon, out var spec, state.Spec.Barrels)
                    && !AircraftAudioPolicy.TryGet(NativeNameReads.Name(vehicle.gameObject), state.Spec.Weapon, out spec, state.Spec.Barrels)) continue;
                if (!controllers.TryGetValue(__instance.Pointer, out var controller))
                    { controllers.Add(__instance.Pointer, controller = new(__instance, vehicle)); snapshot.Invalidate(); }
                try { controller.Prepare(state.Weapon, spec).Prime(); }
                catch(Exception error) { Plugin.Logger.LogWarning($"Aircraft audio prewarm deferred for {state.Spec.Weapon}; other groups continue: {error.Message}"); }
            }
            foreach (var weapon in nativeAA)
            {
                AircraftAudioAssets.PrepareNativeAA(weapon);
                if (!controllers.TryGetValue(__instance.Pointer, out var controller))
                    { controllers.Add(__instance.Pointer, controller = new(__instance, vehicle)); snapshot.Invalidate(); }
                controller.Prepare(weapon, NativeAALoopPolicy.ForWeapon(NativeNameReads.Name(weapon.data))).Prime();
            }
            // No actual firing, ammunition charge, or controller shot event.
            if (nativeAA.Length == 0 && states.All(s => !s.Spec.AudioEnabled) && __instance.audioSource != null && !__instance.audioSource.isPlaying)
            {
                var original = __instance.audioSource.clip;
                try
                {
                    foreach (var weapon in __instance.weapons)
                    {
                        var clip = weapon?.fireSound_loop ?? weapon?.fireSound;
                        if (clip == null) continue;
                        __instance.audioSource.clip = clip;
                        AircraftAudioChannel.PrimeSource(__instance.audioSource, null);
                    }
                }
                finally { __instance.audioSource.clip = original; }
            }
        }
        catch (Exception error)
        {
            // A late resource is retried by the existing firing fallback.
            Plugin.Logger.LogWarning("Aircraft prewarm incomplete; fire fallback retained: " + error.Message);
        }
    }
    private readonly record struct UnrelatedAudio(IntPtr Owner,IntPtr Data,string Profile,string Raw,string Weapon,int Barrels);
    private static readonly Dictionary<(IntPtr,IntPtr),UnrelatedAudio> unrelatedAudio=new();
    private static bool BeforeFx(TurretGun __instance, TurretWeapon __0, Transform __1, out AircraftAudioGroup? __state)
    {
        __state = null;

        if(!Enabled||__0 is null)return true;
        if(retries.Blocked(__instance.Pointer,__0.Pointer,Time.unscaledTime))
        {
            if(!retries.CheckDue(__instance.Pointer,__0.Pointer,Time.unscaledTime)||!retries.Resource(__instance.Pointer,__0.Pointer,ResourceStamp(__0)))return true;
            Compatibility.Report("AircraftAudio",__0.data?.name??"unknown","RESOURCE_CHANGED_RETRY","source identity/load state changed; retry re-enabled");
        }
        if (controllers.TryGetValue(__instance.Pointer, out var ready) && ready.Get(__0.Pointer) is { } prepared)
        { __state = prepared; return true; }
        try
        {
            var vehicle = __instance.rootVehicle ?? __instance.GetRootVehicle();
            if (vehicle == null || __0.data == null) return true;
            SoundOverride.CheckEmitter(__instance,__0);
            string id = CampaignAircraft.ProfileName(vehicle);string weaponName=NativeNameReads.Name(__0.data);string rawName=NativeNameReads.Name(vehicle.gameObject);
            // Shoot temporarily exposes only the currently firing muzzle.
            // Recover the full registered layout when lazy preparation runs
            // inside that native call (e.g. after a missed Start prewarm).
            int barrels = P51Volley.ForWeapon(__0)?.Spec.Barrels ?? __0.firePosMulti?.Length ?? 0;
            var key=(__instance.Pointer,__0.Pointer);var signature=new UnrelatedAudio(vehicle.Pointer,__0.data.Pointer,id,rawName,weaponName,barrels);
            if(unrelatedAudio.TryGetValue(key,out var prior)&&prior==signature)return true;
            bool rawGround=GroundCombinedPolicy.NativeSound(id,weaponName)
                ||GroundCombinedPolicy.NativeSound(rawName,weaponName);
            AircraftAudioSpec spec;
            if(rawGround)spec=GroundCombinedPolicy.Sound(weaponName,__0.roundPerMinute);
            else if (!AircraftAudioPolicy.TryGet(id, weaponName, out spec, barrels)
                && !AircraftAudioPolicy.TryGet(rawName, weaponName, out spec, barrels))
            {
                if(unrelatedAudio.Count>=512){unrelatedAudio.Clear();}
                unrelatedAudio[key]=signature;return true;
            }
            unrelatedAudio.Remove(key);
            retries.Resource(__instance.Pointer,__0.Pointer,ResourceStamp(__0));
            if (spec.NativeLoop && !rawGround)
            {
                string scopeName = NativeAALoopPolicy.PhysicalBarrels(id) == 0 ? rawName : id;
                if (__0.firePosMulti == null || __0.firePosMulti.Length != NativeAALoopPolicy.PhysicalBarrels(scopeName)) return true;
                AircraftAudioAssets.PrepareNativeAA(__0);
            }
            else if (!rawGround && !P51Volley.Active(__instance, __0)) return true;
            if (!controllers.TryGetValue(__instance.Pointer, out var controller))
            {
                controller = new AircraftAudioController(__instance, vehicle);
                controllers.Add(__instance.Pointer, controller); snapshot.Invalidate();
            }
            __state = controller.Prepare(__0, spec);
        }
        catch (Exception e) { FailWeapon(__instance.Pointer, __0.Pointer, e, "prepare"); }
        return true; // Native visual FX, muzzle light and animations still execute.
    }

    private static void AfterFx(TurretGun __instance, TurretWeapon __0, Transform __1, AircraftAudioGroup? __state)
    {
        if (__state is null) return;
        try
        {
            __state.Shot(__1, Time.time);
            if (!P51Volley.Dispatching(__0)) retries.Succeeded(__instance.Pointer, __0.Pointer);
        }
        catch (Exception e) { FailWeapon(__instance.Pointer, __0.Pointer, e, "shot"); }
    }

    private static bool OwnsSound(TurretGun __instance, TurretWeapon __0, ref bool __result)
    {
        if (Enabled && __0 is not null && retries.HasFailure(__instance.Pointer, __0.Pointer)
            && (!controllers.TryGetValue(__instance.Pointer, out var recovering) || !recovering.Has(__0.Pointer)))
        { __result = true; return false; } // Keep this group's fallback audible under All weapon.
        // Native single-shot heavy cannons and rockets must also be audible
        // under All weapon alongside our independent custom MG/cannon groups.
        if (__0 != null && P51Volley.ForWeapon(__0) is { } physical && !physical.Spec.AudioEnabled
            && __instance.combinedFireActive)
        { __result = true; return false; }
        if (Enabled && __0 is not null && controllers.TryGetValue(__instance.Pointer, out var controller)
            && controller.Has(__0.Pointer))
        {
            __result = false; // Only suppress stock sound, never the entire PlayFireFX method.
            return false;
        }
        if (Enabled && controllers.TryGetValue(__instance.Pointer, out var mixed)
            && (AircraftAudioPolicy.NativeAllWeaponSound(mixed.Vehicle.name_id ?? "", __0?.data?.name ?? "", __instance.combinedFireActive, true)
                || AircraftAudioPolicy.NativeAllWeaponSound(mixed.Vehicle.gameObject.name, __0?.data?.name ?? "", __instance.combinedFireActive, true)))
        { __result = true; return false; }
        return true;
    }

    private static void HeldSound(TurretGun __instance)
    {
        if (!Enabled) return;
        var vehicle=__instance.rootVehicle ?? __instance.GetRootVehicle();
        if (vehicle==null) return;
        string id=AircraftVolleyPolicy.CanonicalPlane(NativeNameReads.VehicleId(vehicle) ?? "");
        if (id.Length==0) id=AircraftVolleyPolicy.CanonicalPlane(NativeNameReads.Name(vehicle.gameObject));
        if (id is not ("M45Quadmount" or "M3 Half-Track M45 Quadmount") && !MixedAAPolicy.Matches(id)) return;
        if (!controllers.ContainsKey(__instance.Pointer)) WarmGun(__instance);
        if (controllers.TryGetValue(__instance.Pointer,out var controller)) controller.LastHeldUnscaled=Time.unscaledTime;
    }

    private static void StopSound(TurretGun __instance)
    {

        if (controllers.TryGetValue(__instance.Pointer, out var controller)) controller.Stop();
    }

    private static void DestroyVehicle(Vehicle __instance)
    {
        foreach (var pair in snapshot.Get(controllers))
            if (pair.Value.Vehicle.Pointer == __instance.Pointer) Remove(pair.Key);
    }

    internal static void Tick()
    {
        foreach (var pair in snapshot.Get(controllers))
        {
            try
            {
                if (!Enabled || !pair.Value.Alive) { Remove(pair.Key); continue; }
                pair.Value.Tick();
            }
            catch (Exception e)
            {
                Remove(pair.Key);
                Plugin.Logger.LogWarning("Aircraft audio controller removed; next fire may prepare again: " + e);
            }
        }
    }
    private static AircraftAudioResourceStamp ResourceStamp(TurretWeapon w)
    {var data=w.data;var near=w.fireSound_loop;var far=w.fireSound_distance_loop;var tail=w.fireSound_tail;return new(data?.Pointer??IntPtr.Zero,near?.Pointer??IntPtr.Zero,far?.Pointer??IntPtr.Zero,tail?.Pointer??IntPtr.Zero,near==null?-1:(int)near.loadState,far==null?-1:(int)far.loadState);}

    internal static void FailWeapon(IntPtr key, IntPtr weapon, Exception error, string stage)
    {
        string name = controllers.TryGetValue(key, out var controller) ? controller.RemoveWeapon(weapon) : weapon.ToString();
        bool permanent=error is CompatibilityMismatchException or MissingMethodException or MissingFieldException or TypeLoadException;
        float delay=retries.Fail(key,weapon,Time.unscaledTime);if(permanent)retries.Disable(key,weapon);
        Compatibility.Report("AircraftAudio",name,permanent?"CHANGED_BLOCKED":float.IsPositiveInfinity(delay)?"WAIT_RESOURCE":"RETRY_DEFERRED",$"stage={stage};retry="+(permanent||float.IsPositiveInfinity(delay)?"only-after-resource-change":delay.ToString("F0")+"s")+";native playback and other weapon groups retained;"+CompatibilityLedger.Describe(error));
    }
    private static readonly List<(IntPtr,IntPtr)> removeBuffer=new(8);
    private static void Remove(IntPtr key)
    {
        retries.ForgetGun(key);
        if(unrelatedAudio.Count>0)
        {
            removeBuffer.Clear();
            foreach(var item in unrelatedAudio.Keys)if(item.Item1==key)removeBuffer.Add(item);
            for(int i=0;i<removeBuffer.Count;i++)unrelatedAudio.Remove(removeBuffer[i]);
            removeBuffer.Clear();
        }
        if (!controllers.Remove(key, out var controller)) return;
        snapshot.Invalidate();
        try { controller.Dispose(); }
        catch (Exception error) { Plugin.Logger.LogWarning("Aircraft audio cleanup: " + error.Message); }
    }
    internal static void ResetGun(IntPtr key) => Remove(key);
    internal static void DisableWeapon(IntPtr gun,IntPtr weapon)
    {if(controllers.TryGetValue(gun,out var controller))controller.RemoveWeapon(weapon);retries.Disable(gun,weapon);}

    internal static void StopGun(IntPtr key)
    { if (controllers.TryGetValue(key, out var controller)) controller.Stop(); }
    internal static void StopWeapon(IntPtr key, TurretWeapon weapon)
    { if (controllers.TryGetValue(key, out var controller)) controller.StopWeapon(weapon.Pointer); }
    internal static void CommitVolley(IntPtr key, TurretWeapon weapon)
    {
        try
        {
            if (controllers.TryGetValue(key, out var controller) && controller.Has(weapon.Pointer))
            { controller.CommitVolley(weapon.Pointer); retries.Succeeded(key, weapon.Pointer); }
        }
        catch (Exception error) { FailWeapon(key, weapon.Pointer, error, "volley"); }
    }
    internal static void Shutdown()
    {
        foreach (var pair in snapshot.Get(controllers)) Remove(pair.Key);
        snapshot.Clear();
        retries.Clear();unrelatedAudio.Clear(); harmony?.UnpatchSelf(); harmony = null; AircraftAudioBank.Clear(); AircraftAudioAssets.Clear(); AircraftAudioLifetime.Clear();
    }
}

internal sealed class AircraftAudioController
{
    internal readonly TurretGun Gun;
    internal readonly Vehicle Vehicle;
    internal float LastHeldUnscaled=float.NegativeInfinity;
    private readonly Dictionary<IntPtr, AircraftAudioGroup> groups = new();
    internal bool Alive => Gun != null && Vehicle != null && Gun.isActiveAndEnabled && !Vehicle.vehicleDisabled;
    internal AircraftAudioController(TurretGun gun, Vehicle vehicle) { Gun = gun; Vehicle = vehicle; }
    internal bool Has(IntPtr weapon) => groups.ContainsKey(weapon);
    internal AircraftAudioGroup? Get(IntPtr weapon) => groups.GetValueOrDefault(weapon);
    internal int ActiveGroups
    {
        get { int count=0; foreach(var group in groups.Values) if(group.Firing)count++; return Math.Max(1,count); }
    }
    internal AircraftAudioGroup Prepare(TurretWeapon weapon, AircraftAudioSpec spec)
    {
        if (!groups.TryGetValue(weapon.Pointer, out var group))
        {
            group = new AircraftAudioGroup(this, weapon, spec);
            groups.Add(weapon.Pointer, group);
        }
        return group;
    }
    internal void Tick()
    {
        int active = ActiveGroups;
        List<(IntPtr Weapon, Exception Error)>? failures = null;
        foreach (var pair in groups)
            try { pair.Value.Tick(active); }
            catch (Exception error) { (failures ??= new()).Add((pair.Key, error)); }
        if (failures != null)
            foreach (var item in failures) AircraftAudio.FailWeapon(Gun.Pointer, item.Weapon, item.Error, "update");
    }
    internal void Stop() { foreach (var group in groups.Values) group.Stop(); }
    internal void StopWeapon(IntPtr weapon)
    { if (groups.TryGetValue(weapon, out var group)) group.Stop(); }
    internal void CommitVolley(IntPtr weapon)
    { if (groups.TryGetValue(weapon, out var group)) group.CommitVolley(); }
    internal string RemoveWeapon(IntPtr weapon)
    {
        if (!groups.Remove(weapon, out var group)) return weapon.ToString();
        string name = group.WeaponName;
        try { group.Dispose(); }
        catch (Exception error) { Plugin.Logger.LogWarning("Aircraft audio group cleanup: " + error); }
        return name;
    }
    internal void Dispose() { foreach (var group in groups.Values) group.Dispose(); groups.Clear(); }
}

internal sealed class AircraftAudioVoice
{
    internal readonly Transform Barrel;
    internal readonly AudioSource Near,Far;
    internal readonly AircraftAudioChannel NearPlayback,FarPlayback;
    internal float LastShot = float.NegativeInfinity;
    internal int Burst = -1;
    internal bool Withheld;
    internal float MixWeight = 1f;
    internal float ExhaustionTrim = 1f;
    internal bool Active => NearPlayback.Active || FarPlayback.Active;
    internal AircraftAudioVoice(Transform barrel, AudioSource near, AudioSource far, TurretWeapon weapon, bool phaseAligned,
        AudioClip? nearTail, AudioClip? farTail, AudioClip nearLoop, AudioClip farLoop, bool eventShots = false, float nearAttackGain = 1f, bool autoRelease = false, bool useScheduledShots = true)
    {
        Barrel = barrel; Near = near; Far = far;
        NearPlayback = new(near, phaseAligned ? null : weapon.fireSound_start, nearLoop, nearTail, eventShots, nearAttackGain, autoRelease, useScheduledShots);
        FarPlayback = new(far, phaseAligned ? null : weapon.fireSound_distance, farLoop, farTail, eventShots, 1f, autoRelease, useScheduledShots);
    }
    internal void Dispose()
    {
        if (Near != null) UnityEngine.Object.Destroy(Near.gameObject);
        if (Far != null) UnityEngine.Object.Destroy(Far.gameObject);
    }
}

internal sealed class AircraftAudioGroup
{
    internal string WeaponName => spec.Weapon;
    private readonly AircraftAudioController controller;
    private readonly TurretWeapon weapon;
    private readonly AircraftAudioSpec spec;
    private readonly List<AircraftAudioVoice> voices = new();
    private readonly List<(Transform Barrel, float Time)> pendingVolley = new();
    private readonly HashSet<IntPtr> volleyBarrels = new();
    private AudioClip? nearResidual,farResidual;
    private AudioClip[]? nearShots,farShots;
    private readonly AudioClip nearLoop,farLoop;
    private readonly float nominalPeriod;
    private float period,lastShot = float.NegativeInfinity,stopTime = float.PositiveInfinity;
    private float nextVolumeUpdate;
    private float nearVolume,farVolume,nearBlend,farBlend;
    private int nearPriority,farPriority;
    private int burst,events,cannonWaves;
    private float lastShotUnscaled,minimumStop;
    private bool EventShots => AircraftAudioPolicy.EventShots(spec);
    private bool RawGround => spec.SoundFamily==GroundCombinedPolicy.RawSound;
    private bool Mustang => P51Volley.ForWeapon(weapon)?.Spec == AircraftVolleyPolicy.Mustang;
    private bool OneLayer => spec.NativeLoop || spec.SoundFamily == "MaximQuad";
    private readonly FirstMuzzleAudioGate firstMuzzle = new();
    private readonly bool sharedLoop;
    private int lastAudioCycle = -1;
    private bool Volley => !spec.NativeLoop; // Native AA replaces audio only, never projectile dispatch.
    internal bool Playing { get { foreach(var voice in voices)if(voice.Active)return true;return false; } }
    internal bool Firing => Playing && float.IsPositiveInfinity(stopTime);

    internal AircraftAudioGroup(AircraftAudioController controller, TurretWeapon weapon, AircraftAudioSpec spec)
    {
        this.controller = controller; this.weapon = weapon; this.spec = spec;
        var state = P51Volley.ForWeapon(weapon);
        var volley = state?.Spec;
        sharedLoop = state?.OnPlane == true && spec.Barrels > 1 && !OneLayer
            && !EventShots && !RawGround && spec.SoundFamily != "HeavySingle";
        if (volley != null) AircraftAudioAssets.Prepare(weapon, volley);
        if(RawGround && spec.Weapon!="TWD_Flak38AA_mag20")
            SoundOverride.Native(weapon).Write(weapon);
        nominalPeriod = period = AircraftAudioPolicy.TrialPeriod(spec, weapon.roundPerMinute);
        var positions = P51Volley.FirePositions(weapon);
        bool fullSingle = spec.SoundFamily == "NS37Alternate";
        var nearMaterial = fullSingle ? weapon.fireSound : weapon.fireSound_loop;
        var farMaterial = fullSingle ? weapon.fireSound_distance : weapon.fireSound_distance_loop;
        if (OneLayer && !RawGround && controller.Gun.audioSource != null)
            positions = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Transform>(new[] { controller.Gun.audioSource.transform });
        if (positions is null || positions.Length != (OneLayer ? 1 : spec.Barrels)
            || nearMaterial == null || farMaterial == null
            || controller.Gun.audioSource == null) throw new CompatibilityMismatchException("Aircraft loop/barrel layout differs from verified asset baseline");
        nearLoop = nearMaterial; farLoop = farMaterial;
        try
        {
            if (spec.Weapon == AircraftAudioPolicy.Thirty.Weapon)
            {
                nearLoop = AircraftThirtyTone.Loop(AircraftAudioAssets.ThirtyNearLoop(), spec);
            }
            bool keepZeroOrGroundAudio = spec.Weapon == "ER2_TWD_Type99_fixed"
                || !NativeVehicleViews.Is<VehiclePlane>(controller.Vehicle);
            if(RawGround)
            {
                // 250/9 keeps its original attack, rate and stereo channels.
                foreach(var clip in new[]{nearLoop,farLoop,weapon.fireSound_tail,weapon.fireSound_distance_tail,weapon.fireSound_start,weapon.fireSound_distance})
                    if(clip!=null){AircraftAudioLifetime.RetainSource(clip);clip.LoadAudioData();}
            }
            var bank = AircraftAudioBank.Get(weapon, spec, nearLoop, farLoop, keepZeroOrGroundAudio && !RawGround);
            nearResidual = bank.NearTail; farResidual = bank.FarTail;
            nearShots = bank.NearShots; farShots = bank.FarShots;
            // Multiple spatial playbacks of one loop can drift apart even
            // with identical DSP start times. Mix one emitter pair per battery.
            bool crusaderCannon = spec.SoundFamily == CrusaderCannonSoundPolicy.Family;
            bool useScheduledShots = keepZeroOrGroundAudio && !crusaderCannon;
            foreach (var barrel in positions)
            {
                if (barrel == null) throw new InvalidOperationException("Missing aircraft barrel");
                AudioSource? near = null,far = null;
                try
                {
                    near = CreateSource(barrel, nearLoop, "near");
                    far = CreateSource(barrel, farLoop, "far");
                    if (sharedLoop)
                    {
                        Vector3 center = Vector3.zero;
                        foreach (var muzzle in positions)
                        {
                            if (muzzle == null) throw new InvalidOperationException("Missing aircraft barrel");
                            center += barrel.InverseTransformPoint(muzzle.position);
                        }
                        near.transform.localPosition = far.transform.localPosition = center / positions.Length;
                    }
                    voices.Add(new AircraftAudioVoice(barrel, near, far, weapon, !RawGround && (Volley || spec.NativeLoop),
                        crusaderCannon ? null : nearResidual, farResidual, nearLoop, farLoop, EventShots, AircraftAudioPolicy.NearAttackGain(spec), spec.SoundFamily == "AAFirstShot", useScheduledShots));
                    if (sharedLoop) break;
                }
                catch
                {
                    if (near != null) UnityEngine.Object.Destroy(near.gameObject);
                    if (far != null) UnityEngine.Object.Destroy(far.gameObject);
                    throw;
                }
            }
            UpdateVolumes();
        }
        catch { Dispose(); throw; }
    }

    private AudioSource CreateSource(Transform barrel, AudioClip clip, string distance)
    {
        var go = new GameObject("ER2AudioTrial_" + spec.Weapon + "_" + distance);
        try
        {
            var source = go.AddComponent<AudioSource>(); var template = controller.Gun.audioSource;
            source.playOnAwake = false; source.loop = true; source.clip = SoundOverride.Voice(clip);
            source.rolloffMode = template.rolloffMode;
            if (template.rolloffMode == AudioRolloffMode.Custom)
                source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, template.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            source.minDistance = template.minDistance; source.maxDistance = template.maxDistance;
            source.spatialBlend = template.spatialBlend; source.spread = 0;
            source.dopplerLevel = template.dopplerLevel;
            source.reverbZoneMix = template.reverbZoneMix; source.priority = template.priority;
            source.bypassEffects = template.bypassEffects; source.bypassListenerEffects = template.bypassListenerEffects;
            source.bypassReverbZones = template.bypassReverbZones;
            // Keep the validated Zero treatment; other aircraft inherit the
            // original source's map reverb for the isolated audio comparison.
            if(distance=="near" && spec.Weapon=="ER2_TWD_Type99_fixed"
                && NativeVehicleViews.Is<VehiclePlane>(controller.Vehicle))
            {source.bypassReverbZones=true;source.reverbZoneMix=0;}
            SoundOverride.Isolate(source);
            source.volume = 0;
            AircraftAudioSpatial.Bind(source, barrel);
            return source;
        }
        catch { UnityEngine.Object.Destroy(go); throw; }
    }

    internal void Prime()
    {
        if (Playing) return;
        foreach (var voice in voices)
        {
            voice.NearPlayback.Prime(EventShots ? nearShots![0] : null);
            voice.FarPlayback.Prime(EventShots ? farShots![0] : null);
        }
    }
    internal void Shot(Transform barrel, float now)
    {
        if (spec.SoundFamily == "AAFirstShot" && !firstMuzzle.Accept(barrel.Pointer, now, 60f / Math.Max(1, weapon.roundPerMinute))) return;
        if (sharedLoop && P51Volley.ForWeapon(weapon)?.Wing is { Initialized: true } wing)
        {
            // The first real shot owns this cycle. Draining the other pairs
            // after StopFire must never start another burst.
            if (lastAudioCycle == wing.Cycles) return;
            lastAudioCycle = wing.Cycles;
            PlaySharedLoop(now, wing.ActiveCount);
            return;
        }
        if (Volley && P51Volley.Dispatching(weapon)) { pendingVolley.Add((barrel, now)); return; }
        if (sharedLoop) PlaySharedLoop(now, spec.Barrels);
        else PlayShot(barrel, now);
    }
    private void PlaySharedLoop(float now, int activeCount)
    {
        if (activeCount <= 0) return;
        float weight = Mustang ? AircraftAudioPolicy.MustangVolleyWeight(activeCount)
            : AircraftAudioPolicy.ExhaustionWeight(spec, activeCount);
        voices[0].MixWeight = activeCount * weight;
        voices[0].ExhaustionTrim = AircraftAudioPolicy.ExhaustionTrim(weight);
        PlayShot(voices[0].Barrel, now);
    }
    internal void CommitVolley()
    {
        try
        {
            if (sharedLoop)
            {
                // Synchronous groups without stagger still know the actual
                // surviving barrel count only at the end of the batch.
                if (pendingVolley.Count == 0) return;
                volleyBarrels.Clear();
                foreach (var shot in pendingVolley) volleyBarrels.Add(shot.Barrel.Pointer);
                PlaySharedLoop(pendingVolley[0].Time, volleyBarrels.Count);
                return;
            }
            var wing = P51Volley.ForWeapon(weapon)?.Wing;
            if (OneLayer)
            {
                int cycle = wing?.Cycles ?? -1;
                if (pendingVolley.Count > 0 && (cycle < 0 || cycle != lastAudioCycle))
                { lastAudioCycle = cycle; voices[0].Withheld = false; PlayShot(pendingVolley[0].Barrel, pendingVolley[0].Time); }
                return;
            }
            volleyBarrels.Clear();
            foreach(var shot in pendingVolley)volleyBarrels.Add(shot.Barrel.Pointer);
            int activeCount = !EventShots && wing?.Initialized == true ? wing.ActiveCount : volleyBarrels.Count;
            float weight = EventShots ? MathF.Sqrt(spec.Barrels / (float)Math.Max(1, activeCount))
                : Mustang ? AircraftAudioPolicy.MustangVolleyWeight(activeCount) : AircraftAudioPolicy.ExhaustionWeight(spec, activeCount);
            // Shot-event batches can contain only one delayed pair even while
            // all guns still have ammo. Trim the cycle's available group, not
            // that partial batch (or alternating NS-37's normal single shot).
            float trimWeight = EventShots
                ? wing?.Initialized == true ? MathF.Sqrt(spec.Barrels / (float)Math.Max(1, wing.ActiveCount)) : 1f
                : weight;
            float trim = AircraftAudioPolicy.ExhaustionTrim(trimWeight);
            foreach (var voice in voices)
            {
                // A staggered pair is one portion of the requested gun group.
                // Later pairs must not stop earlier loops, or treat every pair
                // as the Mustang's special exhausted-outer-guns state.
                voice.Withheld = !volleyBarrels.Contains(voice.Barrel.Pointer);
                // Set the whole volley before starting any voice. Do not count
                // old outer-gun residuals as still-firing guns, or reset the
                // inner pair's weight to one on StopFire / empty ammunition.
                if (!voice.Withheld) { voice.MixWeight = weight; voice.ExhaustionTrim = trim; }
            }
            int commonVariant = EventShots && pendingVolley.Count > 0 ? cannonWaves++ & int.MaxValue : -1;
            double commonStart=AudioSettings.dspTime+.02;
            foreach (var shot in pendingVolley) PlayShot(shot.Barrel, shot.Time, commonVariant,commonStart);
        }
        finally { pendingVolley.Clear(); }
    }
    private void PlayShot(Transform barrel, float now, int commonVariant = -1, double commonStart = 0)
    {
        var voice = OneLayer || sharedLoop ? voices[0] : voices.FirstOrDefault(v => v.Barrel.Pointer == barrel.Pointer)
            ?? throw new CompatibilityMismatchException("Actual fire position is outside the verified barrel group");
        voice.Withheld = false;
        if (Firing)
        {
            if (!Volley && !spec.NativeLoop) period = AircraftAudioPolicy.ObservePeriod(period, nominalPeriod, now - voice.LastShot);
        }
        else
        {
            // A new press may arrive before LateUpdate finished the release.
            // Do not lose the previous burst's release when stopTime resets.
            if (Playing) foreach (var v in voices)
            {
                v.NearPlayback.Release();
                v.FarPlayback.Release();
            }
            period = nominalPeriod; burst++;
        }
        voice.LastShot = lastShot = now;
        lastShotUnscaled = Time.unscaledTime;
        // One short P51 volley still plays its first loop pulse. Never run the
        // full prerecorded multi-shot attack after trigger release. Only the
        // prepared residual tail follows the short loop release fade.
        if (Volley && !EventShots) minimumStop = lastShotUnscaled + nominalPeriod / MathF.Max(.001f, Time.timeScale) - AircraftAudioPolicy.StopFade;
        if(spec.SoundFamily=="M45Loop") minimumStop=lastShotUnscaled+nominalPeriod/MathF.Max(.001f,Time.timeScale)-AircraftAudioPolicy.StopFade;
        stopTime = float.PositiveInfinity;
        events++;
        var pitch = Pitch(voice, true);
        if (EventShots)
        {
            voice.Burst = burst;
            var (close,far)=DistanceBand();
            float level = AircraftAudioPolicy.LimitPeak(AircraftAudioPolicy.MixGain(spec, controller.ActiveGroups, AircraftAudio.VolumeScale),
                spec.Barrels, close ? nearVolume : far ? farVolume : 0);
            int variant = commonVariant >= 0 ? commonVariant : (events - 1) & int.MaxValue;
            var nearShot = nearShots?[variant % nearShots.Length]; var farShot = farShots?[variant % farShots.Length];
            if (nearShot == null || farShot == null)
                throw new InvalidOperationException($"{spec.Weapon}: cached cannon shot variant {variant} was unloaded (near={nearShot != null}, far={farShot != null})");
            if(commonStart<=0)commonStart=AudioSettings.dspTime+.02;
            voice.NearPlayback.BeginShot(nearShot, ResourcesManager.TimeScalePitch, close ? AircraftAudioPolicy.NearLevel(spec,nearVolume * level * voice.MixWeight * voice.ExhaustionTrim) : 0,commonStart);
            voice.FarPlayback.BeginShot(farShot, ResourcesManager.TimeScalePitch, far ? farVolume * level * voice.MixWeight * voice.ExhaustionTrim : 0,commonStart);
        }
        else if (voice.Burst != burst || !voice.Active || (Volley && (voice.NearPlayback.Phase == AircraftAudioPhase.Tail
            || voice.FarPlayback.Phase == AircraftAudioPhase.Tail)))
        {
            voice.Burst = burst;
            double scheduled = sharedLoop ? AudioSettings.dspTime + .02 : Volley ? P51Volley.AudioStart(weapon) : 0;
            if (Volley) minimumStop += MathF.Max(0, (float)(scheduled - AudioSettings.dspTime));
            voice.NearPlayback.Begin(pitch.Near, scheduled);
            voice.FarPlayback.Begin(pitch.Far, scheduled);
        }
        Tick(controller.ActiveGroups, false);
    }

    private (float Near,float Far) Pitch(AircraftAudioVoice voice, bool forceLoop = false)
    {
        float timePitch = ResourcesManager.TimeScalePitch;
        if (EventShots || RawGround) return (timePitch,timePitch);
        return ((Volley || spec.NativeLoop) && !forceLoop && voice.NearPlayback.Phase == AircraftAudioPhase.Tail ? timePitch
            : AircraftAudioPolicy.Pitch(period, nearLoop.length, spec.NearRounds, timePitch),
            (Volley || spec.NativeLoop) && !forceLoop && voice.FarPlayback.Phase == AircraftAudioPhase.Tail ? timePitch
            : AircraftAudioPolicy.Pitch(period, farLoop.length, spec.FarRounds, timePitch));
    }

    // Same two LOD thresholds as stock UseCloseSound / UseDistantSound.
    // A third-party veto of native fire should not silence our private voices.
    private (bool Near,bool Far) DistanceBand()
    {
        var v=controller.Vehicle;
        bool close=!v.IsLodded((int)TurretGun.distant_sound_min_dist);
        return (close,!close&&!v.IsLodded(v.MaxFiringHearDistance()));
    }
    private void UpdateVolumes()
    {
        var gun = controller.Gun; var original = gun.audioSource;
        try
        {
            // Reuse the game's settings/player/LOD volume rules, but never leave
            // our source installed in the shared stock audio field.
            gun.audioSource = voices[0].Near; gun.audioSource.volume=0; gun.FixAudioSourceVolumes(true, controller.Vehicle);
            nearVolume = voices[0].Near.volume; nearBlend = voices[0].Near.spatialBlend; nearPriority = voices[0].Near.priority;
            gun.audioSource = voices[0].Far; gun.audioSource.volume=0; gun.FixAudioSourceVolumes(false, controller.Vehicle);
            farVolume = voices[0].Far.volume; farBlend = voices[0].Far.spatialBlend; farPriority = voices[0].Far.priority;
        }
        finally { gun.audioSource = original; }
        float slider=SavableData.Settings.system.fxsVolume;
        float scale=.25f;
        if(!(nearVolume>0))
        {
            var seats=controller.Vehicle.seats;
            int seat=gun.GetTurretSeatIdOnVehicle();
            if(seats!=null && (uint)seat<(uint)seats.Length && seats[seat]?.unitSet is {} unit && unit!=null)
                scale=.5f*unit.PlayerSoundMultipler;
        }
        nearVolume=SoundOverride.Gain(nearVolume,slider,scale);
        farVolume=SoundOverride.Gain(farVolume,slider,1);
        foreach(var voice in voices)
        {
            if(voice.Near.mute || voice.Near.outputAudioMixerGroup!=null)SoundOverride.Isolate(voice.Near);
            if(voice.Far.mute || voice.Far.outputAudioMixerGroup!=null)SoundOverride.Isolate(voice.Far);
            voice.Near.spatialBlend=nearBlend;voice.Far.spatialBlend=farBlend;
            voice.Near.priority=nearPriority;voice.Far.priority=farPriority;
        }
        nextVolumeUpdate = Time.unscaledTime + 0.1f;
    }

    private bool Selected()
    {
        var gun = controller.Gun;
        if (gun.combinedFireActive)
        {
            foreach (var index in gun.combinedFireWeapons)
                if (index >= 0 && index < gun.weapons.Length && gun.weapons[index]?.Pointer == weapon.Pointer) return true;
            return false;
        }
        return gun.selectedWeapon?.Pointer == weapon.Pointer;
    }

    internal void Tick(int simultaneousGroups, bool checkStop = true)
    {
        if (!Playing) return;
        float now = Time.time;
        if (checkStop && spec.NativeLoop && (!Selected() || weapon.loadedAmmoCount <= 0)) Stop();
        // PlayFireFX is inside Shoot, before Shoot finishes setting its cycled
        // firing flags. Check stop state in LateUpdate, not inside that event.
        // StopFire is the authoritative stop signal. ForceStopFiringSound only
        // invalidates the STOCK coroutine; transient firing flags are not a
        // reliable reason to cut our audio between native shot events.
        if (checkStop && float.IsPositiveInfinity(stopTime)
            && now - lastShot > AircraftAudioPolicy.InactivityTimeout(MathF.Max(period, nominalPeriod))) Stop();
        if (checkStop && spec.SoundFamily == "M45Loop" && Time.timeScale > .001f)
        {
            // Native M45 emits four FX callbacks in one tap; its firing flags
            // may outlive the trigger. HoldFire heartbeats extend ONE loop.
            // Without them, bound it to one75ms audible pulse, not350ms of
            // prerecorded extra shots. DSP ending also works between frames.
            float end=MathF.Max(lastShotUnscaled,controller.LastHeldUnscaled)
                +nominalPeriod/Time.timeScale;
            if (float.IsPositiveInfinity(stopTime) && Time.unscaledTime>=end-AircraftAudioPolicy.StopFade)
                stopTime=end-AircraftAudioPolicy.StopFade;
            float audibleEnd=float.IsPositiveInfinity(stopTime)?end:stopTime+AircraftAudioPolicy.StopFade;
            foreach(var voice in voices)
            {
                if(voice.NearPlayback.Phase==AircraftAudioPhase.Loop) voice.Near.SetScheduledEndTime(AudioSettings.dspTime+Math.Max(0,audibleEnd-Time.unscaledTime));
                if(voice.FarPlayback.Phase==AircraftAudioPhase.Loop) voice.Far.SetScheduledEndTime(AudioSettings.dspTime+Math.Max(0,audibleEnd-Time.unscaledTime));
            }
        }
        float fade = float.IsPositiveInfinity(stopTime) ? 1f
            : Math.Clamp(1f - (Time.unscaledTime - stopTime) / AircraftAudioPolicy.StopFade, 0f, 1f);
        if (Time.unscaledTime >= nextVolumeUpdate) UpdateVolumes();
        var (close,far)=DistanceBand();
        // Preserve each voice's headroom weight and exhaustion trim into its
        // tail; outgoing outer tails keep their original level. Headroom uses
        // the untrimmed weights so limiting cannot erase the quieter mix.
        float level = AircraftAudioPolicy.MixGain(spec, simultaneousGroups, AircraftAudio.VolumeScale);
        if (Volley)
        {
            float weight=0;bool firing=Firing;
            foreach(var v in voices)
                if((firing&&!v.Withheld)||(close?v.NearPlayback.Active:far&&v.FarPlayback.Active))weight+=v.MixWeight;
            level = AircraftAudioPolicy.LimitPeak(spec, level, MathF.Max(1, weight), close ? nearVolume : far ? farVolume : 0);
        }
        foreach (var voice in voices)
        {
            if (voice.Near == null || voice.Far == null) throw new InvalidOperationException("Aircraft audio source was destroyed");
            var pitch=Pitch(voice);
            bool pause = Time.timeScale <= 0.001f;
            bool oldBurst = voice.Burst != burst || (Volley && voice.Withheld);
            bool stopped = oldBurst || !float.IsPositiveInfinity(stopTime);
            float voiceFade = oldBurst ? 0 : fade;
            voice.NearPlayback.Tick(pitch.Near, close ? AircraftAudioPolicy.NearLevel(spec,nearVolume * level * voice.MixWeight * voice.ExhaustionTrim) : 0, stopped, voiceFade, pause);
            voice.FarPlayback.Tick(pitch.Far, far ? farVolume * level * voice.MixWeight * voice.ExhaustionTrim : 0, stopped, voiceFade, pause);
        }
    }
    internal void Stop()
    {
        if (!Playing || !float.IsPositiveInfinity(stopTime)) return;
        float now = Time.unscaledTime;
        // The 20 ms fade is inside the final period. Releasing just before
        // the next report must not extend playback past that boundary.
        stopTime = (Volley && !EventShots) || spec.SoundFamily == "M45Loop" ? minimumStop : now;
        // End only the repeating material on the audio clock, even on slow
        // frames. Finite shots, the native attack and the decay have no cutoff.
        if (EventShots || Time.timeScale <= .001f) return;
        double end = AudioSettings.dspTime + Math.Max(.001, (stopTime - now) + AircraftAudioPolicy.StopFade);
        foreach (var v in voices)
        {
            v.NearPlayback.EndLoop(end);
            v.FarPlayback.EndLoop(end);
        }
    }
    internal void Dispose()
    {
        foreach (var voice in voices) voice.Dispose(); voices.Clear();
        // Shared banks own these clips; destroying an actor only destroys its emitters.
        nearShots = farShots = null; nearResidual = farResidual = null;
    }
}

public sealed class AircraftAudioRunner : MonoBehaviour
{
    public AircraftAudioRunner(IntPtr pointer) : base(pointer) { }
    private void LateUpdate() => AircraftAudio.Tick();
    private void OnDestroy() => AircraftAudio.Shutdown();
}
