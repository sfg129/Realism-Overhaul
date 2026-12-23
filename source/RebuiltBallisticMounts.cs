namespace ERRFO;

// These two ER2 models use the early M3/M5 reference; v1 without the UK suffix
// is the M3A1 turret and is deliberately not selected just by a name prefix.
internal static class RebuiltBallisticMounts
{
    internal const string EarlyAp="errfo_us37_m5_early_ap",EarlyHe="errfo_us37_m5_early_he";
    internal static bool Early37(string vehicle)=>vehicle is "M3A01941STUART" or "M3STUARTV1UK";
    internal static readonly GroundWeaponRule[] Rules={new(EarlyAp,"37mm_m5_ap",870),new(EarlyHe,"37mm_m5_he",781)};
    internal static string? Target(string vehicle,string weapon,string ammo)
    {
        if(weapon!="TWD_37mm_m5"||!Early37(vehicle))return null;
        return ammo is "37mm_m5_ap" or EarlyAp?EarlyAp:ammo is "37mm_m5_he" or EarlyHe?EarlyHe:null;
    }
}
