namespace ERRFO;

internal static class RearDeckCrew
{
    internal static SquadData NativeSquad(SpawnManager spawner,Vehicle vehicle,SquadData source)
    {
        // GetSquadData reads seats.Length for a supplied vehicle, bypassing the
        // mandatory-size hook. Re-query the archive before cloning equipment or
        // reordering roles, with the optional external station excluded.
        var rear=RearDeckGun.For(vehicle);
        if(rear?.ExternalEnabled!=true||spawner.UsesCustomSquad()
            ||vehicle.seats.Length!=rear.ExternalIndex+1||source.loadouts?.Length!=vehicle.seats.Length)return source;
        var crew=ItemsDatabase.GetSquadLoadouts(spawner.squad_id,rear.ExternalIndex);
        // Native expansion repeats the final archived role. Only replace that
        // exact expansion; preserve custom templates and other mods' equipment.
        var ids=crew?.loadouts;var original=source.loadouts;
        if(ids==null||ids.Length!=rear.ExternalIndex||original[rear.ExternalIndex]!=ids[ids.Length-1])return source;
        for(int i=0;i<ids.Length;i++)if(original[i]!=ids[i])return source;
        return crew!;
    }
}
