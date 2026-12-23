namespace ERRFO;

internal static class SixPounderPolicy
{
    internal const string Weapon="TWD_57mm_6pounder";
    internal const string Early="errfo_uk6_l50_ap",Late="errfo_us57_ap";
    internal static bool Ap(string id)=>id is "57mm_6pounder_ap" or "errfo_uk6_l43_ap" or Early or Late;
    // No battle date (including the shooting range) uses the early British round.
    // The American M1 is selected separately and always uses Late.
    internal static string Projectile(int year)=>year>=1943?Late:Early;
}

internal static class SixPounderBattle
{
    // Only queried while binding this weapon family or migrating its shells.
    // Read the current battle so changing maps, range and initialization cannot
    // retain a previous mission's ammunition period.
    internal static int Year()=>MatchData.data?.loadedBattle?.GetBattleData()?.year??0;
}
