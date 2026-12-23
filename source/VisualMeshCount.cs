namespace ERRFO;

internal static class VisualMeshCount
{
    internal static bool Matches(int observed,int expected,int[] auditedAlternates)
        =>observed==expected||Array.IndexOf(auditedAlternates,observed)>=0;
}
