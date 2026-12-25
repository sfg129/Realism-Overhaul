using UnityEngine;

namespace ERRFO;

// Source assets own their original recordings; this cache owns only derived
// residuals/shot clips. Groups borrow them, never destroy a shared bank.
internal sealed class AircraftAudioBank
{
    private readonly record struct Key(IntPtr Near, IntPtr Far, IntPtr NearTail, IntPtr FarTail,
        bool Shots, string Family, AircraftTailWindow NearWindow, AircraftTailWindow FarWindow, bool CannonMono);
    private static readonly Dictionary<Key, AircraftAudioBank> cache = new();
    private readonly AudioClip nearOriginal,farOriginal,nearTailOriginal,farTailOriginal;
    internal AudioClip NearTail = null!,FarTail = null!;
    internal AudioClip[]? NearShots,FarShots;
    private bool disposed;
    private readonly bool borrowedSingle;
    private AircraftAudioBank(AircraftAudioSpec spec, AudioClip near, AudioClip far, AudioClip nearTail, AudioClip farTail, bool cannonMono, bool type98 = false)
    {
        nearOriginal = near; farOriginal = far;
        nearTailOriginal = nearTail; farTailOriginal = farTail;
        borrowedSingle = spec.SoundFamily == "NS37Alternate";
        if (borrowedSingle)
        {
            // Full clean single-shot assets, emitted once per real dispatch.
            // Neither clip is cut, rate-shifted, looped or owned by this bank.
            AircraftAudioLifetime.RetainSource(near); AircraftAudioLifetime.RetainSource(far);
            NearShots = Enumerable.Repeat(near, AircraftCannonLoopPolicy.Rounds).ToArray();
            FarShots = Enumerable.Repeat(far, AircraftCannonLoopPolicy.Rounds).ToArray();
            return;
        }
        try
        {
            foreach (var source in new[] { near, far, nearTailOriginal, farTailOriginal })
                AircraftAudioLifetime.RetainSource(source);
            var windows = Windows(spec, type98);
            NearTail = AircraftThirtyTone.Tail(AircraftAudioTail.Create(nearTailOriginal, windows.Near, cannonMono), spec);
            FarTail = AircraftAudioTail.Create(farTailOriginal, windows.Far, cannonMono);
            if (AircraftAudioPolicy.EventShots(spec))
            {
                NearShots = spec.SoundFamily == CrusaderCannonSoundPolicy.Family ? CrusaderCannonSound.Create(near, NearTail)
                    : spec.SoundFamily == "AAFirstShot" ? AircraftAAShot.Create(near, spec.NearRounds, spec.Rpm) : AircraftCannonLoop.CreateShots(near, false, cannonMono, type98);
                FarShots = spec.SoundFamily == "AAFirstShot" ? AircraftAAShot.Create(far, spec.FarRounds, spec.Rpm) : AircraftCannonLoop.CreateShots(far, true, cannonMono, type98);
            }
            foreach (var clip in new[] { NearTail, FarTail }.Concat(NearShots ?? Array.Empty<AudioClip>()).Concat(FarShots ?? Array.Empty<AudioClip>()))
                AircraftAudioLifetime.ProtectOwned(clip);
        }
        catch { Dispose(); throw; }
    }
    private bool Valid => !disposed && nearOriginal != null && farOriginal != null && (borrowedSingle || (nearTailOriginal != null
        && farTailOriginal != null && NearTail != null && FarTail != null))
        && (NearShots == null || NearShots.All(c => c != null)) && (FarShots == null || FarShots.All(c => c != null));
    internal static AircraftAudioBank Get(TurretWeapon weapon, AircraftAudioSpec spec, AudioClip near, AudioClip far, bool cannonMono = true)
    {
        // Only substitute the derived clips. Keep the weapon and the original
        // family (including the Hispano gain and Crusader release policy).
        if (AircraftAudioPolicy.Type98Cannon(spec))
        {
            try
            {
                const string prefab = "assets/er2 assets/prefabs/vehicles/artillery/type98_aa.prefab";
                AudioClip Load(string clip) => AircraftAudioAssets.FindLoaded(clip, prefab);
                var tails = AircraftAudioPolicy.Tails(spec);
                return GetCore(spec, Load("Type96AA_Fire_Loop"), Load("Dist_Type96AA_300RPM_Loop"),
                    Load(tails.Near.Clip), Load(tails.Far.Clip), cannonMono, true);
            }
            catch (Exception e)
            {
                Compatibility.Report("Type 98 cannon audio",spec.Weapon,"FALLBACK",e.Message);
            }
        }
        if(spec.SoundFamily==GroundCombinedPolicy.RawSound)
        {
            var native=SoundOverride.Native(weapon);
            return GetCore(spec,near,far,native.End!,native.FarEnd!,cannonMono);
        }
        return GetCore(spec, near, far, weapon.fireSound_tail, weapon.fireSound_distance_tail, cannonMono);
    }
    private static (AircraftTailWindow Near, AircraftTailWindow Far) Windows(AircraftAudioSpec spec, bool type98) =>
        !type98 && AircraftAudioPolicy.Type98Cannon(spec)
            ? (AircraftAudioPolicy.CannonNearTail, AircraftAudioPolicy.CannonFarTail)
            : AircraftAudioPolicy.Tails(spec);

