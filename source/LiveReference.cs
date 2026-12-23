using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
namespace ERRFO;

// Read only a validated IL2CPP reference field for an identity comparison.
// Never turn a saved address into a new wrapper. A new object always goes
// through the generated property, including after any metadata mismatch.
internal sealed unsafe class LiveReference<T,U> where T:Il2CppObjectBase where U:Il2CppObjectBase
{
    private readonly string name;
    private IntPtr field;
    private bool verified;
    internal LiveReference(string name)
    {
        this.name=name;
        try
        {
            const BindingFlags declared=BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic;
            var cls=Il2CppClassPointerStore<T>.NativeClassPtr;
            var expected=Il2CppClassPointerStore<U>.NativeClassPtr;
            if(cls==IntPtr.Zero||expected==IntPtr.Zero||
                typeof(T).GetProperty(name,declared|BindingFlags.Instance)?.PropertyType!=typeof(U)||
                typeof(T).GetField("NativeFieldInfoPtr_"+name,declared|BindingFlags.Static)?.GetValue(null) is not IntPtr id||
                id==IntPtr.Zero||IL2CPP.il2cpp_class_get_field_from_name(cls,name)!=id||
                IL2CPP.il2cpp_field_get_parent(id)!=cls||(IL2CPP.il2cpp_field_get_flags(id)&0x10)!=0)
                throw new MissingFieldException(name);
            var type=IL2CPP.il2cpp_field_get_type(id);
            if(type==IntPtr.Zero||IL2CPP.il2cpp_type_get_type(type)!=18||IL2CPP.il2cpp_class_from_type(type)!=expected)
                throw new InvalidDataException(name);
            field=id;
        }
        catch(Exception e){Disable(e);}
    }
    private void Disable(Exception e)
    {
        field=IntPtr.Zero;
        Compatibility.Report("LiveReference",typeof(T).Name+"."+name,"FALLBACK",e.GetType().Name+"; public getter");
    }
    internal bool Matches(T owner,U? held,Func<T,U?> getter)
    {
        if(held is null||!TryRead(owner,getter,out var raw)||raw==IntPtr.Zero)return false;
        try{return raw==held.Pointer;}
        catch(Exception e){Disable(e);return false;}
        finally{GC.KeepAlive(held);}
    }

    // An ID is for comparison with existing metadata only, not dereferencing.
    internal bool TryRead(T owner,Func<T,U?> getter,out IntPtr raw)
    {
        raw=IntPtr.Zero;
        if(field==IntPtr.Zero)return false;
        try
        {
            var id=owner.Pointer;
            if(id==IntPtr.Zero)return false;
            IntPtr value=IntPtr.Zero;
            IL2CPP.il2cpp_field_get_value(id,field,&value);
            if(!verified)
            {
                if(value==IntPtr.Zero)return false;
                if(getter(owner)?.Pointer!=value)throw new InvalidDataException(name);
                verified=true;
            }
            raw=value;
            return true;
        }
        catch(Exception e){Disable(e);return false;}
        finally{GC.KeepAlive(owner);}
    }
}
