using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ERRFO;

// Named, readonly Unity icalls. No RVA, writes, shared hasChanged flags or
// cross-operation snapshots. Callers retain their existing lifetime checks.
internal static unsafe partial class MotionPoseNative
{
    private static delegate* unmanaged[Cdecl]<IntPtr,IntPtr> parentPtr;
    private static delegate* unmanaged[Cdecl]<IntPtr,byte> activePtr;
    private static delegate* unmanaged[Cdecl]<IntPtr,out Matrix4x4,void> worldPtr,inversePtr;
    private static delegate* unmanaged[Cdecl]<IntPtr,out Scene,void> scenePtr;
    private static bool sceneReady;
    internal static bool SceneReady=>scenePtr!=null&&sceneReady;
    internal static bool SceneContract(Type gameObject,Type sceneType)
        =>sceneType.IsValueType&&Marshal.SizeOf(sceneType)==4
            &&sceneType.GetFields(Flags).Length==1&&sceneType.GetFields(Flags)[0].FieldType==typeof(int)
            &&gameObject.GetMethod("get_scene_Injected",Flags,null,new[]{sceneType.MakeByRefType()},null) is {} method
            &&!method.IsStatic&&method.ReturnType==typeof(void);
    private static bool initialized;
    private static int verified;
    internal static int Failures {get;private set;}
    internal static string Status {get;private set;}="not-initialized";
    internal static int VerifiedMask=>verified;
    internal static bool ParentReady=>parentPtr!=null;
    internal static bool ActiveReady=>activePtr!=null;
    internal static bool MatrixReady=>worldPtr!=null&&inversePtr!=null;
    private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly;
    internal static bool Contract(Type transform,Type gameObject,Type matrix)
    {
        bool Match(Type type,string name,Type result,params Type[] args)
            =>type.GetMethod(name,Flags,null,args,null) is {} method&&!method.IsStatic&&method.ReturnType==result;
        return Match(transform,"GetParent",transform)
            &&Match(gameObject,"get_activeInHierarchy",typeof(bool))
            &&Match(transform,"get_localToWorldMatrix_Injected",typeof(void),matrix.MakeByRefType())
            &&Match(transform,"get_worldToLocalMatrix_Injected",typeof(void),matrix.MakeByRefType());
    }
    private static IntPtr Resolve(string name)
    {
        var ptr=IL2CPP.il2cpp_resolve_icall(name);
        if(ptr==IntPtr.Zero)throw new MissingMethodException(name);
        return ptr;
    }
    internal static void Initialize()
    {
        if(initialized)return;initialized=true;
        try
        {
            if(!OperatingSystem.IsWindows()||IntPtr.Size!=8||Marshal.SizeOf<Matrix4x4>()!=64
                ||!Contract(typeof(Transform),typeof(GameObject),typeof(Matrix4x4)))
            {Status="metadata-contract-unavailable; generated getters retained";return;}
            parentPtr=(delegate* unmanaged[Cdecl]<IntPtr,IntPtr>)Resolve("UnityEngine.Transform::GetParent");
            activePtr=(delegate* unmanaged[Cdecl]<IntPtr,byte>)Resolve("UnityEngine.GameObject::get_activeInHierarchy");
            worldPtr=(delegate* unmanaged[Cdecl]<IntPtr,out Matrix4x4,void>)Resolve("UnityEngine.Transform::get_localToWorldMatrix_Injected");
            inversePtr=(delegate* unmanaged[Cdecl]<IntPtr,out Matrix4x4,void>)Resolve("UnityEngine.Transform::get_worldToLocalMatrix_Injected");
            Status="resolved; first live read checks each route against generated getter";
            // Optional route: a changed Scene layout must not disable existing
            // parent/matrix routes. No binary hash or hard-coded RVA.
            try {if(SceneContract(typeof(GameObject),typeof(Scene))){var sp=IL2CPP.il2cpp_resolve_icall("UnityEngine.GameObject::get_scene_Injected");if(sp!=IntPtr.Zero){scenePtr=(delegate* unmanaged[Cdecl]<IntPtr,out Scene,void>)sp;sceneReady=true;}}}
            catch {scenePtr=null;sceneReady=false;Failures++;}
            InitializePoseReads();
        }
        catch(Exception error)
        {
            parentPtr=null;activePtr=null;worldPtr=null;inversePtr=null;Failures++;Status="named-icall-unavailable; generated getters retained";
            try{Compatibility.Report("VehicleMotionFrames","readonly pose icalls","NATIVE_RETAINED",error.GetType().Name);}catch{}
        }
    }
    private static void Reject(int bit,string reason)
    {
        verified&=~bit;
        Failures++;Status="route rejected: "+bit+" "+reason;
        if(bit==1)parentPtr=null;else if(bit==2)activePtr=null;else if(bit==4)worldPtr=null;else if(bit==8)inversePtr=null;else if(bit==16){scenePtr=null;sceneReady=false;}
        else if(bit==32)localPosePtr=null;else if(bit==64)worldPosePtr=null;else if(bit==128)scalePtr=null;else if(bit==256)selfActivePtr=null;
        try{Compatibility.Report("VehicleMotionFrames","readonly pose icall "+bit,"NATIVE_RETAINED",reason);}catch{}
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Scene SceneOf(GameObject source,IntPtr id=default)
    {
        var fn=scenePtr;
        if((verified&16)!=0&&fn!=null&&id!=IntPtr.Zero)
        {fn(id,out var value);GC.KeepAlive(source);return value;}
        return SceneOfSlow(source,id);
    }
    private static Scene SceneOfSlow(GameObject source,IntPtr id)
    {
        var fn=scenePtr;
        if(fn!=null)
        {
            try
            {
                fn(id==IntPtr.Zero?source.Pointer:id,out var value);
                GC.KeepAlive(source);
                if((verified&16)==0)
                {
                    var original=source.scene;
                    if(value.handle!=original.handle){Reject(16,"first-read scene mismatch");return original;}
                    verified|=16;
                }
                return value;
            }
            catch(Exception error){Reject(16,error.GetType().Name);}
        }
        return source.scene;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IntPtr Parent(Transform source,IntPtr id)
    {
        var fn=parentPtr;
        if((verified&1)!=0&&fn!=null&&id!=IntPtr.Zero)
        {var value=fn(id);GC.KeepAlive(source);return value;}
        return ParentSlow(source,id);
    }
    private static IntPtr ParentSlow(Transform source,IntPtr id)
    {
        var fn=parentPtr;
        if(fn!=null&&id!=IntPtr.Zero)
        {
            try
            {
                var value=fn(id);
                GC.KeepAlive(source);
                if((verified&1)==0)
                {
                    var original=source.parent?.Pointer??IntPtr.Zero;
                    if(value!=original){Reject(1,"first-read parent mismatch");return original;}
                    verified|=1;
                }
                return value;
            }
            catch(Exception error){Reject(1,error.GetType().Name);}
        }
        return source.parent?.Pointer??IntPtr.Zero;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Active(GameObject source,IntPtr id)
    {
        var fn=activePtr;
        if((verified&2)!=0&&fn!=null&&id!=IntPtr.Zero)
        {bool value=fn(id)!=0;GC.KeepAlive(source);return value;}
        return ActiveSlow(source,id);
    }
    private static bool ActiveSlow(GameObject source,IntPtr id)
    {
        var fn=activePtr;
        if(fn!=null&&id!=IntPtr.Zero)
        {
            try
            {
                bool value=fn(id)!=0;
                GC.KeepAlive(source);
                if((verified&2)==0)
                {
                    bool original=source.activeInHierarchy;
                    if(value!=original){Reject(2,"first-read activity mismatch");return original;}
                    verified|=2;
                }
                return value;
            }
            catch(Exception error){Reject(2,error.GetType().Name);}
        }
        return source.activeInHierarchy;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Matrix4x4 Matrix(Transform source,IntPtr id,bool invert)
    {
        var fn=invert?inversePtr:worldPtr;int bit=invert?8:4;
        if((verified&bit)!=0&&fn!=null&&id!=IntPtr.Zero)
        {fn(id,out var value);GC.KeepAlive(source);return value;}
        return MatrixSlow(source,id,invert);
    }
    private static Matrix4x4 MatrixSlow(Transform source,IntPtr id,bool invert)
    {
        var fn=invert?inversePtr:worldPtr;int bit=invert?8:4;
        if(fn!=null&&id!=IntPtr.Zero)
        {
            try
            {
                fn(id,out var value);
                GC.KeepAlive(source);
                if((verified&bit)==0)
                {
                    var original=invert?source.worldToLocalMatrix:source.localToWorldMatrix;
                    if(!MotionFrameMath.Near(value,original)){Reject(bit,"first-read matrix mismatch");return original;}
                    verified|=bit;
                }
                return value;
            }
            catch(Exception error){Reject(bit,error.GetType().Name);}
        }
        return invert?source.worldToLocalMatrix:source.localToWorldMatrix;
    }
}
