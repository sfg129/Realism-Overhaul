using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Query/contact filtering does not remove a collider from compound-body mass
// calculations. Moving turret meshes otherwise dirty the whole vehicle's mass
// frame and invalidate even the untouched stock hull contact managers.
internal static class ArmorBodyInertia
{
    internal sealed class State
    {
        internal readonly Vehicle Vehicle;
        internal readonly Rigidbody Body;
        internal readonly int BodyId;
        internal readonly Vector3 Centre,Tensor;
        internal readonly Quaternion Rotation;
        internal readonly float Mass;
        internal bool Protected;
        internal State(Vehicle vehicle,Rigidbody body)
        {Vehicle=vehicle;Body=body;BodyId=body.GetInstanceID();Centre=body.centerOfMass;Tensor=body.inertiaTensor;Rotation=body.inertiaTensorRotation;Mass=body.mass;}
    }
    private static readonly Dictionary<IntPtr,State> byVehicle=new(),byBody=new();
    private static readonly HashSet<IntPtr> requested=new();
    internal static int Captured=>byVehicle.Count;
    internal static int Protected=>byVehicle.Values.Count(s=>s.Protected);
    private static bool Finite(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);

    // The native Start has completed, including native COM setup. This runs
    // before every armor/debris Start postfix, not before native initialization.
    internal static void Capture(Vehicle vehicle)
    {
        if(vehicle.TryCast<VehicleWithWheels>()==null||vehicle.TryCast<VehiclePlane>()!=null)return;
        var body=vehicle.GetRigidbody();if(body==null)return;
        if(byVehicle.TryGetValue(vehicle.Pointer,out var prior)&&prior.Body!=null&&prior.Body.Pointer==body.Pointer)return;
        bool earlyRequest=requested.Contains(body.Pointer);
        Forget(vehicle);
        var state=new State(vehicle,body);
        if(!Finite(state.Centre)||!Finite(state.Tensor)||state.Tensor.x<=0||state.Tensor.y<=0||state.Tensor.z<=0
            ||!float.IsFinite(state.Mass)||state.Mass<=0
            ||!float.IsFinite(state.Rotation.x)||!float.IsFinite(state.Rotation.y)||!float.IsFinite(state.Rotation.z)||!float.IsFinite(state.Rotation.w))
        {
            Compatibility.Report("ArmorBodyInertia",vehicle.name_id,"NATIVE_RETAINED","invalid initial mass properties");return;
        }
        byVehicle[vehicle.Pointer]=state;byBody[body.Pointer]=state;
        if(earlyRequest)Protect(state);
    }

    internal static void Request(Collider collider)
    {
        var body=collider.attachedRigidbody;
        if(body==null)body=collider.GetComponentInParent<Rigidbody>();
        if(body==null)return;
        if(byBody.TryGetValue(body.Pointer,out var state)){Protect(state);return;}
        // Early Awake accessories may precede the baseline capture. Defer them
        // rather than freezing partially initialized or unrelated rigidbodies.
        if(requested.Contains(body.Pointer)||body.GetComponent<VehicleWithWheels>()==null||body.GetComponent<VehiclePlane>()!=null)return;
        requested.Add(body.Pointer);
    }

    internal static Vehicle? Owner(Rigidbody body)=>byBody.TryGetValue(body.Pointer,out var state)?state.Vehicle:null;

    private static void Protect(State state)
    {
        if(state.Protected||state.Body==null)return;
        var body=state.Body;
        // Same values, not newly estimated vehicle dynamics. Assigning custom
        // mass properties disables Unity's automatic collider-based recompute;
        // native scripted COM changes can still assign their own later value.
        body.centerOfMass=state.Centre;
        body.inertiaTensor=state.Tensor;
        body.inertiaTensorRotation=state.Rotation;
        state.Protected=true;
        Compatibility.Report("ArmorBodyInertia",state.Vehicle.name_id,"APPLIED",
            $"native-start mass={state.Mass};com={state.Centre};tensor={state.Tensor};query/debris shapes do not drive automatic mass recomputation;once per body");
    }
    

    internal static void Forget(Vehicle vehicle)
    {
        if(byVehicle.Remove(vehicle.Pointer,out var state))
        {byBody.Remove(state.Body.Pointer);requested.Remove(state.Body.Pointer);}
        var body=vehicle.GetComponent<Rigidbody>();
        if(body!=null)requested.Remove(body.Pointer);
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class ArmorBodyInertiaStart
{
    [HarmonyPriority(int.MaxValue)]
    private static void Postfix(Vehicle __instance)
    {try{ArmorBodyInertia.Capture(__instance);}catch(Exception e){Compatibility.Error("ArmorBodyInertia","native-start snapshot",e);}}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class ArmorBodyInertiaReuse
{
    [HarmonyPriority(int.MaxValue)]
    private static void Prefix(Vehicle __instance)
    {try{ArmorBodyInertia.Forget(__instance);}catch(Exception e){Compatibility.Error("ArmorBodyInertia","reuse cleanup",e);}}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class ArmorBodyInertiaDestroy
{
    private static void Prefix(Vehicle __instance)
    {try{ArmorBodyInertia.Forget(__instance);}catch(Exception e){Compatibility.Error("ArmorBodyInertia","destroy cleanup",e);}}
}
