namespace ERRFO;

internal enum AircraftAmmoFamily { None, AnM2Rifle, Browning303, ShvakRifle, Shvak20, Vya23, BerezinUbs, BerezinUbt, Ns37, Ns45, Pv1 }
internal enum AircraftAmmoRound { Ap, I, T, Api, Ai, ApiT, FiT, Hef, Fi, Iai, ApT, HeiT, Aphe, HefiT }
internal sealed record AircraftAmmoRoundSpec(AircraftAmmoRound Kind, bool He, bool Tracer,
    int Damage, float BlastDamage, float Radius, int BlastPen, float[] Pen, bool Effect = false,
    bool Aphe = false, string EffectName = MixedCannonPolicy.Effect)
{
    internal ShellType Type => Aphe ? ShellType.APHE : He ? ShellType.HE : ShellType.AP;
    internal float Penetration(float distance)
    {
        if (Pen.Length == 1 || float.IsNaN(distance) || distance <= 0) return Pen[0];
        float[] nodes = AircraftAmmoPolicy.Distances;
        for (int i = 1; i < nodes.Length; i++)
            if (distance <= nodes[i]) return Pen[i - 1] + (Pen[i] - Pen[i - 1]) * ((distance - nodes[i - 1]) / (nodes[i] - nodes[i - 1]));
        return Pen[^1];
    }
}
internal sealed record AircraftAmmoFamilySpec(AircraftAmmoFamily Family, string Name, string Caliber,
    string Donor, int Speed, AircraftAmmoRound[] Pattern, AircraftAmmoRoundSpec[] Rounds);

