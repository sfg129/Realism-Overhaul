namespace ERRFO;

internal static class LoadoutAmmoOrder
{
    // Spawn consumes the first compatible magazine. Keep that selection while
    // grouping identical inventory entries, without changing their quantities.
    internal static void GroupAfterWeapon(List<string> items, string weapon, IEnumerable<string> magazineIds, string? first = null)
    {
        var ids = magazineIds.ToHashSet(StringComparer.Ordinal);
        var magazines = items.Where(ids.Contains).ToList();
        if (magazines.Count == 0 || !items.Contains(weapon)) return;
        first ??= magazines[0];
        var order = new[] { first }.Concat(magazines).Distinct(StringComparer.Ordinal);
        var grouped = order.SelectMany(id => magazines.Where(x => x == id)).ToArray();
        items.RemoveAll(ids.Contains);
        items.InsertRange(items.IndexOf(weapon) + 1, grouped);
    }
}
