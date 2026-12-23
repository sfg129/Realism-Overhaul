using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace ERRFOArmorViewer;

// HarmonySupport cannot marshal ref to boxed ValueType proxies: native URP
// supplies unboxed storage, which that path mistakes for an object pointer.
// Keep the exact native ABI and box only a read-only inspection copy AFTER
// original rendering. Never patch Setup or write back to live RenderingData.
internal static class UrpRenderBridge
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NativePass(IntPtr self,ScriptableRenderContext context,IntPtr renderingData,IntPtr methodInfo);
    private static readonly NativePass transparentCallback=Transparent,finalCallback=Final;
    private static NativePass? transparentOriginal,finalOriginal;
    // Original entry points are callable only once the corresponding detours
    // have been undone. A late entrant then needs no retired trampoline.
    private static NativePass? transparentEntry,finalEntry;
    private static INativeDetour? transparentDetour,finalDetour;
    private static int cameraFieldOffset=-1;
    private static bool cameraFieldProbed;
    private static readonly object gate=new();
    private static int inFlight;
    private static bool retiring;
    internal static RenderAssets? Active;
    internal static void Install(RenderAssets owner)
    {
        lock(gate)InstallCore(owner);
    }
    private static void InstallCore(RenderAssets owner)
    {
        if(retiring||Active!=null)throw new InvalidOperationException("Viewer URP bridge already active");
        if(!OperatingSystem.IsWindows()||IntPtr.Size!=8||Marshal.SizeOf<ScriptableRenderContext>()!=8)
            throw new NotSupportedException("Viewer URP bridge requires Windows x64 render-context ABI");
        cameraFieldOffset=-1;cameraFieldProbed=false;
        Active=owner;
        try
        {
            var transparent=NativePointer(typeof(DrawObjectsPass));
            var final=NativePointer(typeof(FinalBlitPass));
            if(transparent==final)throw new InvalidOperationException("URP pass addresses unexpectedly shared");
            transparentEntry=Marshal.GetDelegateForFunctionPointer<NativePass>(transparent);
            finalEntry=Marshal.GetDelegateForFunctionPointer<NativePass>(final);
            transparentDetour=INativeDetour.CreateAndApply(transparent,transparentCallback,out transparentOriginal);
            finalDetour=INativeDetour.CreateAndApply(final,finalCallback,out finalOriginal);
            Plugin.Instance.Log.LogInfo("ARMOR VIEWER URP READY: native ABI; original RenderingData storage untouched; no Setup hook; camera depth option restored on close.");
        }
        catch{Remove(owner);throw;}
    }
    private static unsafe IntPtr NativePointer(Type type)
    {
        RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        var method=AccessTools.DeclaredMethod(type,"Execute")??throw new MissingMethodException(type.FullName,"Execute");
        var p=method.GetParameters();
        if(method.ReturnType!=typeof(void)||p.Length!=2||p[0].ParameterType!=typeof(ScriptableRenderContext)
            ||p[1].ParameterType!=typeof(RenderingData).MakeByRefType())
            throw new NotSupportedException("URP pass signature changed: "+type.FullName);
        var field=Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method)
            ??throw new MissingFieldException("URP native pass metadata missing");
        var info=(IntPtr)field.GetValue(null)!;
        if(info==IntPtr.Zero||!IL2CPP.il2cpp_type_is_byref(IL2CPP.il2cpp_method_get_param(info,1))
            ||!IL2CPP.il2cpp_class_is_valuetype(Il2CppClassPointerStore<RenderingData>.NativeClassPtr))
            throw new NotSupportedException("URP native RenderingData ABI changed");
        var pointer=UnityVersionHandler.Wrap((Il2CppMethodInfo*)info).MethodPointer;
        if(pointer==IntPtr.Zero)throw new MissingMethodException("URP native pass address missing");
        return pointer;
    }
    private static void Transparent(IntPtr self,ScriptableRenderContext context,IntPtr data,IntPtr method)
    {
        Invoke(false,self,context,data,method);
    }
    private static void Final(IntPtr self,ScriptableRenderContext context,IntPtr data,IntPtr method)
    {
        Invoke(true,self,context,data,method);
    }
    private static void Invoke(bool final,IntPtr self,ScriptableRenderContext context,IntPtr data,IntPtr method)
    {
        System.Threading.Interlocked.Increment(ref inFlight);
        try
        {
            NativePass original;
            lock(gate)original=(final?(finalOriginal??finalEntry):(transparentOriginal??transparentEntry))!;
            original(self,context,data,method);
            lock(gate)
            {
                var owner=Active;if(owner==null||!owner.Prepared)return;
                try{if(final||!new DrawObjectsPass(self).m_IsOpaque)Observe(owner,context,data,final);}
                catch(Exception e){owner.RenderFailed(e);}
            }
        }
        finally
        {
            if(System.Threading.Interlocked.Decrement(ref inFlight)==0)
                lock(gate)TryRetire();
        }
    }
    private static void ProbeCameraOffset(IntPtr storage,IntPtr expectedCamera)
    {
        cameraFieldProbed=true;
        if(expectedCamera==IntPtr.Zero)return;
        try
        {
            IntPtr rdClass=Il2CppClassPointerStore<RenderingData>.NativeClassPtr;
            IntPtr cdClass=Il2CppClassPointerStore<CameraData>.NativeClassPtr;
            if(rdClass==IntPtr.Zero||cdClass==IntPtr.Zero)return;
            IntPtr f1=IL2CPP.il2cpp_class_get_field_from_name(rdClass,"cameraData");
            IntPtr f2=IL2CPP.il2cpp_class_get_field_from_name(cdClass,"camera");
            if(f1==IntPtr.Zero||f2==IntPtr.Zero)return;
            int header=2*IntPtr.Size;
            int off1=(int)IL2CPP.il2cpp_field_get_offset(f1)-header;
            int off2=(int)IL2CPP.il2cpp_field_get_offset(f2)-header;
            int total=off1+off2;
            if(off1>=0&&off2>=0&&total>=0&&total<4096&&Marshal.ReadIntPtr(storage,total)==expectedCamera)
                cameraFieldOffset=total;
        }
        catch{cameraFieldOffset=-1;}
    }
    private static void Observe(RenderAssets owner,ScriptableRenderContext context,IntPtr storage,bool final)
    {
        if(storage==IntPtr.Zero)throw new InvalidDataException("URP RenderingData storage missing");
        IntPtr wantedCam=owner.TargetCameraPtr;
        if(wantedCam==IntPtr.Zero)return;
        if(cameraFieldOffset>=0&&Marshal.ReadIntPtr(storage,cameraFieldOffset)!=wantedCam)return;
        // Boxing copies field values, including references. Never construct an
        // object wrapper over unboxed storage or copy the box back to URP.
        var boxed=IL2CPP.il2cpp_value_box(Il2CppClassPointerStore<RenderingData>.NativeClassPtr,storage);
        if(boxed==IntPtr.Zero)throw new InvalidDataException("URP RenderingData inspection copy failed");
        var rendering=new RenderingData(boxed);
        if(!cameraFieldProbed)
        {
            var cam=rendering.cameraData.camera;
            if(cam!=null)ProbeCameraOffset(storage,cam.Pointer);
        }
        owner.RecordUrp(context,rendering,final);
    }
    internal static void Remove(RenderAssets owner)
    {
        lock(gate)
        {
            if(!ReferenceEquals(Active,owner))return;
            Active=null;retiring=true;
            cameraFieldOffset=-1;cameraFieldProbed=false;
            TryRetire();
        }
    }
    private static void TryRetire()
    {
        if(!retiring||System.Threading.Volatile.Read(ref inFlight)!=0)return;
        try
        {
            if(finalDetour?.IsApplied==true)finalDetour.Undo();
            if(transparentDetour?.IsApplied==true)transparentDetour.Undo();
            if(System.Threading.Volatile.Read(ref inFlight)!=0)return;
            finalOriginal=null;transparentOriginal=null;
            finalDetour?.Dispose();finalDetour=null;
            transparentDetour?.Dispose();transparentDetour=null;
            retiring=false;
        }
        catch(Exception error)
        {
            // Keep the managed roots if the native detour could still be live.
            Plugin.Instance.Log.LogError("Viewer URP detach failed; bridge disabled: "+error);
        }
    }
}
