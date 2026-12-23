using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SeatArray=Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Seats>;

namespace ERRFO;

// Never construct a wrapper from a field address. The ordinary getter acquires
// every new reference. Only reuse the already rooted wrapper on an identity hit.
internal static unsafe class LiveSeatFields
{
    private static IntPtr arrayField=Resolve<Vehicle,Seats>("seats",true);
    private static IntPtr unitField=Resolve<Seats,Soldier>("unitSet",false);
    private static bool arrayVerified,unitVerified;
    private static IntPtr Resolve<T,U>(string name,bool array) where T:Il2CppObjectBase where U:Il2CppObjectBase
    {
        try
        {
            var owner=Il2CppClassPointerStore<T>.NativeClassPtr;
            var expected=Il2CppClassPointerStore<U>.NativeClassPtr;
            var flags=BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic;
            if(owner==IntPtr.Zero||expected==IntPtr.Zero||
                typeof(T).GetProperty(name,flags|BindingFlags.Instance)?.PropertyType!=(array?typeof(SeatArray):typeof(U))||
                typeof(T).GetField("NativeFieldInfoPtr_"+name,flags|BindingFlags.Static)?.GetValue(null) is not IntPtr field||
                field==IntPtr.Zero||IL2CPP.il2cpp_class_get_field_from_name(owner,name)!=field||
                IL2CPP.il2cpp_field_get_parent(field)!=owner||(IL2CPP.il2cpp_field_get_flags(field)&0x10)!=0)
                throw new MissingFieldException(name);
            var type=IL2CPP.il2cpp_field_get_type(field);
            // SZARRAY and CLASS are reference fields. Never read a value type
            // into a pointer-sized slot even if the generated property matches.
            if(type==IntPtr.Zero||IL2CPP.il2cpp_type_get_type(type)!=(array?29:18))
                throw new InvalidDataException(name);
            var cls=IL2CPP.il2cpp_class_from_type(type);
            if(cls==IntPtr.Zero||(array?(IL2CPP.il2cpp_class_get_rank(cls)!=1||
                IL2CPP.il2cpp_class_get_element_class(cls)!=expected):cls!=expected))
                throw new InvalidDataException(name);
            return field;
        }
        catch(Exception e){Report(name,e);return IntPtr.Zero;}
    }
    private static void Report(string name,Exception e)
        =>Compatibility.Report(nameof(LiveSeatFields),name,"FALLBACK",e.GetType().Name+"; public getter");

    private static bool Matches(Il2CppObjectBase owner,Il2CppObjectBase? held,ref IntPtr field,ref bool verified,string name)
    {
        if(field==IntPtr.Zero||held is null)return false;
        try
        {
            var id=owner.Pointer;
            if(id==IntPtr.Zero)return false;
            IntPtr reference=IntPtr.Zero;
            IL2CPP.il2cpp_field_get_value(id,field,&reference);
            if(reference==IntPtr.Zero||reference!=held.Pointer)return false;
            if(!verified)
            {
                IntPtr check=owner is Vehicle v ? v.seats?.Pointer??IntPtr.Zero : ((Seats)owner).unitSet?.Pointer??IntPtr.Zero;
                if(reference!=check)throw new InvalidDataException(name);
                verified=true;
                Compatibility.Report(nameof(LiveSeatFields),name,"APPLIED","non-null reference verified");
            }
            return true;
        }
        catch(Exception e){field=IntPtr.Zero;Report(name,e);return false;}
        finally{GC.KeepAlive(owner);GC.KeepAlive(held);}
    }

    internal static SeatArray? Array(Vehicle v,ref SeatArray? held)
        =>Matches(v,held,ref arrayField,ref arrayVerified,"seats")?held:(held=v.seats);
    internal static Soldier? Occupant(Seats seat,ref Soldier? held)
        =>Matches(seat,held,ref unitField,ref unitVerified,"unitSet")?held:(held=seat.unitSet);
}
