using HarmonyLib;
using Corvostudio.Weapons;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// Separate owner: changing targeted aircraft firing must not disable core data patches.
internal static partial class P51Volley
{
    internal const string Owner = Plugin.Id + ".p51volley";
    private static Harmony? harmony;
    private static readonly Dictionary<IntPtr, P51VolleyState> weapons = new();
    private static KeyValuePair<IntPtr,P51VolleyState>[]? tickSnapshot;
    private static readonly HashSet<IntPtr> failedGuns = new(),failedWeapons=new();
    private static readonly Dictionary<IntPtr,IntPtr> failedOwners=new();
    [ThreadStatic] private static P51VolleyState? dispatch;
    internal static P51VolleyState? CurrentDispatch => dispatch;
    internal static bool Ready => harmony != null;
    private static readonly System.Random phaseRandom = new();
    private static readonly Func<double> nextPhase=phaseRandom.NextDouble;
    private static readonly Dictionary<IntPtr,P51VolleyState[]> gunStates=new(),vehicleStates=new();
    private static void InvalidateSnapshots(){tickSnapshot=null;gunStates.Clear();vehicleStates.Clear();registrationRevision++;}

    internal static void Initialize()
    {
        CampaignAircraft.Initialize();
        harmony = new Harmony(Owner);
        try
        {
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.Awake)),
                postfix: new HarmonyMethod(typeof(P51Volley), nameof(RegisterGun)));
            foreach (var name in new[] { nameof(TurretGun.HoldFire), nameof(TurretGun.HoldFireCombined) })
                harmony.Patch(AccessTools.Method(typeof(TurretGun), name),
                    prefix: new HarmonyMethod(typeof(P51Volley), nameof(RegisterGun)) { priority = Priority.First });
            harmony.Patch(AccessTools.PropertyGetter(typeof(TurretWeapon), nameof(TurretWeapon.delayBetweenShots)),
                prefix: new HarmonyMethod(typeof(P51Volley), nameof(Delay)));
            harmony.Patch(AccessTools.Method(typeof(TurretWeapon), nameof(TurretWeapon.ApplyData)),
                postfix: new HarmonyMethod(typeof(P51Volley), nameof(ApplyData)));
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.Shoot)),
                prefix: new HarmonyMethod(typeof(P51Volley), nameof(Shoot)) { priority = Priority.First });
            harmony.Patch(AccessTools.Method(typeof(TurretGun), nameof(TurretGun.StopFire)),
                postfix: new HarmonyMethod(typeof(P51Volley), nameof(Stop)));
            harmony.Patch(AccessTools.Method(typeof(Vehicle), nameof(Vehicle.OnDestroy)),
                prefix: new HarmonyMethod(typeof(P51Volley), nameof(DestroyVehicle)));
            harmony.Patch(AccessTools.Method(typeof(Projectile), nameof(Projectile.Shoot)),
                prefix: new HarmonyMethod(typeof(P51Volley), nameof(ObserveProjectile)));
            P51Ammo.Patch(harmony);
        }
        catch { Shutdown(); throw; }
    }

    private static bool RefreshKnownGun(TurretGun gun,Vehicle vehicle)
    {
        var slots=gun.weapons;
        if(slots==null||slots.Length==0)return false;
        for(int i=0;i<slots.Length;i++)
        {
            var weapon=slots[i];
            if(weapon==null||failedWeapons.Contains(weapon.Pointer)||!weapons.TryGetValue(weapon.Pointer,out var known)
                ||known.Gun.Pointer!=gun.Pointer||known.Vehicle?.Pointer!=vehicle.Pointer
                ||weapon.data?.Pointer!=known.RegisteredData||weapon.firePosMulti?.Pointer!=known.Barrels.Pointer)return false;
            if(weapon.roundPerMinute!=known.Spec.Rpm)weapon.roundPerMinute=known.Spec.Rpm;
            AircraftMgDispersion.Apply(known);
        }
        return true;
    }
    private static void RegisterGun(TurretGun __instance)
    {
        if (dispatch != null || failedGuns.Contains(__instance.Pointer)) return;
        try
        {
            if (__instance.weapons == null) return;
            // Root/name may not be ready before Awake; postfix and fire entry retry.
            var vehicle = __instance.rootVehicle ?? __instance.GetRootVehicle();
            if (vehicle == null) return;
            if(RefreshRegistration(__instance,vehicle))
            {CannonWeaponExtension.RefreshPreparedSlots(__instance);return;}
            if(RefreshKnownGun(__instance,vehicle))
            {RememberRegistration(__instance,vehicle);CannonWeaponExtension.RefreshPreparedSlots(__instance);return;}
            CannonWeaponExtension.Prepare(__instance, vehicle);
            bool registered = false;
            string? profile=null,vehicleName=null;
            var slots=__instance.weapons;
            for(int slot=0;slot<slots.Length;slot++)
            {
                var weapon=slots[slot];
                if (weapon == null || weapon.data == null || weapon.firePosMulti == null || failedWeapons.Contains(weapon.Pointer)) continue;
                // All registered profiles share this fast path, including ground
                // fixtures. Identity changes still retry the full profile lookup.
                if (weapons.TryGetValue(weapon.Pointer, out var known)
                    && known.Gun.Pointer == __instance.Pointer && known.Vehicle?.Pointer == vehicle.Pointer
                    && known.RegisteredData == weapon.data.Pointer && known.Barrels.Pointer == weapon.firePosMulti.Pointer)
                {
                    if(weapon.roundPerMinute!=known.Spec.Rpm)weapon.roundPerMinute=known.Spec.Rpm;
                    AircraftMgDispersion.Apply(known);
                    continue;
                }
                string weaponName=weapon.data.name;int barrelCount=weapon.firePosMulti.Length;
                if (!AircraftVolleyPolicy.TryGet(profile??=CampaignAircraft.ProfileName(vehicle), weaponName, barrelCount, out var spec)
                    && !AircraftVolleyPolicy.TryGet(vehicleName??=vehicle.gameObject.name, weaponName, barrelCount, out spec)) continue;
                if (!weapons.ContainsKey(weapon.Pointer))
                {
                    if (spec == AircraftVolleyPolicy.GrantDriver && !IsDriverGun(vehicle,__instance)) continue;
                    var state = new P51VolleyState(__instance, weapon, vehicle, spec: spec);
                    var undo=WeaponTransaction.Capture(weapon,vehicle.GetInventory()?.inventory);
                    try{
                    AircraftCannonData.Bind(weapon);
                    weapons.Add(weapon.Pointer, state); InvalidateSnapshots();
                    registered = true;
                    if (spec.Integral) { P51Ammo.Prepare(weapon); P51Ammo.Fill(state, false); }
                    else if (RearSupplyItems.IsRear(spec.Ammo)) RearSupplyItems.Prepare(state);
                    else ScopedMagazineSupply.Prepare(state);
                    AircraftMuzzleVelocity.Bind(state);
                    AircraftRocketData.Bind(state);
                    MixedCannonBelt.Prepare(state);
                    HmgBelt.Prepare(state);
                    AircraftAmmoBelt.Prepare(state);
                    SupportBelt.Prepare(state);
                    if (SoundOverride.Enabled && spec.SoundFamily == "HeavySingle")
                    {
                        try { AircraftAudioAssets.Prepare(weapon, spec); }
                        catch(Exception soundError) { Plugin.Logger.LogWarning("Single-shot audio preparation deferred; firing/ammo settings retained: " + soundError.Message); }
                    }
                    if (!string.IsNullOrEmpty(weapon.fireFx_id))
                    {
                        try { weapon.LoadFireFx(state.Barrels[0]); }
                        catch (Exception error) { Plugin.Logger.LogWarning("P51 muzzle preload deferred to native first shot: " + error.Message); }
                    }
                    }catch(Exception error){
                        Compatibility.Cleanup("AircraftVolley.prepare",undo);
                        FailWeapon(state,error,false);continue;
                    }

                }
                weapon.roundPerMinute = weapons[weapon.Pointer].Spec.Rpm;
                AircraftMgDispersion.Apply(weapons[weapon.Pointer]);
            }
            if (registered) P51Ammo.CleanupInventory(vehicle);
            RememberRegistration(__instance,vehicle);
        }
        catch (Exception error) { Fail(__instance.Pointer, error); }
    }

    private static bool Delay(TurretWeapon __instance, ref float __result)
    {
        if (!weapons.ContainsKey(__instance.Pointer)) return true;
        __result = weapons[__instance.Pointer].Spec.Period; return false;
    }
    private static void ApplyData(TurretWeapon __instance)
    {
        registrationRevision++;
        if (!weapons.TryGetValue(__instance.Pointer, out var state)) return;
        state.InvalidateBindings();
        try
        {
            AircraftCannonData.Bind(__instance);
            __instance.roundPerMinute = state.Spec.Rpm;
            AircraftMgDispersion.Apply(state);
            if (state.Spec.Integral) { P51Ammo.Prepare(__instance); P51Ammo.Fill(state, false); }
            else if (RearSupplyItems.IsRear(state.Spec.Ammo)) RearSupplyItems.Prepare(state);
            else ScopedMagazineSupply.Prepare(state);
            AircraftMuzzleVelocity.Bind(state);
            AircraftRocketData.Bind(state);
            MixedCannonBelt.Prepare(state);
            HmgBelt.Prepare(state);
            AircraftAmmoBelt.Prepare(state);
            SupportBelt.Prepare(state);
            if (state.Vehicle != null) P51Ammo.CleanupInventory(state.Vehicle);
            if (SoundOverride.Enabled && state.Spec.SoundFamily == "HeavySingle")
            {
                try { AircraftAudioAssets.Prepare(__instance, state.Spec); }
                catch (Exception soundError) { Plugin.Logger.LogWarning("Single-shot audio rebinding deferred; firing/ammo retained: " + soundError.Message); }
            }
            if (!__instance.fireFx_loaded && !string.IsNullOrEmpty(__instance.fireFx_id))
                __instance.LoadFireFx(state.Barrels[0]);
        }
        catch (Exception error) { FailWeapon(state,error,true); }
    }

    private static bool AllowFallback(TurretGun gun,TurretWeapon weapon,Soldier? shooter,bool fake)
        => (registrations.TryGetValue(gun.Pointer,out var cached) && !cached.OnPlane)
            || AircraftGroundAttack.AllowStockShot(gun,weapon,shooter,fake);

    private static bool Shoot(TurretGun __instance, Soldier __0, int __1, bool __2, TurretWeapon __3)
    {
        var weapon = __3 ?? __instance.selectedWeapon;
        if (weapon == null || ReferenceEquals(dispatch?.Weapon,weapon))return true;
        var weaponId=weapon.Pointer;
        if(dispatch?.Weapon.Pointer==weaponId)return true;
        if(failedWeapons.Contains(weaponId))return AllowFallback(__instance,weapon,__0,__2);
        if (!weapons.TryGetValue(weapon.Pointer, out var state))
        {
            // Raw startup fixtures with no actor are deliberately not scene-scoped.
            if (__0 == null) return __instance.rootVehicle==null || AllowFallback(__instance,weapon,null,__2);
            RegisterGun(__instance);
            if (!weapons.TryGetValue(weapon.Pointer, out state)) return AllowFallback(__instance,weapon,__0,__2);
        }
        if (state.Gun.Pointer != __instance.Pointer) return AllowFallback(__instance,weapon,__0,__2);
        float now = Time.time;
        if(state.OnPlane && !__2 && !state.IsRocket &&
           !AircraftGroundAttack.AllowAirShot(state.Vehicle!.Pointer,__instance,weapon,__0,now))return false;
        // A new press cannot replace the owner/context of a wave still
        // completing after release. Service it first, without starting extras.
        if (state.ReleasePending)
        {
            if (state.PendingShooter?.Pointer != __0?.Pointer || state.PendingFake != __2)
                CancelStagger(state);
            else
            {
                ServiceStagger(state, now);
                if (state.ReleasePending) return false;
            }
        }
        // Native Shoot(barrelCount) enters a coroutine that dispatches all its
        // cycles. Replace it with exactly one round from each live wing rail,
        // then latch until the authoritative trigger release (StopFire).
        if (state.TriggerActive && (state.PendingShooter?.Pointer != __0?.Pointer || state.PendingFake != __2))
            CancelStagger(state);
        if (state.Spec.PairedPress && state.PressLatched) return false;
        state.TriggerActive = true;
        state.PendingShooter = __0; state.PendingFake = __2;
        if (state.Wing != null)
        {
            if (Time.timeScale <= .001f) return false;
            ServiceStagger(state, now);
            if (!weapons.ContainsKey(weapon.Pointer)) return false;
            if (!P51VolleyPolicy.Due(now, state.NextVolley)) return false;
            var available = state.Available(__2);
            if (available.Length == 0) return true;
            if (state.Wing.HasPending) return false;
            double cycleTime = double.IsNaN(state.NextVolley) || now - state.NextVolley > state.Spec.Period * 3
                ? now : state.NextVolley;
            state.NextVolley = state.Spec.Next(now, state.NextVolley);
            weapon.nextAvailableShot = (float)state.NextVolley;
            state.PendingShooter = __0; state.PendingFake = __2;
            // Only physical deadlines use these phases; audio is grouped later.
            state.Wing.Begin(cycleTime, 0,
                available, nextPhase);
            ServiceStagger(state, now);
            return false;
        }
        if (!P51VolleyPolicy.Due(now, state.NextVolley)) return false;
        int[] active = state.Available(__2);
        int count = active.Length;
        if (count == 0) return true; // Preserve the native empty-weapon/reload path.
        AircraftGroundAttack.RocketRun? run=null;
        if(state.IsRocket && !__2
           && !AircraftGroundAttack.Authorize(state,__0,active,out run))return false;
        int before=run==null?0:weapon.loadedAmmoCount;
        int cursor=state.NextBarrel;
        if (state.Spec.PairedPress) state.PressLatched = true;
        FireBatch(state, __0, __2, state.SelectBarrels(active), now, AudioSettings.dspTime + .02, true);
        if(run!=null)run.Dispatched(before,cursor);
        return false;
    }
    private static void FireBatch(P51VolleyState state, Soldier? __0, bool __2, int[] active, double now,
        double audioStart, bool advance, bool commitAudio = true)
    {

        var __instance = state.Gun; var weapon = state.Weapon;
        int count = active.Length;
        var previousDispatch = dispatch;
        var original = weapon.firePosMulti;
        var originalAudio = __instance.audioSource;
        var originalFx = weapon.fireFx_instance;
        bool originalFxLoaded = weapon.fireFx_loaded;
        try
        {
            if (!state.BindingsCurrent())
            {
                AircraftMuzzleVelocity.Bind(state);
                if(AircraftRocketPolicy.Dispersion(state.Spec.Weapon).HasValue)AircraftRocketData.Bind(state);
                MixedCannonBelt.Prepare(state);
                HmgBelt.Prepare(state);
                AircraftAmmoBelt.Prepare(state);
                SupportBelt.Prepare(state);
                state.RememberBindings();
            }
            dispatch = state;
            state.PrepareEffects();
            foreach (int barrel in active)
            {
                int before=__2 ? 0 : weapon.loadedAmmoCount;
                if (!__2 && before<=0) break;
                // Native Shoot(1) generates/charges exactly one projectile and
                // DOES NOT launch ShootCycled. A temporary instance-only array
                // selects its real barrel, avoiding the inlined 2200 rpm cap.
                weapon.firePosMulti = state.SingleBarrels[barrel];
                state.CurrentBarrel = barrel;
                weapon.tracerCount = state.Tracers[barrel];
                if (state.Effects != null)
                { weapon.fireFx_instance = state.Effects[barrel]; weapon.fireFx_loaded = true; }
                try
                {
                    if(state.RocketAudio!=null)__instance.audioSource = state.RocketAudio.Source(barrel, originalAudio) ?? originalAudio;
                    __instance.Shoot(__0, 1, __2, weapon);

                    if (!__2 && weapon.loadedAmmoCount == before-1)
                    {
                        if(state.Spec.Integral)state.Pools.Consume(barrel);
                        if(state.OnPlane && (state.IsRocket || AircraftPursuitPolicy.Single(state.Spec.Weapon)))
                            AircraftGroundAttack.AirRoundSpent(state,__0);
                    }
                    if (state.Spec.Integral && !__2) weapon.loadedAmmoCount = (short)state.Pools.Total;
                }
                finally { if(state.RocketAudio!=null)__instance.audioSource = originalAudio; state.Tracers[barrel] = weapon.tracerCount; }
            }
            // Commit remaining batched sounds after native projectile work.
            state.AudioStart = audioStart;
            if (commitAudio) AircraftAudio.CommitVolley(__instance.Pointer, weapon);
            else state.AudioPending = true;
            if (advance) state.NextVolley = state.Spec.Next(now, state.NextVolley);
            weapon.nextAvailableShot = (float)state.NextVolley;
            if (commitAudio && !__2 && weapon.loadedAmmoCount <= 0) AircraftAudio.StopWeapon(__instance.Pointer, weapon);
        }
        catch (Exception error)
        {
            // Never repeat an already partially dispatched volley on error.
            FailWeapon(state,error,true);
        }
        finally
        {
            if(state.RocketAudio!=null)__instance.audioSource = originalAudio;
            weapon.firePosMulti = original;
            weapon.tracerCount = state.Tracers[0];
            weapon.fireFx_instance = originalFx; weapon.fireFx_loaded = originalFxLoaded;
            state.CurrentBarrel = -1; dispatch = previousDispatch;
        }
    }

    internal static Il2CppReferenceArray<Transform> FirePositions(TurretWeapon weapon)
        => dispatch?.Weapon.Pointer == weapon.Pointer ? dispatch.Barrels : weapon.firePosMulti;
    internal static bool Active(TurretGun gun, TurretWeapon weapon)
        => weapons.TryGetValue(weapon.Pointer, out var state) && state.Gun.Pointer == gun.Pointer;
    internal static bool Dispatching(TurretWeapon weapon) => dispatch?.Weapon.Pointer == weapon.Pointer;
    internal static double AudioStart(TurretWeapon weapon)
        => Dispatching(weapon) ? dispatch!.AudioStart : AudioSettings.dspTime + 0.02;
    internal static IEnumerable<P51VolleyState> ForGun(TurretGun gun)
    {
        if(gunStates.TryGetValue(gun.Pointer,out var found))return found;
        int count=0;foreach(var state in weapons.Values)if(state.Gun.Pointer==gun.Pointer)count++;
        found=count==0?Array.Empty<P51VolleyState>():new P51VolleyState[count];
        int index=0;foreach(var state in weapons.Values)if(state.Gun.Pointer==gun.Pointer)found[index++]=state;
        gunStates[gun.Pointer]=found;
        return found;
    }
    internal static IEnumerable<P51VolleyState> ForVehicle(Vehicle vehicle)
    {
        if(vehicleStates.TryGetValue(vehicle.Pointer,out var found))return found;
        int count=0;foreach(var state in weapons.Values)if(state.Vehicle?.Pointer==vehicle.Pointer)count++;
        found=count==0?Array.Empty<P51VolleyState>():new P51VolleyState[count];
        int index=0;foreach(var state in weapons.Values)if(state.Vehicle?.Pointer==vehicle.Pointer)found[index++]=state;
        vehicleStates[vehicle.Pointer]=found;
        return found;
    }
    internal static P51VolleyState? ForWeapon(TurretWeapon weapon)
        => weapons.GetValueOrDefault(weapon.Pointer);
    internal static void PrepareGun(TurretGun gun) { registrations.Remove(gun.Pointer); RegisterGun(gun); }
    private static void ObserveProjectile(ref Vector3 __0, ref Vector3 __1, bool __5)
    {
        var state = dispatch;
        if (state == null || state.CurrentBarrel < 0) return;
        if (state.OnPlane && state.Vehicle != null)
            AircraftLaunchSafety.CorrectLaunch(state.Vehicle, ref __0, ref __1);

    }
    private static void Stop(TurretGun __instance)
    {
        foreach (var state in weapons.Values)
            if (state.Gun.Pointer == __instance.Pointer && dispatch?.Weapon.Pointer != state.Weapon.Pointer)
            {
                ReleaseStagger(state);
            }
    }
    private static void DestroyVehicle(Vehicle __instance)
    {
        foreach(var item in registrations.ToArray())
            if(item.Value.Vehicle==__instance.Pointer)registrations.Remove(item.Key);
        InvalidateSnapshots();
        foreach (var pair in weapons.ToArray())
            if (pair.Value.Vehicle?.Pointer == __instance.Pointer) Remove(pair.Key);
        CannonWeaponExtension.RestoreVehicle(__instance);
        CampaignAircraft.Restore(__instance);
        foreach(var key in failedOwners.Where(p=>p.Value==__instance.Pointer).Select(p=>p.Key).ToArray()){failedOwners.Remove(key);failedWeapons.Remove(key);}
        foreach(var gun in __instance.GetComponentsInChildren<TurretGun>(true))
        {
            failedGuns.Remove(gun.Pointer);
            var slots=gun.weapons;if(slots==null)continue;
            for(int i=0;i<slots.Length;i++)if(slots[i] is {} weapon)failedWeapons.Remove(weapon.Pointer);
        }
    }
    internal static void Tick()
    {
        if (Time.timeScale <= .001f) return;
        foreach (var pair in tickSnapshot ??= weapons.ToArray())
        {
            var state = pair.Value;
            if (state.Gun == null || state.Vehicle == null) { Remove(pair.Key); continue; }
            if (!state.TriggerActive && !state.ReleasePending) continue;
            try
            {
                if (!state.Gun.isActiveAndEnabled || state.Vehicle.vehicleDisabled
                    || (state.PendingShooter != null && !state.PendingShooter.NotDeadAndSurrendered()))
                    CancelStagger(state);
                else
                {
                    if (!Selected(state) && state.TriggerActive) ReleaseStagger(state);
                    ServiceCadence(state, Time.time);
                }
            }
            catch (Exception error) { FailWeapon(state,error,true); }
        }
    }
    private static bool Selected(P51VolleyState state)
    {
        if (!state.Gun.combinedFireActive) return state.Gun.selectedWeapon?.Pointer == state.Weapon.Pointer;
        var selected = state.Gun.combinedFireWeapons; var guns = state.Gun.weapons;
        if (selected == null || guns == null) return false;
        foreach (int i in selected)
            if (i >= 0 && i < guns.Length && guns[i]?.Pointer == state.Weapon.Pointer) return true;
        return false;
    }
    internal static void CancelStagger(P51VolleyState state)
    {
        FlushStaggerAudio(state);
        state.TriggerActive = false;
        state.ReleasePending = false;
        state.PressLatched = false;
        state.Wing?.Cancel(); state.PendingShooter = null; state.NextVolley = double.NaN;
        AircraftAudio.StopWeapon(state.Gun.Pointer, state.Weapon);
    }
    internal static void ReleaseStagger(P51VolleyState state)
    {
        if (!WingStagger.CompleteOnRelease(state.Spec)) { CancelStagger(state); return; }
        state.TriggerActive = false; state.PressLatched = false;
        // Leave original deadlines, shooter and live/fake context intact.
        // Tick drains only the current wave, even after selection changes.
        state.ReleasePending = state.Wing?.HasPending == true;
        if (!state.ReleasePending) FinishRelease(state);
    }
    private static void FinishRelease(P51VolleyState state)
    {
        state.TriggerActive = false; state.ReleasePending = false; state.PressLatched = false;
        state.Wing?.Cancel(); state.PendingShooter = null;
        // Preserve the cycle's cooldown: rapid taps cannot raise its RPM.
        AircraftAudio.StopWeapon(state.Gun.Pointer, state.Weapon);
    }
    internal static void ServiceCadence(P51VolleyState state, double now)
    {
        if(state.OnPlane && !state.PendingFake && !state.IsRocket &&
           !AircraftGroundAttack.AllowAirShot(state.Vehicle!.Pointer,state.Gun,state.Weapon,state.PendingShooter,now))
        {
            CancelStagger(state);
            return;
        }

        ServiceStagger(state, now);
        if (!state.TriggerActive || state.Spec.PairedPress || double.IsNaN(state.NextVolley)) return;
        // Up to four overdue cycles per frame; a loading pause never creates
        // an unbounded burst. This is necessary above1200rpm at20FPS.
        if (now - state.NextVolley > state.Spec.Period * 4) state.NextVolley = now;
        for (int cycle = 0; cycle < 4 && P51VolleyPolicy.Due(now, state.NextVolley); cycle++)
        {
            if (state.Wing?.HasPending == true) break;
            // The previous iteration may already have consumed the one
            // permitted heavy round, even if several periods are overdue.
            if(cycle>0 && state.OnPlane && !state.PendingFake && AircraftPursuitPolicy.Single(state.Spec.Weapon) &&
               !AircraftGroundAttack.AllowAirShot(state.Vehicle!.Pointer,state.Gun,state.Weapon,state.PendingShooter,now))break;
            int[] active = state.Available(state.PendingFake);
            if (active.Length == 0) { state.TriggerActive = false; AircraftAudio.StopWeapon(state.Gun.Pointer, state.Weapon); break; }
            double due = state.NextVolley;
            if (state.Wing != null)
            {
                state.NextVolley = state.Spec.Next(now, state.NextVolley);
                state.Wing.Begin(due, 0, active, nextPhase);
                ServiceStagger(state, now);
            }
            else FireBatch(state, state.PendingShooter, state.PendingFake, state.SelectBarrels(active), due, AudioSettings.dspTime + .02, true);
            if (!weapons.ContainsKey(state.Weapon.Pointer)) break;
        }
    }
    internal static void ServiceStagger(P51VolleyState state, double now)
    {

        var wing = state.Wing;
        if (wing == null) return;
        while (wing.TakeDue(now, out int pair))
        {
            var scheduled = wing.Pairs[pair];
            // Only share the count within this selection, never across native calls.
            bool allAvailable=true;
            bool supplied=state.PendingFake || state.Spec.Integral || state.Weapon.loadedAmmoCount>0;
            int mask=0;
            foreach(int b in scheduled)
            {
                if(wing.Active[b] && supplied && (state.PendingFake || !state.Spec.Integral || state.Pools.Remaining[b]>0))mask|=1<<b;
                else allAvailable=false;
            }
            int[] active = allAvailable ? scheduled : state.BarrelIndices.Mask(mask);
            if (active.Length == 0) continue;
            // The first emitted round drives the shared machine-gun loop.
            // Other audio groups still commit at the end of the wave.
            FireBatch(state, state.PendingShooter, state.PendingFake, active, now, 0, false, false);
            if (!weapons.ContainsKey(state.Weapon.Pointer)) { wing.Cancel(); break; }
        }
        if (!wing.HasPending)
        {
            FlushStaggerAudio(state);
            if (state.ReleasePending) FinishRelease(state);
        }
    }
    private static void FlushStaggerAudio(P51VolleyState state)
    {
        if (!state.AudioPending) return;
        state.AudioPending = false; state.AudioStart = AudioSettings.dspTime + .02;
        var previous = dispatch; dispatch = state;
        try
        {
            AircraftAudio.CommitVolley(state.Gun.Pointer, state.Weapon);
            if (!state.PendingFake && state.Weapon.loadedAmmoCount <= 0)
                AircraftAudio.StopWeapon(state.Gun.Pointer, state.Weapon);
        }
        finally { dispatch = previous; }
    }
    private static void FailWeapon(P51VolleyState state,Exception error,bool live)
    {
        failedWeapons.Add(state.Weapon.Pointer);failedOwners[state.Weapon.Pointer]=state.Vehicle?.Pointer??IntPtr.Zero;
        bool restored=!live||Compatibility.Ledger.Attempt("AircraftSupply",state.Spec.Weapon,()=>NativeAircraftSupply.Restore(state),null,false);
        Remove(state.Weapon.Pointer);
        AircraftAudio.DisableWeapon(state.Gun.Pointer,state.Weapon.Pointer);
        Compatibility.Report("AircraftVolley",(state.Vehicle?.name_id??"fixture")+"/"+state.Spec.Weapon,!restored?"ERROR_ROLLBACK_INCOMPLETE":live?"ERROR_FALLBACK":"ERROR_ROLLED_BACK",CompatibilityLedger.Describe(error)+"; only this weapon disabled; ammunition migration="+restored);
    }
    private static void Fail(IntPtr gun, Exception error)
    {
        foreach (var pair in weapons.ToArray()) if (pair.Value.Gun.Pointer == gun) FailWeapon(pair.Value,error,true);
        CannonWeaponExtension.RestorePointer(gun);
        AircraftAudio.ResetGun(gun);
        if (failedGuns.Add(gun)) Compatibility.Error("AircraftVolley","gun-structure",error);
    }
    private static void Remove(IntPtr weapon)
    {
        if (!weapons.Remove(weapon, out var state)) return;
        InvalidateSnapshots();
        state.Wing?.Cancel(); state.PendingShooter = null;
        Compatibility.Cleanup("AircraftVolley.effects",state.DisposeEffects);
        Compatibility.Cleanup("AircraftVolley.supply",()=>RearSupplyItems.Remove(state.Weapon));
        if (state.Weapon != null) state.Weapon.roundPerMinute = state.OriginalRpm;
    }
    internal static void Shutdown()
    {
        foreach (var key in weapons.Keys.ToArray()) Remove(key);
        CannonWeaponExtension.Clear();
        CampaignAircraft.Clear();
        RearSupplyItems.Clear();
        registrations.Clear();InvalidateSnapshots();
        failedGuns.Clear();failedWeapons.Clear();failedOwners.Clear(); harmony?.UnpatchSelf(); harmony = null;
    }
    
    
}

