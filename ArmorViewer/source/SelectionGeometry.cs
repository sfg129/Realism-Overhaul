namespace ERRFOArmorViewer;

internal static class SelectionGeometry
{
    // Each displayed triangle has three private sequential vertices. Build
    // exact index subsets once, independent of UV or shader interpolation.
    internal static int[] Indices(int[] triangleGroups,int selected)
    {
        if(selected<=0)return Array.Empty<int>();
        int count=0;foreach(int group in triangleGroups)if(group==selected)count++;
        if(count==0)return Array.Empty<int>();
        var indices=new int[count*3];int next=0;
        for(int face=0;face<triangleGroups.Length;face++)if(triangleGroups[face]==selected)
            for(int j=0;j<3;j++)indices[next++]=face*3+j;
        return indices;
    }
}
