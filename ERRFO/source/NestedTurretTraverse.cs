using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Native RotateToward filters LOCAL targets (5 * dt).
// A rotating parent invalidates that filter's reference frame. Rebase it at
// the parent's rotation event. Never rewind a child's ordinary native aim:
// that also ran on stationary parents and fought camera/seat updates.
internal static class NestedTurretTraverse
{
    private sealed class Mount
    {
        internal readonly TurretGun Gun;
        internal readonly Vehicle Vehicle;
        internal readonly Transform Hull,Bearing,Parent;
        internal readonly NestedYawBudget Budget=new();
        internal float LastRequest=-100;
        internal bool Failed;
        internal int SampleFrame=-1;
        internal bool Occupied;
        internal Mount(TurretGun gun,Vehicle vehicle,Transform bearing)
        {
            Gun=gun;Vehicle=vehicle;Hull=vehicle.transform;Bearing=bearing;Parent=bearing.parent;
        }
        internal bool Active()
        {
            if(Failed||Gun==null||Bearing==null||Parent==null||Hull==null||!Gun.enabled
                ||Gun.currentRotation==null||Gun.targetRotation==null)return false;
            var rear=RearDeckGun.For(Gun);
            if(SampleFrame!=Time.frameCount)
            {
                SampleFrame=Time.frameCount;
                var unit=rear!=null?rear.PoseSeat.unitSet:Gun.GetSittedUnit();
                Occupied=unit!=null&&unit.IsAlive;
                Budget.Begin(SampleFrame,Gun.GetTurretRotationSpeed(),Time.deltaTime);
            }
            return Occupied&&Time.time-LastRequest<.5f
                &&!M4RoofGun.HoldingBearing(Gun)&&!RearDeckAim.HoldingBearing(Gun)
                &&rear?.Transferring!=true;
        }
        internal void Write(float yaw)
        {
            Gun.currentRotation.leftRight=yaw;
            M4RoofGun.LimitGerman(Gun);
            yaw=Gun.currentRotation.leftRight;
            var e=Bearing.localEulerAngles;e.y=yaw;Bearing.localEulerAngles=e;
            M4RoofGun.UpdateGermanRail(Gun);
            OpenMountTraverse.After(Gun);
        }
        internal void Sync(float delta)
        {
            if(!Active()||Mathf.Abs(delta)<.00001f)return;
            // A hierarchy handoff/teleport is not motor motion. Do not spend
            // several seconds trying to undo it using the old reference frame.
            if(Mathf.Abs(delta)>45)return;
            float current=Gun.currentRotation.leftRight;
            Gun.targetRotation.leftRight=NestedYawBudget.Rebase(current,Gun.targetRotation.leftRight,delta);
            var rear=RearDeckGun.For(Gun);
            rear?.RebaseAim(delta);
            if(Gun.yAxisBond<180)Gun.targetRotation.leftRight=Mathf.Clamp(Gun.targetRotation.leftRight,-Gun.yAxisBond,Gun.yAxisBond);
            // Horizontal reach only. The generic validator also clamps pitch;
            // inherited parent smoothing must never adjust vertical aim.
            if(rear!=null)
            {
                if(rear.LimitYaw(Gun.targetRotation.leftRight,out float limited))
                {
                    rear.AimRequest(Gun.targetRotation.leftRight,limited);
                    Gun.targetRotation.leftRight=current+Mathf.DeltaAngle(current,limited);
                }
                else Gun.targetRotation.leftRight=current;
            }
            OpenMountTraverse.Before(Gun);
            float yaw=Budget.Move(current,Gun.targetRotation.leftRight);
            if(Mathf.Abs(Mathf.DeltaAngle(current,yaw))<.00001f)return;
            Write(yaw);
            if(Mathf.Abs(yaw-current)>.018f)Gun.IsRotatingTurret=true;
        }
        internal void Fail(Exception e)
        {
            if(Failed)return;Failed=true;
            Compatibility.Error("NestedTurretTraverse",Vehicle.name_id+"/"+Gun.name,e);
        }
    }
    private static readonly Dictionary<IntPtr,Mount> mounts=new();
    private static readonly Dictionary<IntPtr,List<Mount>> children=new();
    internal static bool HasParent(IntPtr id)=>enabled&&command==id&&children.ContainsKey(id);
    private static readonly Dictionary<IntPtr,IntPtr> examined=new();
    private static bool enabled;
    // Only native aiming commands may produce parent motor events. Direct
    // ApplyRotation calls during station handoffs are deliberately excluded.
    [ThreadStatic] private static IntPtr command;
    internal static void Initialize()
    {
        foreach(var hook in new[]{nameof(NestedTurretRotation),nameof(NestedTurretRequest),nameof(NestedTurretManual),nameof(NestedTurretForget)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException(hook);
        enabled=true;
    }
    internal static void Clear(){enabled=false;command=IntPtr.Zero;mounts.Clear();children.Clear();examined.Clear();}
    private static Mount? Find(Turret turret)
    {
        if(!enabled||turret==null)return null;
        if(mounts.TryGetValue(turret.Pointer,out var found))return found;
        if(examined.ContainsKey(turret.Pointer))return null;
        var vehicle=turret.rootVehicle;
        if(vehicle==null)return null; // Start may not have assigned ownership yet.
        examined[turret.Pointer]=vehicle.Pointer;
        try
        {
            var gun=turret.TryCast<TurretGun>();
            if(gun==null||gun.currentRotation==null||gun.targetRotation==null||vehicle.TryCast<VehiclePlane>()!=null||!vehicle.gameObject.scene.IsValid()
                ||gun.yAxis==null||gun.xAxis==null||gun.YandXaxisInverted)return null;
            var bearing=gun.yAxis.transform;var parent=bearing.parent;
            if(parent==null||!bearing.IsChildOf(vehicle.transform)||vehicle.seats==null)return null;
            // Only independently driven yaw axes below a DIFFERENT turret's
            // yaw bearing. Hull motion, coaxial shared axes and aircraft do not qualify.
            Turret? owner=null;Transform? ownerAxis=null;
            var owners=new HashSet<IntPtr>();
            foreach(var seat in vehicle.seats)
            {
                var candidate=seat?.connectedTurret;
                var axis=candidate?.yAxis?.transform;
                if(candidate==null||axis==null||candidate.Pointer==gun.Pointer||axis.Pointer==bearing.Pointer
                    ||!parent.IsChildOf(axis))continue;
                owners.Add(candidate.Pointer);
                if(ownerAxis==null||axis.IsChildOf(ownerAxis)){owner=candidate;ownerAxis=axis;}
            }
            if(owner==null)return null;
            // Native horizontal writes are local Euler Y; an inclined/nested
            // pitch frame requires a different solver. Keep native behavior there.
            if(Vector3.Dot(parent.up,vehicle.transform.up)<.999f)return null;
            var state=new Mount(gun,vehicle,bearing);mounts.Add(gun.Pointer,state);
            // Some multi-gun turrets expose several controllers of the same
            // bearing. Observe actual local-axis writes from each controller;
            // a second controller writing the same angle produces no event.
            foreach(var id in owners)
            {
                if(!children.TryGetValue(id,out var list))children[id]=list=new();
                list.Add(state);
            }
            Compatibility.Report("NestedTurretTraverse",vehicle.name_id+"/"+gun.name,"APPLIED","parent="+owner.name+";event-only horizontal smoothing;native child aim untouched");
            return state;
        }
        catch(Exception e){Compatibility.Error("NestedTurretTraverse","register",e);return null;}
    }
    internal static IntPtr Request(Turret turret)
    {
        var previous=command;command=IntPtr.Zero;
        if(!enabled||turret==null||M4RoofGun.HoldingBearing(turret)||RearDeckAim.HoldingBearing(turret)
            ||RearDeckGun.For(turret)?.Transferring==true)return previous;
        command=turret.Pointer;
        var state=Find(turret);if(state==null||state.Failed)return previous;
        try
        {
            state.LastRequest=Time.time;
        }
        catch(Exception e){state.Fail(e);}
        return previous;
    }
    internal static void EndRequest(IntPtr previous)=>command=previous;
    internal readonly struct RotationState
    {
        internal readonly float Yaw,AxisYaw;
        internal readonly Transform? Axis;
        internal readonly bool Observe;
        internal RotationState(float yaw,Transform axis)
        {Yaw=yaw;Axis=axis;AxisYaw=axis.localEulerAngles.y;Observe=true;}
    }
    internal static RotationState Before(Turret turret)
    {
        if(!enabled||turret==null||command!=turret.Pointer||turret.currentRotation==null||turret.yAxis==null)return default;
        // No child postprocessing at all if it has no children of its own.
        if(!children.ContainsKey(turret.Pointer))return default;
        try
        {
            return new RotationState(turret.currentRotation.leftRight,turret.yAxis.transform);
        }
        catch(Exception e){Compatibility.Error("NestedTurretTraverse","parent sample",e);return default;}
    }
    internal static void After(Turret turret,RotationState before)
    {
        if(!enabled)return;
        if(before.Observe&&before.Axis!=null&&turret.currentRotation!=null)
        {
            float delta=NestedYawBudget.MotorDelta(before.Yaw,turret.currentRotation.leftRight,
                before.AxisYaw,before.Axis.localEulerAngles.y);
            if(Mathf.Abs(delta)>.00001f)Propagate(turret.Pointer,delta);
        }
    }
    private static void Propagate(IntPtr turret,float delta)
    {
        if(!children.TryGetValue(turret,out var list))return;
        foreach(var child in list)
        {
            if(child.Failed)continue;
            // No recursive transform sampling: compensation and forced reach
            // corrections are not new parent motor commands.
            try{child.Sync(delta);}
            catch(Exception e){child.Fail(e);}
        }
    }
    internal static void Forget(Vehicle v)
    {
        foreach(var pair in examined.Where(p=>p.Value==v.Pointer).ToArray())
        {examined.Remove(pair.Key);mounts.Remove(pair.Key);children.Remove(pair.Key);}
        foreach(var pair in children.ToArray())
        {pair.Value.RemoveAll(m=>m.Vehicle.Pointer==v.Pointer);if(pair.Value.Count==0)children.Remove(pair.Key);}
    }
    internal static void Refresh(Vehicle v)
    {
        // Run after station construction. Clear only negative startup probes;
        // positive mounts keep their frame budget and angular history.
        foreach(var p in examined.Where(p=>p.Value==v.Pointer&&!mounts.ContainsKey(p.Key)).ToArray())examined.Remove(p.Key);
    }
}

[HarmonyPatch(typeof(Turret),nameof(Turret.RotateToward))]
internal static class NestedTurretRequest
{
    [HarmonyPriority(Priority.Last)]private static void Prefix(Turret __instance,out IntPtr __state)=>__state=NestedTurretTraverse.Request(__instance);
    private static void Finalizer(IntPtr __state)=>NestedTurretTraverse.EndRequest(__state);
}
[HarmonyPatch(typeof(Turret),nameof(Turret.ManualRotate))]
internal static class NestedTurretManual
{
    [HarmonyPriority(Priority.Last)]private static void Prefix(Turret __instance,out IntPtr __state)=>__state=NestedTurretTraverse.Request(__instance);
    private static void Finalizer(IntPtr __state)=>NestedTurretTraverse.EndRequest(__state);
}
[HarmonyPatch(typeof(Turret),nameof(Turret.ApplyRotation))]
internal static class NestedTurretRotation
{
    [HarmonyPriority(Priority.Last)]private static void Prefix(Turret __instance,out NestedTurretTraverse.RotationState __state)=>__state=NestedTurretTraverse.Before(__instance);
    [HarmonyPriority(Priority.First)]private static void Postfix(Turret __instance,NestedTurretTraverse.RotationState __state)=>NestedTurretTraverse.After(__instance,__state);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class NestedTurretForget
{private static void Prefix(Vehicle __instance)=>NestedTurretTraverse.Forget(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class NestedTurretReady
{[HarmonyPriority(Priority.Last)]private static void Postfix(Vehicle __instance)=>NestedTurretTraverse.Refresh(__instance);}
