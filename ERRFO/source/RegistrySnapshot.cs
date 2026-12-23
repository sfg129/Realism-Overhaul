namespace ERRFO;

// Updates iterate an immutable snapshot. Re-entrant registration/destruction
// only invalidates the next snapshot; it cannot mutate the active iteration.
internal sealed class RegistrySnapshot<TKey,TValue> where TKey:notnull
{
    private KeyValuePair<TKey,TValue>[] values=Array.Empty<KeyValuePair<TKey,TValue>>();
    private bool dirty=true;
    internal void Invalidate()=>dirty=true;
    internal KeyValuePair<TKey,TValue>[] Get(Dictionary<TKey,TValue> source)
    {
        if(dirty){values=source.ToArray();dirty=false;}
        return values;
    }
    internal void Clear(){values=Array.Empty<KeyValuePair<TKey,TValue>>();dirty=true;}
}
