namespace ERRFO;

internal static class GroundLookupPolicy
{
    // No corrective action is needed for the same non-managed chassis. A
    // registry replacement or different owner must take the original lookup.
    // Managed chassis ALWAYS re-read native validity/seed before changing a wheel.
    internal static bool SkipUnmanagedWheel(long before,long now,IntPtr owner,IntPtr current,bool managed)
        =>before==now&&owner==current&&!managed;
}