internal static class AircraftAmmoPolicy
{
    internal static readonly float[] Distances = { 0, 500, 1000, 2000 };
    private static AircraftAmmoRoundSpec Ap(AircraftAmmoRound k, int damage, float[] pen, bool tracer = false)
        => new(k, false, tracer, damage, 0, 0, 0, pen);
    // Initial donor defaults only. FinalAmmoTables sets impact type and blast per registered round.
    private static AircraftAmmoRoundSpec I(AircraftAmmoRound k, int damage, float[] pen)
        => new(k, false, false, damage, 0, 0, 0, pen, true);
    private static AircraftAmmoRoundSpec He(AircraftAmmoRound k, int damage, int blast, float radius, int pen, bool tracer, int? directPen = null)
        => new(k, true, tracer, damage, blast, radius, pen, new float[] { directPen ?? pen }, true);
    internal static readonly AircraftAmmoFamilySpec[] Families = {
        new(AircraftAmmoFamily.AnM2Rifle,"7.62mm AN/M2","7.62mm","cal30_06_us",855,
            new[]{AircraftAmmoRound.Ap,AircraftAmmoRound.I,AircraftAmmoRound.T},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Ap,false,false,10,0f,0f,0,new float[]{7f,4f,2f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.I,false,false,12,0f,0f,0,new float[]{5f,3f,0f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.T,false,true,10,0f,0f,0,new float[]{5f,3f,0f,0f},false,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.Browning303,"7.7mm Browning Mark II","7.7mm","708cal",744,
            new[]{AircraftAmmoRound.Ap,AircraftAmmoRound.Api,AircraftAmmoRound.Api,AircraftAmmoRound.I,AircraftAmmoRound.T},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Ap,false,false,10,0f,0f,0,new float[]{7f,4f,2f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Api,false,false,12,0f,0f,0,new float[]{7f,4f,2f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.I,false,false,12,0f,0f,0,new float[]{5f,3f,0f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.T,false,true,10,0f,0f,0,new float[]{5f,3f,0f,0f},false,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.ShvakRifle,"7.62mm ShKAS","7.62mm","762x54mm_rus",838,
            new[]{AircraftAmmoRound.Api,AircraftAmmoRound.Ai,AircraftAmmoRound.ApiT},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Api,false,false,12,0f,0f,0,new float[]{7f,4f,2f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Ai,false,false,9,0f,0f,0,new float[]{2f,0f,0f,0f},true,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.ApiT,false,true,12,0f,0f,0,new float[]{7f,3f,1f,0f},false,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.Pv1,"7.62mm PV-1","7.62mm","762x54mm_rus",838,
            new[]{AircraftAmmoRound.Api,AircraftAmmoRound.Ai,AircraftAmmoRound.ApiT},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Api,false,false,12,0f,0f,0,new float[]{7f,4f,2f,0f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Ai,false,false,9,0f,0f,0,new float[]{2f,0f,0f,0f},true,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.ApiT,false,true,12,0f,0f,0,new float[]{7f,3f,1f,0f},false,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.Shvak20,"20mm ShVAK","20mm","20mm_shvak",750,
            new[]{AircraftAmmoRound.Api,AircraftAmmoRound.FiT,AircraftAmmoRound.FiT,AircraftAmmoRound.Hef},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Api,false,false,100,0f,0f,0,new float[]{28f,14f,7f,2f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.FiT,true,true,100,60f,0.9f,4,new float[]{4f},true,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Hef,true,false,90,75f,0.8f,6,new float[]{11f},true,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.Vya23,"23mm VYa-23","23mm","23mm_VYa_23",900,
            new[]{AircraftAmmoRound.Api,AircraftAmmoRound.Fi,AircraftAmmoRound.FiT},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Api,false,false,114,0f,0f,0,new float[]{46f,29f,19f,8f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Fi,true,false,114,70f,0.95f,8,new float[]{7f},true,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.FiT,true,true,114,70f,0.95f,8,new float[]{7f},true,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.BerezinUbs,"12.7mm Berezin UBS","12.7mm","12mm_berezin",853,
            new[]{AircraftAmmoRound.Api,AircraftAmmoRound.ApiT,AircraftAmmoRound.Iai,AircraftAmmoRound.Iai},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Api,false,false,36,0f,0f,0,new float[]{29f,20f,13f,8f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.ApiT,false,true,36,0f,0f,0,new float[]{29f,18f,11f,6f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Iai,false,false,30,0f,0f,0,new float[]{10f,7f,5f,1f},true,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.BerezinUbt,"12.7mm Berezin UBT","12.7mm","12mm_berezin",853,
            new[]{AircraftAmmoRound.Ap,AircraftAmmoRound.Ap,AircraftAmmoRound.Iai,AircraftAmmoRound.T},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Ap,false,false,32,0f,0f,0,new float[]{29f,20f,13f,8f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.T,false,true,32,0f,0f,0,new float[]{21f,14f,6f,3f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.Iai,false,false,30,0f,0f,0,new float[]{10f,7f,5f,1f},true,false,"impactFX_autocannon") }),
        new(AircraftAmmoFamily.Ns37,"37mm NS-37","37mm","37mm_ns37",880,
            new[]{AircraftAmmoRound.ApT,AircraftAmmoRound.HeiT},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.ApT,false,true,192,0f,0f,0,new float[]{72f,57f,46f,30f},false,false,"impactFX_autocannon"),
                new AircraftAmmoRoundSpec(AircraftAmmoRound.HeiT,true,true,192,122.1f,3.6f,5,new float[]{7f},true,false,"explosion_medium") }),
        new(AircraftAmmoFamily.Ns45,"45mm NS-45","45mm","45mm_ns45",780,
            new[]{AircraftAmmoRound.HefiT},new[]{
                new AircraftAmmoRoundSpec(AircraftAmmoRound.HefiT,true,true,242,148.5f,4f,6,new float[]{16f},true,false,"explosion_medium") })
    };
    internal static AircraftAmmoFamilySpec? Find(string vehicle, AircraftVolleySpec spec)
    {
        string plane = AircraftVolleyPolicy.ResolvePlane(AircraftVolleyPolicy.CanonicalPlane(vehicle));
        // Only exact established aircraft profiles; no ground DP/Bren or Vickers K.
        if (!AircraftVolleyPolicy.Profiles.Any(p => p.Plane == plane && p.Spec == spec)) return null;
        var family = spec.Weapon switch {
            "TWD_Browning30Cal_multi" => AircraftAmmoFamily.AnM2Rifle,
            "TWD_cal303_belt_x8" => AircraftAmmoFamily.Browning303,
            "TWD_dp28_mag49_multi" or AircraftVariantPolicy.I16WingWeapon when spec.SoundFamily == "IL2Rifle" => AircraftAmmoFamily.ShvakRifle,
            "TWD_dp28_mag49_multi" when spec.SoundFamily == "PV1" => AircraftAmmoFamily.Pv1,
            "TWD_ShVAK_20mm_belt" => AircraftAmmoFamily.Shvak20,
            "TWD_VYa-23_mag40_x2" => AircraftAmmoFamily.Vya23,
            "TWD_dshk_mag300" when spec.Ammo == RearSupplyItems.Ub150 => AircraftAmmoFamily.BerezinUbt,
            "TWD_dshk_mag300" when plane is "YAK-3" or "YAK-9" or "YAK-9T" or "YAK-9K" => AircraftAmmoFamily.BerezinUbs,
            "TWD_37mm_ns37_mag10" or "TWD_37mm_ns37" => AircraftAmmoFamily.Ns37,
            "TWD_45mm_ns45" => AircraftAmmoFamily.Ns45,
            _ => AircraftAmmoFamily.None
        };
        return Array.Find(Families, f => f.Family == family);
    }
    internal static string RoundName(AircraftAmmoRound round) => round switch {
        AircraftAmmoRound.Ap => "AP", AircraftAmmoRound.I => "I", AircraftAmmoRound.T => "T",
        AircraftAmmoRound.Api => "AP-I", AircraftAmmoRound.Ai => "AI", AircraftAmmoRound.ApiT => "API-T",
        AircraftAmmoRound.FiT => "FI-T", AircraftAmmoRound.Hef => "HEF", AircraftAmmoRound.Fi => "FI", AircraftAmmoRound.Iai => "IAI",
        AircraftAmmoRound.ApT => "AP-T", AircraftAmmoRound.HeiT => "HEI-T", AircraftAmmoRound.Aphe => "APHE", AircraftAmmoRound.HefiT => "HEFI-T",
        _ => throw new ArgumentOutOfRangeException(nameof(round))
    };
}

internal sealed class AircraftAmmoFeed
{
    internal readonly AircraftAmmoFamilySpec Family;
    private readonly int[] live,visual;
    internal AircraftAmmoFeed(AircraftAmmoFamilySpec family, int barrels)
    { Family = family; live = new int[barrels]; visual = new int[barrels]; }
    internal int Index(int barrel, bool fake) => (fake ? visual : live)[barrel];
    internal AircraftAmmoRound Peek(int barrel, bool fake) => Family.Pattern[Index(barrel, fake)];
    internal void Commit(int barrel, bool fake, int expected)
    {
        var cursor = fake ? visual : live;
        if (cursor[barrel] == expected) cursor[barrel] = (expected + 1) % Family.Pattern.Length;
    }
}
