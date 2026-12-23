namespace ERRFO;

// Values identify original roles, not current seat numbers. Driver/main gun
// retain indices 0/1, so native driving and primary weapon selection stay intact.
internal static class RoofCrewOrderPolicy
{
    internal enum Kind { None, Commander, Firefly, Loader, Destroyer, Dshk }
    internal static bool IsFirefly(string id) => id is "Sherman Firefly" or "Sherman Firefly UK";

    internal static Kind Select(string id)
    {
        if(RearDeckGeometry.Destroyer(id))return Kind.Destroyer;
        if(IsFirefly(id))return Kind.Firefly;
        var hatch=M4HatchLayout.For(id);
        if(hatch!=null)return hatch.LoaderRing?Kind.Loader:Kind.Commander;
        if(id is "IS-2 1944 DSHK" or "IS-2 1944 (DSHK)")return Kind.Dshk;
        return Kind.None;
    }
    internal static int[] Order(Kind kind)=>kind switch {
        Kind.Commander=>new[]{0,1,2,3,4},
        Kind.Firefly=>new[]{0,1,3,2},
        Kind.Loader=>new[]{0,1,2,4,3},
        Kind.Destroyer or Kind.Dshk=>new[]{0,1,3,2},
        _=>Array.Empty<int>()};
    internal static int[] Inverse(int[] order)
    {
        var inverse=new int[order.Length];
        for(int i=0;i<order.Length;i++)inverse[order[i]]=i;
        return inverse;
    }
}
