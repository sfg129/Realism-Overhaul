namespace ERRFO;

// Local WT slope_effect.blk, expressed as nominal resistance at 0,5,...,30
// degrees from the normal. The lookup uses the actual plate, not its LOS cost.
// Caliber/plate ratios outside a preset use its nearest row.
internal sealed class LowAngleResistance
{
    private readonly record struct Row(float Ratio, float[] Values)
    {
        internal float Sample(int i, float t)
            => Values[i] + t * (Values[i+1] - Values[i]);
    }

    private readonly Row[] rows;
    private LowAngleResistance(params Row[] samples) => rows = samples;

    private static readonly LowAngleResistance AP = new(
        new Row(0.5f, new float[] { 1f, 1f, 1.02f, 1.07f, 1.13f, 1.24f, 1.39f }),
        new Row(1f, new float[] { 1f, 1f, 1f, 1f, 1.03f, 1.11f, 1.21f }),
        new Row(1.33f, new float[] { 1f, 1f, 1f, 1f, 1f, 1.06f, 1.15f }),
        new Row(1.5f, new float[] { 1f, 1f, 1f, 1f, 1f, 1.04f, 1.12f }),
        new Row(2f, new float[] { 1f, 1f, 1f, 1f, 1f, 1f, 1.06f }),
        new Row(2.5f, new float[] { 1f, 1f, 1f, 1f, 1f, 1f, 1.01f }));

    private static readonly LowAngleResistance APC = new(
        new Row(0.5f, new float[] { 1f, 1f, 1.04f, 1.07f, 1.13f, 1.21f, 1.32f }),
        new Row(1f, new float[] { 1f, 1f, 1.02f, 1.05f, 1.1f, 1.17f, 1.26f }),
        new Row(1.33f, new float[] { 1f, 1f, 1.01f, 1.04f, 1.08f, 1.15f, 1.24f }),
        new Row(1.5f, new float[] { 1f, 1f, 1.01f, 1.03f, 1.08f, 1.14f, 1.23f }),
        new Row(2f, new float[] { 1f, 1f, 1f, 1.02f, 1.06f, 1.13f, 1.21f }),
        new Row(2.5f, new float[] { 1f, 1f, 1f, 1.02f, 1.05f, 1.11f, 1.19f }));

    private static readonly LowAngleResistance APBC = new(
        new Row(0.5f, new float[] { 1f, 1f, 1.05f, 1.07f, 1.1f, 1.14f, 1.21f }),
        new Row(1f, new float[] { 1f, 1f, 1.03f, 1.05f, 1.07f, 1.1f, 1.15f }),
        new Row(1.33f, new float[] { 1f, 1f, 1.03f, 1.04f, 1.06f, 1.09f, 1.12f }),
        new Row(1.5f, new float[] { 1f, 1f, 1.03f, 1.04f, 1.06f, 1.08f, 1.11f }),
        new Row(2f, new float[] { 1f, 1f, 1.02f, 1.03f, 1.05f, 1.06f, 1.09f }),
        new Row(2.5f, new float[] { 1f, 1f, 1.02f, 1.03f, 1.04f, 1.05f, 1.07f }));

    private static readonly LowAngleResistance APCR = new(
        new Row(0.5f, new float[] { 1f, 1.02f, 1.04f, 1.08f, 1.13f, 1.2f, 1.35f }),
        new Row(1f, new float[] { 1f, 1.02f, 1.04f, 1.08f, 1.13f, 1.2f, 1.3f }));

    // Bound once by RO ammo id. Explicit preset overrides come from the
    // referenced projectile, regardless of its translated name or shell type.
    // Three-node kinetic profiles with no WT preset use the ordinary AP shape.
    internal ArmorRicochet Ricochet => this == APCR ? ArmorRicochet.APCR
        : this == APC || this == APBC ? ArmorRicochet.APBC : ArmorRicochet.AP;

    internal static LowAngleResistance For(string id) => id switch
    {
        "152mm_zis53_aphe" or "37mm_sa38_apc" or "40mm_2pounder_ap" or
        "47mm_pzgr36t_ap" or "47mm_sa35_aphe" or "47mm_sa35_ger_ap" or
        "50mm_l43_ap" or "50mm_l60_ap" or "75mm_43m_ap" or
        "75mm_l43_ap" or "75mm_l48_ap" or "75mm_l70_ap" or
        "75mm_mod1935_ap" or "75mm_mod1939_ap" or "76mm_m1_ap" or
        "76mm_m7_ap" or "76mm_qf17_ap" or "87mm_qf25_ap" or
        "88mm_flak_ap" or "88mm_pak43_ap" or "90mm_m3_ap" or
        "errfo_76_2mm_hv_ap" or "errfo_88aa_ap" or "errfo_de37t_ap" or
        "errfo_de50pak_ap" or "errfo_de75pak_ap" or "errfo_support_m1a2_0" or
        "errfo_us57_ap" => APC,
        "152mm_ml20s_aphe" or "45mm_19k_aphe" or "57mm_zis2_ap" or
        "75mm_41m_ap" or "76mm_l11_ap" or "76mm_lf34_ap" or
        "76mm_zis3_ap" or "errfo_toldi40_ap" or "errfo_turan40_ap" => APBC,
        "37mm_sa18_ap" or "errfo_support_bk37_0" => APCR,
        _ => AP
    };

    // Interpolate the raw resistance and its 30-degree anchor at the same
    // ratio BEFORE normalizing. This preserves the authored RO endpoints.
    internal float Scale(float angle, float ratio, float endResistance)
    {
        float x = angle * .2f;
        int i = Math.Min((int)x, 5);
        float t = x - i;
        int hi = 0;
        while (hi < rows.Length - 1 && ratio > rows[hi].Ratio) hi++;
        ref readonly Row b = ref rows[hi];
        float value = b.Sample(i, t), end = b.Values[6];
        if (hi > 0 && ratio < b.Ratio)
        {
            ref readonly Row a = ref rows[hi-1];
            float w = (b.Ratio - ratio) / (b.Ratio - a.Ratio);
            value += w * (a.Sample(i, t) - value);
            end += w * (a.Values[6] - end);
        }
        // Every stored 30-degree anchor is >= 1.01, including clamped rows.
        return 1f + (endResistance - 1f) * ((value - 1f) / (end - 1f));
    }
}
