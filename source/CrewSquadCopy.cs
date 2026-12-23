using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class CrewSquadCopy
{
    internal static SquadData Create(SquadData source,string[] ids)
    {
        if(source==null || ids==null || ids.Length==0 || ids.Any(string.IsNullOrEmpty))
            throw new InvalidDataException("Cannot copy crew with missing loadout IDs");
        var loadouts=new Il2CppStringArray(ids);
        // Native ctor expects a localization key, not the already localized name.
        // A null key skips BOTH localization and loadout initialization. Use that
        // branch deliberately, then assign every field, so repeated copies do not
        // translate names again or silently lose the crew array.
        var copy=new SquadData(null!,loadouts) {
            squadName=source.squadName,
            squadCode_id=source.squadCode_id,
            loadouts=loadouts
        };
        var actual=copy.loadouts;
        if(actual==null || actual.Length!=ids.Length || !actual.SequenceEqual(ids))
            throw new InvalidDataException("Copied crew loadouts failed readback validation");
        return copy;
    }
}
