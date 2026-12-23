using System.Reflection;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace ERRFO;

// Restricted to motion components. The ID is the IL2CPP object, never its
// Unity native peer. Only pass IDs captured alongside a retained wrapper.
// Unity can clear the peer during a step, so always read the live field.
internal static unsafe class MotionObjectLife
{
    private static IntPtr field;
    private static int candidateOffset,verifiedOffset;
    private static bool verified;
    private static PropertyInfo? property;
    internal static void Initialize()
    {
        verified=false;
        field=IntPtr.Zero;
        candidateOffset=0;
        verifiedOffset=0;
        try
        {
            const BindingFlags flags=BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic;
            const string name="m_CachedPtr";
            var owner=Il2CppClassPointerStore<UObject>.NativeClassPtr;
            property=typeof(UObject).GetProperty(name,flags|BindingFlags.Instance);
            if(owner==IntPtr.Zero||property?.PropertyType!=typeof(IntPtr)||
               typeof(UObject).GetField("NativeFieldInfoPtr_"+name,flags|BindingFlags.Static)?.GetValue(null) is not IntPtr f||
               f==IntPtr.Zero||f!=IL2CPP.il2cpp_class_get_field_from_name(owner,name)||
               IL2CPP.il2cpp_field_get_parent(f)!=owner||(IL2CPP.il2cpp_field_get_flags(f)&0x10)!=0)
                throw new MissingFieldException(name);
            var type=IL2CPP.il2cpp_field_get_type(f);
            if(type==IntPtr.Zero||IL2CPP.il2cpp_type_get_type(type) is not (24 or 17))
                throw new InvalidDataException("Unexpected peer type");
            var cls=IL2CPP.il2cpp_class_from_type(type);
            uint align=0;
            if(cls==IntPtr.Zero||IL2CPP.il2cpp_class_value_size(cls,ref align)!=IntPtr.Size)
                throw new InvalidDataException("Unexpected peer size");
            uint off=IL2CPP.il2cpp_field_get_offset(f);
            if(off>=(uint)IntPtr.Size&&off<=64u)candidateOffset=(int)off;
            field=f;
        }
        catch(Exception e){Reject(e);}
    }

    private static void Reject(Exception e)
    {
        field=IntPtr.Zero;
        candidateOffset=0;
        verifiedOffset=0;
        Compatibility.Report(nameof(MotionObjectLife),"component lifetime","FALLBACK",e.GetType().Name+"; Unity null operator retained");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Live(Component? component,IntPtr id)
    {
        if(component is null)return false;
        int off=verifiedOffset;
        if(off!=0&&id!=IntPtr.Zero)
        {
            IntPtr peer=*(IntPtr*)((byte*)id+off);
            GC.KeepAlive(component);
            if(peer!=IntPtr.Zero)return true;
        }
        else if(field!=IntPtr.Zero&&id!=IntPtr.Zero&&Present(component,id))return true;
        // Zero, including destroyed peers, always goes through Unity.
        return component!=null;
    }

    private static bool Present(Component component,IntPtr id)
    {
        try
        {
            IntPtr peer=IntPtr.Zero;
            IL2CPP.il2cpp_field_get_value(id,field,&peer);
            if(!verified&&peer!=IntPtr.Zero)
            {
                if(component.Pointer!=id||component==null||property!.GetValue(component) is not IntPtr current||current!=peer)
                    throw new InvalidDataException("Component peer mismatch");
                if(candidateOffset!=0&&*(IntPtr*)((byte*)id+candidateOffset)==peer)
                    verifiedOffset=candidateOffset;
                verified=true;
                Compatibility.Report(nameof(MotionObjectLife),"component lifetime","APPLIED",
                    verifiedOffset!=0?$"live peer verified (direct offset {verifiedOffset}); zero uses Unity equality":"live peer verified; zero uses Unity equality");
            }
            return peer!=IntPtr.Zero;
        }
        catch(Exception e){Reject(e);return false;}
        finally{GC.KeepAlive(component);}
    }
}
