namespace ERRFO;

// Optional, read-only hint API. Consumers need no compile-time ERRFO dependency.
// Spawn-time loadouts remain authoritative; these are a small superset of items
// our crew rules can add before those loadout copies actually exist.
public static class CampaignEquipmentPreload
{
    public static string[] AddedMagazineIds(string faction,int year,bool vehicleCrew)
    {
        var items=new HashSet<string>(StringComparer.Ordinal);
        if(year>=1940&&InfantryAmmoPolicy.Country(faction)==InfantryAmmoPolicy.Nation.Soviet)
        {items.Add("ppsh41_mag71");items.Add("ppsh41_mag30");}
        if(!vehicleCrew)return items.ToArray();
        if(UsCrewPolicy.American(faction))items.UnionWith(new[]{"carbine_mag10","thompson_eng_mag20","thompson_mag20","m3gg_mag30","colt1911_mag7"});
        if(SovietCrewPolicy.Soviet(faction))
        {items.Add("tt33_mag8");if(year!=1939)items.UnionWith(new[]{"ppsh41_mag71","ppsh41_mag30"});}
        if(faction.StartsWith("Italy",StringComparison.Ordinal)||faction.StartsWith("Italian",StringComparison.Ordinal))items.Add("beretta_mag7");
        if(faction.StartsWith("Japan",StringComparison.Ordinal))items.Add("nambu_mag8");
        return items.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }
}
