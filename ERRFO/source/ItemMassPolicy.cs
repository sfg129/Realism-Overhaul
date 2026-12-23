namespace ERRFO;

internal static class ItemMassPolicy
{
    internal readonly record struct Rule(float LegacyMass, float TargetMass)
    {
        internal bool TryTarget(float observed, out float target)
        {
            target=observed;
            if(!float.IsFinite(observed)||Math.Abs(observed-LegacyMass)>.0001f)return false;
            target=TargetMass;
            return true;
        }
    }
    // Match the item's observed native mass, never a build number or branch.
    // Updated stock values and unrelated/custom values remain untouched.
    internal static readonly IReadOnlyDictionary<string, Rule> Rules = new Dictionary<string, Rule>(StringComparer.Ordinal)
    {
        ["colt1911_mag7"] = new(0.5f, 0.3f),
        ["tt33_mag8"] = new(0.5f, 0.3f),
        ["walter_p38_mag8"] = new(0.6f, 0.3f),
        ["luger_mag7"] = new(0.6f, 0.3f),
        ["nambu_mag8"] = new(0.6f, 0.3f),
        ["beretta_mag7"] = new(0.6f, 0.3f),
        ["ruby_mag9"] = new(0.6f, 0.3f),
        ["feg37m_mag7"] = new(0.6f, 0.3f),
        ["c96_712_mag20"] = new(1.1f, 0.6f),
        ["thompson_mag20"] = new(1.8f, 0.8f),
        ["carbine_mag10"] = new(1.0f, 0.6f),
        ["thompson_eng_mag20"] = new(2.0f, 0.8f),
        ["thompson_mag30"] = new(2.0f, 1.5f),
        ["thompson_eng_mag50"] = new(2.8f, 2.0f),
        ["ammo_8x56mmR"] = new(1.2f, 0.3f),
        ["8mm_37m_belt"] = new(20.0f, 2.0f),
        ["johnson_lmg_mag25"] = new(3.0f, 1.8f),
        ["m3gg_mag30"] = new(2.0f, 1.5f),
        ["mas38_mag32"] = new(2.0f, 1.2f),
        ["mab38_mag20"] = new(1.3f, 0.6f),
        ["mab38_mag30"] = new(1.3f, 1.5f),
        ["boys_at_rifle_mag5"] = new(4.0f, 2.0f),
        ["fm_24_29_mag25"] = new(2.5f, 1.5f),
        ["madsen24h_mag32"] = new(3.0f, 1.8f),
        ["ammo_strip_8x50_lebel"] = new(3.0f, 1.8f),
        ["breda_SAFATs_belt"] = new(30.0f, 3.0f),
        ["ammo_20mm_qf36m"] = new(10.0f, 1.0f),
        ["20mm_qf36m_belt"] = new(25.0f, 2.0f),
        ["ammo_145x114rus"] = new(1.0f, 0.5f),
    };

}
