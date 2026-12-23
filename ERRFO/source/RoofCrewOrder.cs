using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class RoofCrewOrder
{
    private sealed record Layout(Seats[] Original,int[] Order,int[] Inverse);
    private static readonly Dictionary<IntPtr,Layout> vehicles=new();
    private static readonly Dictionary<string,SquadData> squads=new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,SquadData> originalSquads=new();
    internal static bool Applied(Vehicle v)=>vehicles.ContainsKey(v.Pointer);
    internal static Seats? Original(Vehicle v,int oldIndex)
    {
        if(vehicles.TryGetValue(v.Pointer,out var layout))
            return oldIndex>=0&&oldIndex<layout.Original.Length?layout.Original[oldIndex]:null;
        var slots=v.seats;return slots!=null&&oldIndex>=0&&oldIndex<slots.Length?slots[oldIndex]:null;
    }
    internal static int Index(Vehicle v,int oldIndex)=>vehicles.TryGetValue(v.Pointer,out var layout)
        &&oldIndex>=0&&oldIndex<layout.Inverse.Length?layout.Inverse[oldIndex]:oldIndex;
    private static string Id(Vehicle v)=>v.gameObject.name.Replace("(Clone)","").Trim();
    internal static void Apply(Vehicle v)
    {
        if(v==null||!v.gameObject.scene.IsValid()||Applied(v))return;
        var kind=RoofCrewOrderPolicy.Select(Id(v));if(kind==RoofCrewOrderPolicy.Kind.None)return;
        var old=v.seats;var order=RoofCrewOrderPolicy.Order(kind);
        Seats[]? original=null;int[]? inverse=null;sbyte[]? oldIds=null;
        var turrets=new List<(Turret Turret,int Index)>();
        try
        {
            // Native prefabs initialize isDriver later. Slot zero stays in place;
            // reject a positively identified driver elsewhere, not an unset flag.
            if(old==null||old.Length!=order.Length||old.Any(s=>s?.seat==null)||old.Skip(1).Any(s=>s.isDriver)||old[1].connectedTurret?.TryCast<TurretGun>()==null)
                throw new InvalidDataException("Expected driver, main gun and original crew count");
            if(old.Any(s=>s.unitSet!=null))throw new InvalidDataException("Crew already seated before priority initialization");
            if(kind==RoofCrewOrderPolicy.Kind.Dshk ? old[3].connectedTurret?.name!="DSHK" : old[3].connectedTurret?.TryCast<TurretCommander>()==null)
                throw new InvalidDataException("Original commander role changed");
            if(kind==RoofCrewOrderPolicy.Kind.Firefly && old[2].connectedTurret!=null)
                throw new InvalidDataException("Firefly bow position is no longer unarmed");
            if(order.Length==5&&!ShermanLoader.HasSeat(v))throw new InvalidDataException("Loader seat unavailable");
            original=old.ToArray();inverse=RoofCrewOrderPolicy.Inverse(order);oldIds=original.Select(s=>s.seatID).ToArray();
            // Capture native cached indices before changing the array. This also
            // includes inactive control components that a hatch will bind later.
            foreach(var t in v.GetComponentsInChildren<Turret>(true))
            {
                int index=t.GetTurretSeatIdOnVehicle();
                if(index>=0&&index<original.Length)turrets.Add((t,index));
            }
            v.seats=new Il2CppReferenceArray<Seats>(order.Select(i=>original[i]).ToArray());
            for(int i=0;i<order.Length;i++)v.seats[i].seatID=(sbyte)i;
            foreach(var t in turrets)t.Turret.SetTurretSeatIdOnvehicle(inverse[t.Index]);
            vehicles.Add(v.Pointer,new(original,order,inverse));
            Compatibility.Report("RoofCrewOrder",Id(v),"APPLIED","new slots from original="+string.Join(",",order.Select(i=>i+1))+"; driver/main gun first, hull MG before roof operator, idle seats last; loadouts follow roles");
        }
        catch(Exception e)
        {
            if(original!=null&&oldIds!=null)
            {
                v.seats=old;
                for(int i=0;i<original.Length;i++)original[i].seatID=oldIds[i];
                foreach(var t in turrets)t.Turret.SetTurretSeatIdOnvehicle(t.Index);
            }
            vehicles.Remove(v.Pointer);Compatibility.Error("RoofCrewOrder",Id(v),e);
        }
    }
    internal static SquadData Unmap(SquadData squad)=>originalSquads.TryGetValue(squad.Pointer,out var source)?source:squad;
    internal static int[] PreviewOrder(Vehicle v)
    {
        if(v.gameObject.scene.IsValid()||!Compatibility.HasHook(nameof(RoofCrewOrderAwake)))return Array.Empty<int>();
        var kind=RoofCrewOrderPolicy.Select(Id(v));var order=RoofCrewOrderPolicy.Order(kind);
        if(order.Length==5&&!ShermanLoader.StockLayout(v))return Array.Empty<int>();
        if(order.Length==4&&(v.seats?.Length!=4||v.seats[3]?.connectedTurret==null))return Array.Empty<int>();
        if(kind==RoofCrewOrderPolicy.Kind.Firefly && (v.seats[3]?.connectedTurret?.TryCast<TurretCommander>()==null
            || v.seats[2]?.connectedTurret!=null))return Array.Empty<int>();
        return order;
    }
    internal static SquadData Map(SquadData squad,Vehicle v)
    {
        int[] order=vehicles.TryGetValue(v.Pointer,out var layout)?layout.Order:PreviewOrder(v);
        if(order.Length==0)return squad;
        squad=Unmap(squad);
        var ids=squad.loadouts;
        if(ids==null||ids.Length!=order.Length)
        {
            Compatibility.Report("RoofCrewOrder",Id(v)+":squad","UNCHANGED","custom/partial loadout count="+ids?.Length+"; equipment retained");
            return squad;
        }
        // Repeated spawns may receive newly allocated copies of the same squad.
        // Cache by equipment content, not by that transient native pointer.
        var key=squad.squadCode_id+"|"+squad.squadName+"|"+string.Join("|",ids)+"|"+string.Join(",",order);
        if(squads.TryGetValue(key,out var ready))return ready;
        var copy=CrewSquadCopy.Create(squad,order.Select(i=>ids[i]).ToArray());
        squads.Add(key,copy);originalSquads.Add(copy.Pointer,squad);return copy;
    }
    internal static void Forget(Vehicle v)=>vehicles.Remove(v.Pointer);
    internal static void Clear(){vehicles.Clear();squads.Clear();originalSquads.Clear();}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class RoofCrewOrderAwake
{[HarmonyPriority(Priority.Last)]private static void Postfix(Vehicle __instance)=>RoofCrewOrder.Apply(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class RoofCrewOrderDestroy
{[HarmonyPriority(Priority.Last)]private static void Postfix(Vehicle __instance)=>RoofCrewOrder.Forget(__instance);}