internal sealed class P51VolleyState
{
    internal readonly TurretGun Gun;
    internal readonly TurretWeapon Weapon;
    internal readonly Vehicle? Vehicle;
    internal readonly Il2CppReferenceArray<Transform> Barrels;
    internal readonly Il2CppReferenceArray<Transform>[] SingleBarrels;
    internal readonly int OriginalRpm;
    internal readonly Action RestoreNativeFields;
    internal readonly string NativeAmmo;
    internal readonly short NativeMax;
    internal readonly TurretWeaponBullet[] NativeAmmos;
    internal readonly bool OnPlane;
    // Resolved from the live payload, since HVAR and M8 can share a rack.
    internal float? RocketSpread;
    // NS-37 and BK 3,7 also alternate barrels. Never apply rocket rules to cannons.
    internal bool IsRocket=>OnPlane && Spec.AlternatingSingle && AircraftRocketPolicy.Launcher(Spec.Weapon);
    internal readonly IntPtr RegisteredData;
    private IntPtr boundData,boundAmmo,boundBullet;
    private static bool BindingResourcesReady => AircraftMuzzleVelocity.Ready&&MixedCannonBelt.Ready
        &&HmgBelt.Ready&&AircraftAmmoBelt.Ready&&SupportBelt.Ready;
    internal void InvalidateBindings() => boundData = boundAmmo = boundBullet = IntPtr.Zero;
    internal bool BindingsCurrent()
    {
        if (boundBullet == IntPtr.Zero || !BindingResourcesReady) return false;
        var ammo = Weapon.ammos;
        return Weapon.data?.Pointer == boundData && ammo?.Pointer == boundAmmo && ammo.Length == 1
            && ammo[0].usedBulletData_cache?.Pointer == boundBullet;
    }
    internal void RememberBindings()
    {
        if (!BindingResourcesReady) return;
        var ammo = Weapon.ammos;
        if (ammo == null || ammo.Length != 1) return;
        var bullet=ammo[0].usedBulletData_cache;
        // Only cache a fully prepared feed. A data/reload replacement invalidates
        // the identity check; ApplyData explicitly invalidates it as well.
        if(bullet==null||!(AircraftAmmoBelt.Owns(bullet)||MixedCannonBelt.Owns(bullet)
            ||HmgBelt.Owns(bullet)||SupportBelt.Owns(bullet)))return;
        boundData = Weapon.data.Pointer; boundAmmo = ammo.Pointer; boundBullet = bullet.Pointer;
    }
    internal readonly AircraftVolleySpec Spec;
    internal readonly short[] Tracers;
    internal readonly VolleyIndices BarrelIndices;
    internal int[] Available(bool fake)=>Spec.Integral&&!fake?Pools.Active:
        BarrelIndices.Prefix(fake?Spec.Barrels:Math.Clamp((int)Weapon.loadedAmmoCount,0,Spec.Barrels));
    internal readonly P51AmmoPools Pools;
    internal MixedCannonFeed? CannonFeed;
    internal AircraftAmmoFeed? AmmoFeed;
    internal HmgFeed? HmgFeed;
    internal ParticleSystem[]? Effects;
    internal readonly AircraftRocketAudio? RocketAudio;
    internal bool AmmoInitialized;
    internal bool MagazineConverted;
    internal readonly WingStagger? Wing;
    internal Soldier? PendingShooter;
    internal bool PendingFake,AudioPending;
    internal bool PressLatched;
    internal bool TriggerActive;
    internal bool ReleasePending;
    internal int CurrentBarrel = -1;
    internal int NextBarrel;
    // Double deadlines avoid accumulated float drift at the1200rpm/20FPS boundary.
    internal double NextVolley = double.NaN;
    internal double AudioStart;
    internal P51VolleyState(TurretGun gun, TurretWeapon weapon, Vehicle? vehicle, AircraftVolleySpec? spec = null)
    {
        Gun = gun; Weapon = weapon; Vehicle = vehicle;
        OnPlane = vehicle?.TryCast<VehiclePlane>() != null;
        if (OnPlane) AircraftMgGroundImpact.Warm();
        RegisteredData = weapon.data?.Pointer ?? IntPtr.Zero;
        RestoreNativeFields=WeaponTransaction.Capture(weapon,null);
        var nativeSlots=weapon.ammos;
        if(nativeSlots==null||nativeSlots.Length==0)nativeSlots=weapon.data?.ammos;
        NativeAmmos=WeaponTransaction.Copy(nativeSlots)?.ToArray()??Array.Empty<TurretWeaponBullet>();
        NativeAmmo=NativeAmmos.FirstOrDefault()?.bullet_id??"";NativeMax=weapon.maxAmmoCount;
        Spec = AircraftRocketPolicy.WithNativeSupply(spec ?? AircraftVolleyPolicy.Mustang, NativeAmmo);
        BarrelIndices=new VolleyIndices(Spec.Barrels);
        Tracers = new short[Spec.Barrels]; Pools = new P51AmmoPools(Spec.Capacities);
        OriginalRpm = weapon.roundPerMinute > 0 ? weapon.roundPerMinute : (weapon.data?.roundPerMinute??1);
        Barrels = weapon.firePosMulti;
        if (SoundOverride.Enabled && vehicle != null && (AircraftRocketPolicy.SpatialAudio(vehicle.name_id ?? "", Spec.Weapon)
            || AircraftRocketPolicy.SpatialAudio(vehicle.gameObject.name, Spec.Weapon)))
            RocketAudio = new AircraftRocketAudio(weapon, Barrels);
        if (Barrels.Length != Spec.Barrels) throw new InvalidOperationException("Aircraft barrel count differs from policy");
        if (Spec.AlternatingSingle)
            NextBarrel = Enumerable.Range(0, Spec.Barrels).OrderBy(i => vehicle != null
                ? vehicle.transform.InverseTransformPoint(Barrels[i].position).x : Barrels[i].position.x).First();
        if (WingStagger.Applies(Spec))
        {
            var gap = WingStagger.Interval(Spec);
            Wing = new WingStagger(Barrels.Select(b => vehicle != null
                ? vehicle.transform.InverseTransformPoint(b.position).x : b.position.x).ToArray(), gap.Min, gap.Max, Spec == AircraftVolleyPolicy.MaximQuad);
        }
        SingleBarrels = new Il2CppReferenceArray<Transform>[Spec.Barrels];
        for (int i = 0; i < Spec.Barrels; i++)
        {
            if (Barrels[i] == null) throw new InvalidOperationException("Aircraft missing barrel transform");
            SingleBarrels[i] = new Il2CppReferenceArray<Transform>(new[] { Barrels[i] });
            Tracers[i] = weapon.tracerCount;
        }
    }
    internal int[] SelectBarrels(int[] available)
    {
        if (!Spec.AlternatingSingle || available.Length == 0) return available;
        int barrel=AirDivePolicy.Peek(Spec.Barrels,available,NextBarrel);
        if(barrel<0)return Array.Empty<int>();
        NextBarrel=(barrel+1)%Spec.Barrels;
        return BarrelIndices.Single(barrel);
    }
    internal void PrepareEffects()
    {
        if (Effects != null || Weapon.fireFx_instance == null) return;
        var source = Weapon.fireFx_instance;
        var copies = new ParticleSystem[Spec.Barrels];
        try
        {
            source.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            for (int i = 0; i < Spec.Barrels; i++)
            {
                copies[i] = UnityEngine.Object.Instantiate(source, Barrels[i]);
                copies[i].gameObject.name = "ER2_Aircraft_Muzzle_" + i;
                copies[i].transform.localPosition = Vector3.zero;
                copies[i].transform.localRotation = Quaternion.identity;
                copies[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            Effects = copies;
        }
        catch
        {
            foreach (var copy in copies) if (copy != null) UnityEngine.Object.Destroy(copy.gameObject);
            throw;
        }
    }
    internal void DisposeEffects()
    {
        RocketAudio?.Dispose();
        if (Effects == null) return;
        foreach (var effect in Effects) if (effect != null) UnityEngine.Object.Destroy(effect.gameObject);
        Effects = null;
    }
}

public sealed class P51VolleyRunner : MonoBehaviour
{
    public P51VolleyRunner(IntPtr pointer) : base(pointer) { }
    private void LateUpdate() => P51Volley.Tick();
    private void OnDestroy() => P51Volley.Shutdown();
}

