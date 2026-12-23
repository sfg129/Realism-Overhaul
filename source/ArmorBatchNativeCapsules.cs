using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
namespace ERRFO;

// Only overlaps: swept capsule casts still use the existing native fallback.
// The native query supplies all ordinary-world candidates and filtering. Expand
// each merged candidate into its distinct original colliders, using real faces.
internal static partial class ArmorBatchNative
{
    private static unsafe void ExpandCapsules(IntPtr data,int count,Vec a,Vec b,float radius,int trigger,List<IntPtr> output)
    {
        bool hasTrack=TrackQueryProxy.Active;
        for(int i=0;i<count;i++)
        {
            var pointer=Objects(data)[i];
            if(Used&&ArmorMotionBatch.Physical(pointer,out var group))ArmorMotionBatch.Capsule(group,a,b,radius,output);
            else if(hasTrack&&TrackQueryProxy.TryMapPtr(pointer,out var tp))
            {if(!TrackQueryProxy.ShouldIgnore(trigger,tp.VirtualTrigger))output.Add(tp.LogicalPtr);}
            else output.Add(pointer);
        }
    }
    private static unsafe int OverlapCapsuleManyCallback(ref int scene,ref Vec a,ref Vec b,float radius,IntPtr array,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        int count=OverlapCapsuleManyOriginal(ref scene,ref a,ref b,radius,array,mask,trigger);
        if(count==0||!MayUse(mask))return count;
        Work? scratch=null;
        try
        {
            int capacity=Length(array);
            bool batch=(Used&&HasObject(array,count))||TrackQueryProxy.HasAnyPtr(Objects(array),count);
            // A full native buffer can hide the merged collider entirely. Only
            // the conservative active-batch bounds gate allows skipping a retry.
            if(!batch&&(count<capacity||!Used||!ArmorMotionBatch.MayCapsule(a,b,radius,mask)))return count;
            scratch=Begin();
            IntPtr data=count==capacity?OverlapCapsuleAllOriginal(ref scene,ref a,ref b,radius,mask,trigger):array;
            using var root=new NativeRoot(count==capacity?data:IntPtr.Zero);
            int length=count==capacity?Length(data):count;
            ExpandCapsules(data,length,a,b,radius,trigger,scratch.Objects);
            int final=Math.Min(capacity,scratch.Objects.Count);
            for(int i=0;i<final;i++)Store(array,i,scratch.Objects[i]);
return final;
        }
        catch(Exception error)
        {
Error(error);
            return OverlapCapsuleManyOriginal(ref scene,ref a,ref b,radius,array,mask,trigger);
        }
        finally{if(scratch!=null)End();}
    }
    private static unsafe IntPtr OverlapCapsuleAllCallback(ref int scene,ref Vec a,ref Vec b,float radius,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        IntPtr result=OverlapCapsuleAllOriginal(ref scene,ref a,ref b,radius,mask,trigger);
        if(!MayUse(mask))return result;
        Work? scratch=null;
        try
        {
            using var root=new NativeRoot(result);
            int count=Length(result);if(!((Used&&HasObject(result,count))||TrackQueryProxy.HasAnyPtr(Objects(result),count)))return result;
            scratch=Begin();            ExpandCapsules(result,count,a,b,radius,trigger,scratch.Objects);
            if(scratch.Objects.Count==count)
            {
                for(int i=0;i<count;i++)Store(result,i,scratch.Objects[i]);
return KeepReturned(result,true);
            }
            // Allocating API callers must receive the exact logical length;
            // unused slots in a pooled array would change native enumeration.
            var array=new Il2CppReferenceArray<Collider>(scratch.Objects.Count);var pointer=array.Pointer;
            for(int i=0;i<scratch.Objects.Count;i++)Store(pointer,i,scratch.Objects[i]);
            KeepReturned(pointer,true);GC.KeepAlive(array);return pointer;
        }
        catch(Exception error)
        {
Error(error);
            return OverlapCapsuleAllOriginal(ref scene,ref a,ref b,radius,mask,trigger);
        }
        finally{if(scratch!=null)End();}
    }
}
