namespace ERRFO;

// Native AA callbacks do not carry a volley ID. A repeated muzzle starts a
// new cycle; distinct muzzles inside that cycle never add playback layers.
internal sealed class FirstMuzzleAudioGate
{
    private readonly HashSet<IntPtr> seen = new();
    private float started = float.NegativeInfinity;
    internal bool Accept(IntPtr muzzle, float now, float period)
    {
        if (seen.Count == 0 || seen.Contains(muzzle) || now - started >= period * .95f)
        { seen.Clear(); seen.Add(muzzle); started = now; return true; }
        seen.Add(muzzle); return false;
    }
}
