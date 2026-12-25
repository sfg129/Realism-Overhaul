namespace ERRFO;

// Ammunition accounting is independent of propellant selection. These are not
// additional shell slots: the same loaded round and stock are used by H/L.
internal static class HowitzerChargePolicy
{
    internal sealed record ChargeRound(string Id,string Donor);
    internal sealed record Family(string Weapon,int Slots,string[] Vehicles,ChargeRound[] Rounds)
    {
        internal bool Accepts(string id)=>Array.Exists(Rounds,r=>r.Id==id);
    }
    internal static readonly Family[] Families={
        new("TWD_75mm_m1",2,new[]{"M8SCOTT","LVTA4","M1A175MM"},new[]{
            new ChargeRound("errfo_fixed75scott_he","75mm_m1_he"),new ChargeRound("errfo_fixed75scott_heat","75mm_m1_heat")}),
        new("TWD_105mm_m3",3,new[]{"M7PRIEST","M101A1105MM","M4A0105SHERMAN","M4A01944105SHERMAN","M4A3105SHERMAN","M4A3E8105SHERMAN"},new[]{
            new ChargeRound("105mm_m3_he","105mm_m3_he"),new ChargeRound("105mm_m3_aphe","105mm_m3_aphe"),new ChargeRound("105mm_m3_smoke","105mm_m3_smoke"),
            new ChargeRound("errfo_fixed105us_he","105mm_m3_he"),new ChargeRound("errfo_fixed105us_heat","105mm_m3_aphe"),new ChargeRound("errfo_fixed105us_smoke","105mm_m3_smoke")}),
        new("TWD_87mm_qf25",3,new[]{"QF25POUNDER","QF25POUNDERLW"},new[]{
            new ChargeRound("87mm_qf25_he","87mm_qf25_he"),new ChargeRound("87mm_qf25_ap","87mm_qf25_ap"),new ChargeRound("87mm_qf25_smoke","87mm_qf25_smoke")}),
        new("TWD_105mm_lefh18",3,new[]{"GER105GUN","WESPE","STUH42"},new[]{
            new ChargeRound("105mm_lefh18_he","105mm_lefh18_he"),new ChargeRound("105mm_lefh18_aphe","105mm_lefh18_aphe"),new ChargeRound("105mm_lefh18_smoke","105mm_lefh18_smoke"),
            new ChargeRound("errfo_fixed105de_he","105mm_lefh18_he"),new ChargeRound("errfo_fixed105de_heat","105mm_lefh18_aphe"),new ChargeRound("errfo_fixed105de_smoke","105mm_lefh18_smoke")}),
        new("TWD_150mm_sig33",3,new[]{"I5CMSIG33","STURMPANZERIBISON"},new[]{
            new ChargeRound("errfo_fixed150sig_he","150mm_sig33_he"),new ChargeRound("errfo_fixed150sig_heat","150mm_sig33_aphe"),new ChargeRound("errfo_fixed150sig_smoke","150mm_sig33_smoke")}),
        new("TWD_155mm_m3",3,new[]{"15MMGPF","M12GMC"},new[]{
            new ChargeRound("155mm_m3_he","155mm_m3_he"),new ChargeRound("errfo_m12_he","155mm_m3_he"),
            new ChargeRound("155mm_m3_aphe","155mm_m3_aphe"),new ChargeRound("155mm_m3_smoke","155mm_m3_smoke")}),
        new("TWD_150mm_sfh13",1,new[]{"TBTSK150MM"},new[]{
            new ChargeRound("150mm_sfh13_he","150mm_sfh13_he")})
    };
    private static readonly Dictionary<string,string> donors=Families.SelectMany(f=>f.Rounds).ToDictionary(r=>r.Id,r=>r.Donor,StringComparer.Ordinal);
    internal static readonly string[] NativeAmmo=donors.Values.Distinct(StringComparer.Ordinal).ToArray();
    internal static IEnumerable<string> AmmoIds=>donors.Keys;
    internal static bool Potential(string weapon)
    {foreach(var family in Families)if(family.Weapon==weapon)return true;return false;}
    internal static bool Vehicle(string id)=>Array.Exists(Families,f=>Array.IndexOf(f.Vehicles,id)>=0);
    internal static Family? Find(string vehicle,string weapon)=>Array.Find(Families,f=>f.Weapon==weapon&&Array.IndexOf(f.Vehicles,vehicle)>=0);
    internal static bool Ammo(string id)=>donors.ContainsKey(id);
    internal static string Donor(string id)=>donors[id];
    internal static bool High(bool player,bool playerHigh,bool directTarget,bool radioRequest)
        =>player?playerHigh:directTarget||!radioRequest;
    internal static bool Scroll(bool previous,float delta)=>delta!=0?!previous:previous;
}
