namespace ERRFO;

internal static class CrewSmokePolicy
{
    internal static string? Smoke(string faction,int year) => InfantryAmmoPolicy.Country(faction) switch {
        InfantryAmmoPolicy.Nation.US => "smokegrenade_usa",
        InfantryAmmoPolicy.Nation.Soviet => "smokegrenade_rus",
        InfantryAmmoPolicy.Nation.British => year>=1943?"smokegrenade_eng_79":"smokegrenade_eng_77",
        _ => faction.StartsWith("Germany_",StringComparison.Ordinal)?(year>=1944?"smokegrenade_nhg42":"smokegrenade_ger"):
            faction.StartsWith("France_",StringComparison.Ordinal)?"grenade_mle1916_smoke_fr":
            faction.StartsWith("Hungary_",StringComparison.Ordinal)?"smokegrenade_bk2h":null
    };
    internal static bool AllCrew(string faction,string name)
    {
        if(!UsCrewPolicy.American(faction))return false;
        string v=GroundWeaponPolicy.Normalize(name);
        return v.StartsWith("M10WOLVERINE",StringComparison.Ordinal)||v is "M10ACHILLES" or "M36JACKSON" or "M18HELLCAT"
            or "M8SCOTT" or "M7PRIEST" or "M12GMC" or "M3HALFTRACK75CMGMC" or "M3A1HALFTRACK75CMGMC"
            or "M4A1HALFTRACK";
    }
    internal static void Apply(string[][] items,UsCrewPolicy.Member[] members,string smoke,bool all,Func<string,bool> grenade)
    {
        for(int i=0;i<members.Length;i++)
        {
            if(!UsCrewPolicy.Crew(members[i])||!all&&members[i].Role!="loadout_squadleader")continue;
            var list=items[i].ToList();
            int count=Math.Max(1,list.Count(id=>id==smoke));
            list.RemoveAll(id=>id==smoke);
            int at=list.FindIndex(id=>grenade(id));if(at<0)at=list.Count;
            list.InsertRange(at,Enumerable.Repeat(smoke,count));items[i]=list.ToArray();
        }
    }
}
