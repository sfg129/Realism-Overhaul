namespace ERRFO;

// Immutable small index sets; never mutate a set referenced by a pending wave.
internal sealed class VolleyIndices
{
    private readonly int[][] prefixes,singles;
    private readonly Dictionary<int,int[]> masks=new();
    internal VolleyIndices(int count)
    {
        if(count<1||count>16)throw new ArgumentOutOfRangeException(nameof(count));
        prefixes=new int[count+1][];singles=new int[count][];prefixes[0]=Array.Empty<int>();
        for(int n=1;n<=count;n++)
        {
            var set=new int[n];for(int i=0;i<n;i++)set[i]=i;
            prefixes[n]=set;singles[n-1]=new[]{n-1};
        }
    }
    internal int[] Prefix(int count)=>prefixes[count];
    internal int[] Single(int index)=>singles[index];
    internal int[] Mask(int mask)
    {
        if(mask==0)return Array.Empty<int>();
        if(masks.TryGetValue(mask,out var set))return set;
        int count=0;for(int i=0;i<singles.Length;i++)if((mask&(1<<i))!=0)count++;
        set=new int[count];int at=0;for(int i=0;i<singles.Length;i++)if((mask&(1<<i))!=0)set[at++]=i;
        return masks[mask]=set;
    }
}
