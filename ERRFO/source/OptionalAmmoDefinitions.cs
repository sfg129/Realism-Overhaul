namespace ERRFO;

internal static class OptionalAmmoDefinitions
{
    internal static bool TryGet(string id, string feature, out BulletData data)
    {
        var definitions = MappedResources.bullets;
        if (definitions == null) throw new InvalidOperationException("Ammunition database is not initialized");
        if (definitions.TryGetValue(id, out var found) && found != null) { data = found; return AmmoIdentity.Accept(id,feature,data); }
        data = null!;
        Warn(id, feature, "definition is absent in this game build");
        return false;
    }
    internal static bool TryAp(string id, string feature, out BulletData data)
    {
        if (!TryGet(id, feature, out data)) return false;
        if (data.shellType == ShellType.AP) return true;
        Warn(id, feature, "expected AP, found " + data.shellType + "; original data retained");
        data = null!;
        return false;
    }
    private static void Warn(string id, string feature, string reason)
    {
        Compatibility.Report(feature,id,reason.StartsWith("expected ",StringComparison.Ordinal)?"CHANGED_BLOCKED":"MISSING",reason+"; action=skip-dependent-entry");
    }
    
}
