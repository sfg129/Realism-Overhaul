namespace ERRFO;

internal sealed record SupportRound(string Name, ShellType Type, bool Tracer, float Damage, float[] Pen,
    float Radius = 0, int BlastPen = 0, float BlastDamage = 0, bool Visual = false, bool ArmorAp = false, string Effect = MixedCannonPolicy.Effect, bool FullVisual = false, bool NativeFalloff = false)
{
    internal float Penetration(float distance)
    {
        if (NativeFalloff) { float t=Math.Clamp(float.IsNaN(distance)?0:distance/1000,0,1);return Pen[0]*(1-.5f*t*t); }
        if (Pen.Length == 1 || float.IsNaN(distance) || distance <= 0) return Pen[0];
        float[] nodes = AircraftAmmoPolicy.Distances;
        for (int i = 1; i < nodes.Length; i++)
            if (distance <= nodes[i]) return Pen[i-1] + (Pen[i]-Pen[i-1]) * ((distance-nodes[i-1])/(nodes[i]-nodes[i-1]));
        return Pen[^1];
    }
}
internal sealed record SupportFamily(string Id, string Name, string Caliber, string Donor, int Speed,
    int[] Pattern, SupportRound[] Rounds, bool PreserveNativeName = false);
internal static class SupportBeltPolicy
{
    private static SupportRound Ap(string name, int damage, float[] pen, bool tracer = false)
        => new(name, ShellType.AP, tracer, damage, pen);
    private static SupportRound It() => Ap("IT", 10, new float[]{6,3,0,0}, true);
    internal static readonly SupportFamily[] Families = new SupportFamily[] {
        new("vickers_rear","7.7mm Vickers K","7.7mm","708cal",740,new[]{0,0,0,1},new[]{
            new SupportRound("AP-I",ShellType.AP,false,12f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IT",ShellType.AP,true,12f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("vickers_ground","7.7mm Vickers K","7.7mm","708cal",744,new[]{0,1},new[]{
            new SupportRound("AP",ShellType.AP,false,10f,new float[]{7f,4f,2f,0f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IT",ShellType.AP,true,12f,new float[]{5f,3f,0f,0f},0f,0,0f,false,false,"impactFX_autocannon",false) }),
        new("oerlikon","20mm Oerlikon Mk.II","20mm","Hispano20mm",831,new[]{0,1,0},new[]{
            new SupportRound("AP-T",ShellType.AP,true,104f,new float[]{38f,23f,14f,5f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("HEF-I",ShellType.HE,false,104f,new float[]{6f},0.8f,6,70f,true,false,"impactFX_autocannon",false) }),
        new("bofors","40mm Bofors L/60","40mm","40mm_bofors_aphe",875,new[]{0,1},new[]{
            new SupportRound("AP-T",ShellType.AP,true,204f,new float[]{69f,46f,37f,29f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("FI-T",ShellType.HE,true,204f,new float[]{10f},2.1f,8,90f,true,false,"impactFX_autocannon",true) }),
        new("dshk","12.7mm DShK","12.7mm","12mm_berezin",850,new[]{0,1,2,1},new[]{
            new SupportRound("AP-I(c)",ShellType.AP,false,36f,new float[]{36f,25f,17f,8f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("API-T",ShellType.AP,true,36f,new float[]{31f,22f,13f,7f},0f,0,0f,false,false,"impactFX_autocannon",false),
            new SupportRound("IAI",ShellType.AP,false,30f,new float[]{14f,10f,6f,1f},0f,0,0f,true,false,"impactFX_autocannon",false) })
    }.Concat(new[]{MixedAAPolicy.Cannon}).Concat(OrdnanceBeltPolicy.Families).Concat(Type3Supply.Families()).Concat(GroundMachineGunBeltPolicy.Families)
        .Select(f => f.Id is "mg131" or "safat" or "besa15"
            ? f with { Rounds = f.Rounds.Select(r => r with { Damage = r.Damage * 2 }).ToArray() } : f).ToArray();
    internal static bool Potential(string weapon) => weapon is MixedAAPolicy.Weapon or "TWD_Bofors_mag25" or "TWD_dshk_mag300" or "TWD_Hispano20mm" or "TWD_cal303_belt" or "TWD_bren_mag100" || OrdnanceBeltPolicy.Potential(weapon) || GroundMachineGunBeltPolicy.Potential(weapon);
    internal static SupportFamily? Find(string unit, string weapon, bool aircraft, int barrels = 0)
    {
        if (!aircraft && weapon=="TWD_type92_belt")
        {
            string japanese=GroundWeaponPolicy.Normalize(unit);
            if(Type3Supply.Matches(japanese))return Array.Find(Families,f=>f.Id==Type3Supply.Family(japanese));
        }
        var added = GroundMachineGunBeltPolicy.Find(unit, weapon, aircraft) ?? OrdnanceBeltPolicy.Find(unit, weapon, aircraft, barrels);
        if (added != null) return Array.Find(Families, f => f.Id == added.Id) ?? added;
        string name = GroundWeaponPolicy.Normalize(unit);
        string? id = aircraft ? (name is "BRISTOLBEUFIGHTER" or "BRISTOLBEAUFIGHTER") && weapon == "TWD_bren_mag100" ? "vickers_rear" : null
            : MixedAAPolicy.Matches(unit) && weapon == MixedAAPolicy.Weapon ? "m1a2"
            : name == "CRUSADERMK2AA" && weapon == "TWD_cal303_belt" ? "vickers_ground"
            : name == "CRUSADERMK2AA" && weapon == "TWD_Hispano20mm" ? "oerlikon"
            : weapon == "TWD_dshk_mag300" ? "dshk"
            : weapon == "TWD_Bofors_mag25" ? "bofors" : null;
        return Array.Find(Families, f => f.Id == id);
    }
}
internal sealed class SupportFeed
{
    internal readonly SupportFamily Family;
    private readonly int[] live,fake;
    internal SupportFeed(SupportFamily family, int barrels) { Family=family;live=new int[barrels];fake=new int[barrels]; }
    internal int Index(int barrel, bool visual) => (visual?fake:live)[barrel];
    internal void Commit(int barrel, bool visual, int expected)
    { var cursor=visual?fake:live;if(cursor[barrel]==expected)cursor[barrel]=(expected+1)%Family.Pattern.Length; }
}
