using System.Runtime.InteropServices;
namespace ERRFO;
// Swept casts and box overlaps retain the native algorithm. A batch hit
// restores old shapes and repeats the SAME query before returning any result.
internal static partial class ArmorBatchNative
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate byte SphereSingleDelegate(ref int scene,ref Vec origin,float radius,ref Vec direction,float max,out Hit hit,int mask,int trigger);
    private static SphereSingleDelegate SphereSingleOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int SphereManyDelegate(ref int scene,ref Vec origin,float radius,ref Vec direction,IntPtr array,float max,int mask,int trigger);
    private static SphereManyDelegate SphereManyOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr SphereAllDelegate(ref int scene,ref Vec origin,float radius,ref Vec direction,float max,int mask,int trigger);
    private static SphereAllDelegate SphereAllOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate byte CapsuleSingleDelegate(ref int scene,ref Vec a,ref Vec b,float radius,ref Vec direction,float max,out Hit hit,int mask,int trigger);
    private static CapsuleSingleDelegate CapsuleSingleOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int CapsuleManyDelegate(ref int scene,ref Vec a,ref Vec b,float radius,ref Vec direction,IntPtr array,float max,int mask,int trigger);
    private static CapsuleManyDelegate CapsuleManyOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr CapsuleAllDelegate(ref int scene,ref Vec a,ref Vec b,float radius,ref Vec direction,float max,int mask,int trigger);
    private static CapsuleAllDelegate CapsuleAllOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate byte BoxSingleDelegate(ref int scene,ref Vec center,ref Vec half,ref Vec direction,ref Quat rotation,float max,out Hit hit,int mask,int trigger);
    private static BoxSingleDelegate BoxSingleOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int BoxManyDelegate(ref int scene,ref Vec center,ref Vec half,ref Vec direction,IntPtr array,ref Quat rotation,float max,int mask,int trigger);
    private static BoxManyDelegate BoxManyOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr BoxAllDelegate(ref int scene,ref Vec center,ref Vec half,ref Vec direction,ref Quat rotation,float max,int mask,int trigger);
    private static BoxAllDelegate BoxAllOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int OverlapCapsuleManyDelegate(ref int scene,ref Vec a,ref Vec b,float radius,IntPtr array,int mask,int trigger);
    private static OverlapCapsuleManyDelegate OverlapCapsuleManyOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr OverlapCapsuleAllDelegate(ref int scene,ref Vec a,ref Vec b,float radius,int mask,int trigger);
    private static OverlapCapsuleAllDelegate OverlapCapsuleAllOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int OverlapBoxManyDelegate(ref int scene,ref Vec center,ref Vec half,IntPtr array,ref Quat rotation,int mask,int trigger);
    private static OverlapBoxManyDelegate OverlapBoxManyOriginal=null!;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr OverlapBoxAllDelegate(ref int scene,ref Vec center,ref Vec half,ref Quat rotation,int mask,int trigger);
    private static OverlapBoxAllDelegate OverlapBoxAllOriginal=null!;
    private static void InstallFallbacks()
    {
        SphereSingleOriginal=Install<SphereSingleDelegate>("UnityEngine.PhysicsScene::Query_SphereCast_Injected",SphereSingleCallback);
        SphereManyOriginal=Install<SphereManyDelegate>("UnityEngine.PhysicsScene::Internal_SphereCastNonAlloc_Injected",SphereManyCallback);
        SphereAllOriginal=Install<SphereAllDelegate>("UnityEngine.Physics::Query_SphereCastAll_Injected",SphereAllCallback);
        CapsuleSingleOriginal=Install<CapsuleSingleDelegate>("UnityEngine.PhysicsScene::Query_CapsuleCast_Injected",CapsuleSingleCallback);
        CapsuleManyOriginal=Install<CapsuleManyDelegate>("UnityEngine.PhysicsScene::Internal_CapsuleCastNonAlloc_Injected",CapsuleManyCallback);
        CapsuleAllOriginal=Install<CapsuleAllDelegate>("UnityEngine.Physics::Query_CapsuleCastAll_Injected",CapsuleAllCallback);
        BoxSingleOriginal=Install<BoxSingleDelegate>("UnityEngine.PhysicsScene::Query_BoxCast_Injected",BoxSingleCallback);
        BoxManyOriginal=Install<BoxManyDelegate>("UnityEngine.PhysicsScene::Internal_BoxCastNonAlloc_Injected",BoxManyCallback);
        BoxAllOriginal=Install<BoxAllDelegate>("UnityEngine.Physics::Internal_BoxCastAll_Injected",BoxAllCallback);
        OverlapCapsuleManyOriginal=Install<OverlapCapsuleManyDelegate>("UnityEngine.PhysicsScene::OverlapCapsuleNonAlloc_Internal_Injected",OverlapCapsuleManyCallback);
        OverlapCapsuleAllOriginal=Install<OverlapCapsuleAllDelegate>("UnityEngine.Physics::OverlapCapsule_Internal_Injected",OverlapCapsuleAllCallback);
        OverlapBoxManyOriginal=Install<OverlapBoxManyDelegate>("UnityEngine.PhysicsScene::OverlapBoxNonAlloc_Internal_Injected",OverlapBoxManyCallback);
        OverlapBoxAllOriginal=Install<OverlapBoxAllDelegate>("UnityEngine.Physics::OverlapBox_Internal_Injected",OverlapBoxAllCallback);
    }
    private static unsafe bool HasHit(IntPtr array,int count){for(int i=0;i<count;i++)if(ArmorMotionBatch.Physical(Hits(array)[i].Collider,out _))return true;return false;}
    private static unsafe bool HasObject(IntPtr array,int count){for(int i=0;i<count;i++)if(ArmorMotionBatch.Physical(Objects(array)[i],out _))return true;return false;}
    private static byte SphereSingleCallback(ref int scene,ref Vec origin,float radius,ref Vec direction,float max,out Hit hit,int mask,int trigger)
    {
var result=SphereSingleOriginal(ref scene, ref origin, radius, ref direction, max, out hit, mask, trigger);if(!Used)return result;
        try{if(!(result!=0&&ArmorMotionBatch.Physical(hit.Collider,out _)))return result;ArmorMotionBatch.RestoreAll("unsupported SphereSingle query");}
        catch(Exception error){Error(error);}
        return SphereSingleOriginal(ref scene, ref origin, radius, ref direction, max, out hit, mask, trigger);
    }
    private static int SphereManyCallback(ref int scene,ref Vec origin,float radius,ref Vec direction,IntPtr array,float max,int mask,int trigger)
    {
        var result=SphereManyOriginal(ref scene, ref origin, radius, ref direction, array, max, mask, trigger);if(!Used)return result;
        try
        {
            bool hit=HasHit(array,result);
            if(!hit&&result>0&&result==Length(array)&&(mask&ArmorMotionBatch.ActiveLayerMask)!=0)
            {
                IntPtr allData=SphereAllOriginal(ref scene,ref origin,radius,ref direction,max,mask,trigger);
                using var allRoot=new NativeRoot(allData);
                hit=HasHit(allData,Length(allData));
            }
            if(!hit)return result;
            ArmorMotionBatch.RestoreAll("unsupported SphereMany query");
        }
        catch(Exception error){Error(error);}
        return SphereManyOriginal(ref scene, ref origin, radius, ref direction, array, max, mask, trigger);
    }
    private static IntPtr SphereAllCallback(ref int scene,ref Vec origin,float radius,ref Vec direction,float max,int mask,int trigger)
    {
        var result=SphereAllOriginal(ref scene, ref origin, radius, ref direction, max, mask, trigger);if(!Used)return result;
        using var root=new NativeRoot(result);
        try{if(!(HasHit(result,Length(result))))return result;ArmorMotionBatch.RestoreAll("unsupported SphereAll query");}
        catch(Exception error){Error(error);}
        return SphereAllOriginal(ref scene, ref origin, radius, ref direction, max, mask, trigger);
    }
    private static byte CapsuleSingleCallback(ref int scene,ref Vec a,ref Vec b,float radius,ref Vec direction,float max,out Hit hit,int mask,int trigger)
    {
        var result=CapsuleSingleOriginal(ref scene, ref a, ref b, radius, ref direction, max, out hit, mask, trigger);if(!Used)return result;
        try{if(!(result!=0&&ArmorMotionBatch.Physical(hit.Collider,out _)))return result;ArmorMotionBatch.RestoreAll("unsupported CapsuleSingle query");}
        catch(Exception error){Error(error);}
        return CapsuleSingleOriginal(ref scene, ref a, ref b, radius, ref direction, max, out hit, mask, trigger);
    }
    private static int CapsuleManyCallback(ref int scene,ref Vec a,ref Vec b,float radius,ref Vec direction,IntPtr array,float max,int mask,int trigger)
    {
        var result=CapsuleManyOriginal(ref scene, ref a, ref b, radius, ref direction, array, max, mask, trigger);if(!Used)return result;
        try
        {
            bool hit=HasHit(array,result);
            if(!hit&&result>0&&result==Length(array)&&(mask&ArmorMotionBatch.ActiveLayerMask)!=0)
            {
                IntPtr allData=CapsuleAllOriginal(ref scene,ref a,ref b,radius,ref direction,max,mask,trigger);
                using var allRoot=new NativeRoot(allData);
                hit=HasHit(allData,Length(allData));
            }
            if(!hit)return result;
            ArmorMotionBatch.RestoreAll("unsupported CapsuleMany query");
        }
        catch(Exception error){Error(error);}
        return CapsuleManyOriginal(ref scene, ref a, ref b, radius, ref direction, array, max, mask, trigger);
    }
    private static IntPtr CapsuleAllCallback(ref int scene,ref Vec a,ref Vec b,float radius,ref Vec direction,float max,int mask,int trigger)
    {
        var result=CapsuleAllOriginal(ref scene, ref a, ref b, radius, ref direction, max, mask, trigger);if(!Used)return result;
        using var root=new NativeRoot(result);
        try{if(!(HasHit(result,Length(result))))return result;ArmorMotionBatch.RestoreAll("unsupported CapsuleAll query");}
        catch(Exception error){Error(error);}
        return CapsuleAllOriginal(ref scene, ref a, ref b, radius, ref direction, max, mask, trigger);
    }
    private static byte BoxSingleCallback(ref int scene,ref Vec center,ref Vec half,ref Vec direction,ref Quat rotation,float max,out Hit hit,int mask,int trigger)
    {
        var result=BoxSingleOriginal(ref scene, ref center, ref half, ref direction, ref rotation, max, out hit, mask, trigger);if(!Used)return result;
        try{if(!(result!=0&&ArmorMotionBatch.Physical(hit.Collider,out _)))return result;ArmorMotionBatch.RestoreAll("unsupported BoxSingle query");}
        catch(Exception error){Error(error);}
        return BoxSingleOriginal(ref scene, ref center, ref half, ref direction, ref rotation, max, out hit, mask, trigger);
    }
    private static int BoxManyCallback(ref int scene,ref Vec center,ref Vec half,ref Vec direction,IntPtr array,ref Quat rotation,float max,int mask,int trigger)
    {
        var result=BoxManyOriginal(ref scene, ref center, ref half, ref direction, array, ref rotation, max, mask, trigger);if(!Used)return result;
        try
        {
            bool hit=HasHit(array,result);
            if(!hit&&result>0&&result==Length(array)&&(mask&ArmorMotionBatch.ActiveLayerMask)!=0)
            {
                IntPtr allData=BoxAllOriginal(ref scene,ref center,ref half,ref direction,ref rotation,max,mask,trigger);
                using var allRoot=new NativeRoot(allData);
                hit=HasHit(allData,Length(allData));
            }
            if(!hit)return result;
            ArmorMotionBatch.RestoreAll("unsupported BoxMany query");
        }
        catch(Exception error){Error(error);}
        return BoxManyOriginal(ref scene, ref center, ref half, ref direction, array, ref rotation, max, mask, trigger);
    }
    private static IntPtr BoxAllCallback(ref int scene,ref Vec center,ref Vec half,ref Vec direction,ref Quat rotation,float max,int mask,int trigger)
    {
        var result=BoxAllOriginal(ref scene, ref center, ref half, ref direction, ref rotation, max, mask, trigger);if(!Used)return result;
        using var root=new NativeRoot(result);
        try{if(!(HasHit(result,Length(result))))return result;ArmorMotionBatch.RestoreAll("unsupported BoxAll query");}
        catch(Exception error){Error(error);}
        return BoxAllOriginal(ref scene, ref center, ref half, ref direction, ref rotation, max, mask, trigger);
    }
    private static int OverlapBoxManyCallback(ref int scene,ref Vec center,ref Vec half,IntPtr array,ref Quat rotation,int mask,int trigger)
    {
        var result=OverlapBoxManyOriginal(ref scene, ref center, ref half, array, ref rotation, mask, trigger);if(!Used)return result;
        try
        {
            bool hit=HasObject(array,result);
            if(!hit&&result>0&&result==Length(array)&&(mask&ArmorMotionBatch.ActiveLayerMask)!=0)
            {
                IntPtr allData=OverlapBoxAllOriginal(ref scene,ref center,ref half,ref rotation,mask,trigger);
                using var allRoot=new NativeRoot(allData);
                hit=HasObject(allData,Length(allData));
            }
            if(!hit)return result;
            ArmorMotionBatch.RestoreAll("unsupported OverlapBoxMany query");
        }
        catch(Exception error){Error(error);}
        return OverlapBoxManyOriginal(ref scene, ref center, ref half, array, ref rotation, mask, trigger);
    }
    private static IntPtr OverlapBoxAllCallback(ref int scene,ref Vec center,ref Vec half,ref Quat rotation,int mask,int trigger)
    {
        var result=OverlapBoxAllOriginal(ref scene, ref center, ref half, ref rotation, mask, trigger);if(!Used)return result;
        using var root=new NativeRoot(result);
        try{if(!(HasObject(result,Length(result))))return result;ArmorMotionBatch.RestoreAll("unsupported OverlapBoxAll query");}
        catch(Exception error){Error(error);}
        return OverlapBoxAllOriginal(ref scene, ref center, ref half, ref rotation, mask, trigger);
    }
}