    private static AircraftAudioBank GetCore(AircraftAudioSpec spec, AudioClip near, AudioClip far, AudioClip nearTail, AudioClip farTail, bool cannonMono, bool type98 = false)
    {
        var windows = Windows(spec, type98);
        // Keep unrelated machine-gun banks shared. Cannon mono/stereo banks
        // must remain separate, including during campaign preloading.
        cannonMono = spec.SoundFamily != CrusaderCannonSoundPolicy.Family
            && (cannonMono || (!type98 && near.name != "FLAK38_Fire_Loop" && nearTail?.name != "FLAK38_Fire_End"));
        var key = new Key(near.Pointer, far.Pointer, nearTail?.Pointer ?? IntPtr.Zero,
            farTail?.Pointer ?? IntPtr.Zero, AircraftAudioPolicy.EventShots(spec), spec.SoundFamily is "AAFirstShot" or "NS37Alternate" or CrusaderCannonSoundPolicy.Family ? spec.SoundFamily : "", windows.Near, windows.Far, cannonMono);
        if (cache.TryGetValue(key, out var bank))
        {
            if (bank.Valid) return bank;
            bank.Dispose(); cache.Remove(key);
        }
        Compatibility.Report("AudioInput",spec.Weapon+"/"+spec.SoundFamily,"OBSERVED",$"near={near?.name}/{near?.samples}frames/{near?.frequency}Hz/{near?.channels}ch;far={far?.name}/{far?.samples}frames/{far?.frequency}Hz/{far?.channels}ch;nearTail={nearTail?.name};farTail={farTail?.name}");
        bank = new(spec, near!, far!, nearTail!, farTail!, cannonMono, type98); cache.Add(key, bank);
        return bank;
    }
    private void Dispose()
    {
        if (disposed) return; disposed = true;
        if (borrowedSingle) return;
        if (NearTail != null && !AircraftAudioTail.IsShared(NearTail)) UnityEngine.Object.Destroy(NearTail);
        if (FarTail != null && !AircraftAudioTail.IsShared(FarTail)) UnityEngine.Object.Destroy(FarTail);
        foreach (var clip in (NearShots ?? Array.Empty<AudioClip>()).Concat(FarShots ?? Array.Empty<AudioClip>()))
            if (clip != null) UnityEngine.Object.Destroy(clip);
    }
    internal static void Clear()
    { foreach (var bank in cache.Values) bank.Dispose(); cache.Clear(); AircraftAudioTail.Clear(); }
}
