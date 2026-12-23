namespace ERRFO;

internal static class HullMgRangeSettings
{
    private const string Key = "Vehicle.HullMgRange";
    private const int DefaultMetres = 150;
    internal static readonly int[] Ranges = {50,100,DefaultMetres,200,-1};
    internal static int Index { get; private set; } = Array.IndexOf(Ranges,DefaultMetres);
    internal static float Squared { get; private set; } = DefaultMetres * DefaultMetres;
    internal static int Revision { get; private set; }

    internal static void Initialize() => Apply(GamePreferences.Read(Key,DefaultMetres));

    private static void Apply(int metres)
    {
        int index = Array.IndexOf(Ranges,metres);
        Index = index < 0 ? Array.IndexOf(Ranges,DefaultMetres) : index;
        int value = Ranges[Index];
        Squared = value < 0 ? float.PositiveInfinity : value * value;
        Revision++;
    }

    internal static void Set(int index)
    {
        if ((uint)index >= Ranges.Length || index == Index) return;
        Apply(Ranges[index]);
        GamePreferences.Save((Key,Ranges[index]));
    }
}
