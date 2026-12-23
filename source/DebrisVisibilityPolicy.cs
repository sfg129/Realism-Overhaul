namespace ERRFO;

// Distant airborne casings are absent, rather than hidden at old world points.
// Settled and vehicle-held pieces retain the existing low-cost rest lifecycle.
internal static class DebrisVisibilityPolicy
{
    internal static bool Admit(bool physics,bool near)=>!physics||near;
    internal static bool NeedsRestCheck(bool physics,bool near,bool held,bool simulating)=>physics&&!near&&!held&&simulating;
}
