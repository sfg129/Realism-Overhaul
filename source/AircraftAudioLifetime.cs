using UnityEngine;

namespace ERRFO;

// CoreCLR cache references are not Unity/IL2CPP asset roots. A scene's
// UnloadUnusedAssets can otherwise delete unassigned shot variants/tails.
internal static class AircraftAudioLifetime
{
    private static readonly Dictionary<IntPtr, (AudioClip Clip, bool Kept)> sources = new();
    internal static void ProtectOwned(AudioClip clip)
    {
        if (clip == null) throw new InvalidOperationException("Cannot retain a missing audio clip");
        clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
    }
    internal static void RetainSource(AudioClip clip)
    {
        if (clip == null) throw new InvalidOperationException("Cannot retain a missing audio source asset");
        SoundOverride.Remember(clip);
        if (!sources.ContainsKey(clip.Pointer))
            sources.Add(clip.Pointer, (clip, (clip.hideFlags & HideFlags.DontUnloadUnusedAsset) != 0));
        ProtectOwned(clip);
    }
    internal static void Clear()
    {
        foreach (var item in sources.Values)
            if (item.Clip != null && !item.Kept)
                item.Clip.hideFlags &= ~HideFlags.DontUnloadUnusedAsset;
        sources.Clear();
    }
}
