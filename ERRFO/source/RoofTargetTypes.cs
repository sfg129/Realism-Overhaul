using Il2CppInterop.Runtime;
using UnityEngine;
namespace ERRFO;

// Cache only immutable native type wrappers. Valid/health/occupancy/activity
// stay live on every call; this is not a per-frame target validity cache.
internal static class RoofTargetTypes
{
    internal sealed class Entry
    {
        internal readonly IntPtr Class;
        internal int Slot;
        internal readonly Component? Component;
        internal readonly Soldier? Soldier;
        internal readonly Vehicle? Vehicle;
        internal readonly bool Plane;
        internal Entry(IntPtr type,Component? component,Soldier? soldier,Vehicle? vehicle,bool plane)
        {Class=type;Component=component;Soldier=soldier;Vehicle=vehicle;Plane=plane;}
    }
    private const int Limit=2048;
    // A full cache must not drop thousands of wrapper roots in one call.
    // Keep only a pointer in each FIFO slot. Forget releases the entry now.
    private static readonly IntPtr[] slots=new IntPtr[Limit];
    private static int next;
    private static readonly Dictionary<IntPtr,Entry> cache=new();
    internal static Entry Read(Spottable target)
    {
        IntPtr pointer=target.Pointer,type=IL2CPP.il2cpp_object_get_class(pointer);
        if(TryReuse(pointer,type,out var entry))return entry!;
        var soldier=target.TryCast<Soldier>();var vehicle=soldier==null?target.TryCast<Vehicle>():null;
        var component=(Component?)soldier??vehicle??target.TryCast<Component>();
        entry=new(type,component,soldier,vehicle,vehicle?.TryCast<VehiclePlane>()!=null);
        Store(pointer,entry);return entry;
    }
    private static bool TryReuse(IntPtr pointer,IntPtr type,out Entry? entry)
    {
        if(cache.TryGetValue(pointer,out entry)&&entry.Class==type)
        {return true;}
        entry=null;return false;
    }
    private static void Store(IntPtr pointer,Entry entry)
    {
        if(cache.TryGetValue(pointer,out var existing))entry.Slot=existing.Slot;
        else
        {
            int index=next;
            next=(next+1)%Limit;
            if(slots[index]!=IntPtr.Zero)cache.Remove(slots[index]);
            entry.Slot=index;
            slots[index]=pointer;
        }
        cache[pointer]=entry;
    }
    internal static void Forget(IntPtr pointer)
    {
        if(cache.Remove(pointer,out var old))slots[old.Slot]=IntPtr.Zero;
    }
    internal static void Clear(){cache.Clear();Array.Clear(slots);next=0;}
}
