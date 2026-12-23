namespace ERRFO;

internal static class I16WeaponGroupPolicy
{
    internal const string Label="7.62mm ShKAS";
    // Native rows: combined=0, nose=1, wing=2, rocket=3.
    internal static int Select(int requested,bool cycle,bool machineGuns)
        => cycle ? (machineGuns?3:0) : requested is 1 or 2 ? 0 : requested;
    internal static bool MachineGuns(bool combined,int weapon) => combined || weapon is 0 or 1;
}
