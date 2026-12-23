using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;
namespace ERRFO;

// Batch jobs keep original collider IDs. Only jobs whose layer mask can see
// a batch require its original physical shapes; disjoint terrain jobs do not.
internal static class ArmorBatchJobs
{
    internal static bool LayoutReady{get;private set;}
    
    internal static int SeenMask{get;private set;}
    internal static void Initialize()
    {
        LayoutReady=Marshal.SizeOf<RaycastCommand>()==48&&Marshal.SizeOf<QueryParameters>()==16
            &&Marshal.OffsetOf<RaycastCommand>("queryParameters").ToInt32()==32
            &&Marshal.OffsetOf<QueryParameters>("layerMask").ToInt32()==0;
        uint alignment=0;
        LayoutReady&=IL2CPP.il2cpp_class_value_size(Il2CppClassPointerStore<RaycastCommand>.NativeClassPtr,ref alignment)==48;
        var field=IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<RaycastCommand>.NativeClassPtr,"queryParameters");
        uint offset=field==IntPtr.Zero?uint.MaxValue:IL2CPP.il2cpp_field_get_offset(field);
        LayoutReady&=offset is 32 or 48;
        field=IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<QueryParameters>.NativeClassPtr,"layerMask");
        offset=field==IntPtr.Zero?uint.MaxValue:IL2CPP.il2cpp_field_get_offset(field);
        LayoutReady&=offset is 0 or 16;
        if(!LayoutReady)SeenMask=-1;
    }
    internal static unsafe int MaskBuffer(IntPtr data,int count,int stride,int offset,out bool valid)
    {
        valid=count>=0&&count<=250000&&stride==48&&offset==32&&(count==0||data!=IntPtr.Zero);
        if(!valid)return -1;
        int mask=0;byte* p=(byte*)data;
        for(int i=0;i<count;i++){mask|=*(int*)(p+i*stride+offset);if(mask==-1)break;}
        return mask;
    }
    internal static int Observe(IntPtr data,int count)
    {

        if(SeenMask==-1)return -1;
        bool valid=false;int mask=LayoutReady?MaskBuffer(data,count,48,32,out valid):-1;
        if(!valid){mask=-1;}
        SeenMask|=mask;return mask;
    }
}
