namespace ERRFO;

// Verified P51 and P51D20 prefab order: inner right/left, middle right/left,
// outer right/left. The HUD uses the sum; each barrel owns its rounds.
internal sealed class P51AmmoPools
{
    private readonly int[] capacities;
    internal readonly int[] Remaining;
    internal P51AmmoPools(int[]? capacities = null)
    { this.capacities = (capacities ?? AircraftVolleyPolicy.Mustang.Capacities).ToArray(); Remaining = new int[this.capacities.Length]; }
    private int[]? active;
    internal int Total { get { int total = 0; foreach (int rounds in Remaining) total += rounds; return total; } }
    // Remaining is also written by resupply. Compare membership, not just Consume calls.
    // Callers treat the returned indices as immutable; ordinary shots reuse the array.
    internal int[] Active
    {
        get
        {
            int count = 0; bool same = active != null;
            for (int i = 0; i < Remaining.Length; i++) if (Remaining[i] > 0)
            {
                if (active == null || count >= active.Length || active[count] != i) same = false;
                count++;
            }
            if (same && active!.Length == count) return active;
            var next = new int[count]; int index = 0;
            for (int i = 0; i < Remaining.Length; i++) if (Remaining[i] > 0) next[index++] = i;
            return active = next;
        }
    }
    internal void Refill()
    {
        Array.Copy(capacities, Remaining, capacities.Length);
    }
    internal void Consume(int barrel)
    {
        if (Remaining[barrel] <= 0) throw new InvalidOperationException("Aircraft fired an empty barrel");
        Remaining[barrel]--;
    }
}
