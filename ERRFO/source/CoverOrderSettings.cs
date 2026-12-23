namespace ERRFO;

internal static class CoverOrderSettings
{
    private const string Key="Vehicle.CoverOrderSeconds";
    private const int DefaultSeconds=30;
    internal static readonly int[] Durations={5,DefaultSeconds,60,-1};
    private static int seconds=DefaultSeconds;
    internal static int Index=>Array.IndexOf(Durations,seconds);
    internal static int Revision {get;private set;}

    internal static void Initialize()
    {
        int saved=GamePreferences.Read(Key,DefaultSeconds);
        seconds=Durations.Contains(saved)?saved:DefaultSeconds;
        Revision++;
    }
    internal static void Set(int index)
    {
        if((uint)index>=Durations.Length || seconds==Durations[index])return;
        seconds=Durations[index];
        Revision++;
        GamePreferences.Save((Key,seconds));
    }
    // Capture the deadline on issue. Free fire still cancels either kind of order.
    internal static float Until(float now)=>seconds<0?float.PositiveInfinity:now+seconds;
}
