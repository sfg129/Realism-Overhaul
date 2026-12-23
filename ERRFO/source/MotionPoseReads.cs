using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

internal static unsafe partial class MotionPoseNative
{
    private static delegate* unmanaged[Cdecl]<IntPtr,out Vector3,out Quaternion,void> localPosePtr,worldPosePtr;
    private static delegate* unmanaged[Cdecl]<IntPtr,out Vector3,void> scalePtr;
    private static delegate* unmanaged[Cdecl]<IntPtr,byte> selfActivePtr;

    private static IntPtr OptionalPtr(Type owner,string name,Type result,params Type[] args)
    {
        try
        {
            var method=owner.GetMethod(name,Flags,null,args,null);
            if(method==null||method.IsStatic||method.ReturnType!=result)return IntPtr.Zero;
            return IL2CPP.il2cpp_resolve_icall(owner.FullName+"::"+name);
        }
        catch {Failures++;return IntPtr.Zero;}
    }

    private static void InitializePoseReads()
    {
        try
        {
            selfActivePtr=(delegate* unmanaged[Cdecl]<IntPtr,byte>)OptionalPtr(typeof(GameObject),"get_activeSelf",typeof(bool));
            if(Marshal.SizeOf<Vector3>()!=12||Marshal.SizeOf<Quaternion>()!=16)return;
            var vector=typeof(Vector3).MakeByRefType();
            var rotation=typeof(Quaternion).MakeByRefType();
            localPosePtr=(delegate* unmanaged[Cdecl]<IntPtr,out Vector3,out Quaternion,void>)OptionalPtr(typeof(Transform),"GetLocalPositionAndRotation",typeof(void),vector,rotation);
            worldPosePtr=(delegate* unmanaged[Cdecl]<IntPtr,out Vector3,out Quaternion,void>)OptionalPtr(typeof(Transform),"GetPositionAndRotation",typeof(void),vector,rotation);
            scalePtr=(delegate* unmanaged[Cdecl]<IntPtr,out Vector3,void>)OptionalPtr(typeof(Transform),"get_localScale_Injected",typeof(void),vector);
        }
        catch {Failures++;}
    }

    // Only existing live frame/pose owners supply the IDs. A rejected route
    // always returns the generated getter result, including on its first read.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Pose(Transform source,IntPtr id,bool local,out Vector3 p,out Quaternion q)
    {
        var fn=local?localPosePtr:worldPosePtr;
        int bit=local?32:64;
        if((verified&bit)!=0&&fn!=null&&id!=IntPtr.Zero)
        {fn(id,out p,out q);GC.KeepAlive(source);return;}
        PoseSlow(source,id,local,out p,out q);
    }

    private static void PoseSlow(Transform source,IntPtr id,bool local,out Vector3 p,out Quaternion q)
    {
        var fn=local?localPosePtr:worldPosePtr;
        int bit=local?32:64;
        if(fn!=null&&id!=IntPtr.Zero)
        {
            try
            {
                fn(id,out p,out q);
                GC.KeepAlive(source);
                if((verified&bit)!=0)return;
                var a=p;var b=q;
                if(local)source.GetLocalPositionAndRotation(out p,out q);
                else source.GetPositionAndRotation(out p,out q);
                if(a.x!=p.x||a.y!=p.y||a.z!=p.z||b.x!=q.x||b.y!=q.y||b.z!=q.z||b.w!=q.w)
                    Reject(bit,"first pose mismatch");
                else verified|=bit;
                return;
            }
            catch(Exception e){Reject(bit,e.GetType().Name);}
        }
        if(local)source.GetLocalPositionAndRotation(out p,out q);
        else source.GetPositionAndRotation(out p,out q);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector3 Scale(Transform source,IntPtr id)
    {
        var fn=scalePtr;
        if((verified&128)!=0&&fn!=null&&id!=IntPtr.Zero)
        {fn(id,out var v);GC.KeepAlive(source);return v;}
        return ScaleSlow(source,id);
    }

    private static Vector3 ScaleSlow(Transform source,IntPtr id)
    {
        var fn=scalePtr;
        if(fn!=null&&id!=IntPtr.Zero)
        {
            try
            {
                fn(id,out var v);
                GC.KeepAlive(source);
                if((verified&128)!=0)return v;
                var o=source.localScale;
                if(o.x!=v.x||o.y!=v.y||o.z!=v.z)Reject(128,"first scale mismatch");
                else verified|=128;
                return o;
            }
            catch(Exception e){Reject(128,e.GetType().Name);}
        }
        return source.localScale;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SelfActive(GameObject source,IntPtr id)
    {
        var fn=selfActivePtr;
        if((verified&256)!=0&&fn!=null&&id!=IntPtr.Zero)
        {bool v=fn(id)!=0;GC.KeepAlive(source);return v;}
        return SelfActiveSlow(source,id);
    }

    private static bool SelfActiveSlow(GameObject source,IntPtr id)
    {
        var fn=selfActivePtr;
        if(fn!=null&&id!=IntPtr.Zero)
        {
            try
            {
                bool v=fn(id)!=0;
                GC.KeepAlive(source);
                if((verified&256)!=0)return v;
                bool o=source.activeSelf;
                if(o!=v)Reject(256,"first activeSelf mismatch");
                else verified|=256;
                return o;
            }
            catch(Exception e){Reject(256,e.GetType().Name);}
        }
        return source.activeSelf;
    }
}
