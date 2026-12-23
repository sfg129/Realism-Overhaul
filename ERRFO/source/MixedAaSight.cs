using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Only the three audited optical linkages. Other native linked parts return
// after one CLR lookup; no vehicle discovery or per-frame hierarchy searches.
internal static class MixedAaSight
{
    private sealed record Binding(Vehicle Vehicle,Turret Gun,TurretLinkedComponent Link,
        Transform Sight,Transform Pitch,Vector3 AppliedA,Vector3 AppliedB);
    private static readonly Dictionary<IntPtr,Binding> bindings=new();
    private static bool ready;

    internal static bool Eligible(string unit,string mount)=>mount=="AATURRET"
        && unit is "M3HALFTRACKAA" or "M15A1CGMC" or "MK28E1CGMC";
    internal static void Initialize()
    {
        if(!Compatibility.HasHook(nameof(MixedAaSightRotation))||!Compatibility.HasHook(nameof(MixedAaSightDestroy)))
            throw new InvalidOperationException("AA sight lifecycle hooks unavailable");
        ready=true;
    }
    internal static void Attach(Vehicle vehicle,string unit,Turret turret,(int Down,int Up) limit)
    {
        if(!Eligible(unit,GroundWeaponPolicy.Normalize(turret.name)))return;
        var sight=turret.scopePosition?.parent;
        var link=sight==null?null:sight.GetComponent<TurretLinkedComponent>();
        var pitch=turret.xAxis?.transform;var yaw=turret.yAxis?.transform;var carrier=sight?.parent;
        var a=new Vector3(-limit.Down,0,0);var b=new Vector3(limit.Up,0,0);
        if(link==null||link.turret?.Pointer!=turret.Pointer||(int)link.trackAxis!=0
            ||!Near(link.localPositionA,link.localPositionB)
            ||!(Near(link.localEulerAnglesA,new(-10,0,0))&&Near(link.localEulerAnglesB,new(70,0,0))
                ||Near(link.localEulerAnglesA,a)&&Near(link.localEulerAnglesB,b)))
        {Compatibility.Report("AASightLinkage",unit,"CHANGED_BLOCKED","unexpected sight linkage; native linkage retained");return;}
        if(bindings.ContainsKey(link.Pointer))return;
        // Preserve the old endpoint correction if a future model or hook is
        // unsupported. Direct tracking is registered only after all guards.
        link.localEulerAnglesA=a;link.localEulerAnglesB=b;
        string carrierName=unit=="M3HALFTRACKAA"?"m15 shield":unit=="M15A1CGMC"?"shield assembly":"assembly";
        if(!ready||pitch==null||yaw==null||sight==null||carrier==null||pitch.parent!=yaw||carrier.parent!=yaw
            ||pitch.name!="AixsX"||sight.name!="assembly_rotX"||carrier.name!=carrierName
            ||!Near(link.localPositionA,new(0,-.6238f,1.1064f))
            ||Quaternion.Angle(carrier.localRotation,new(0,.70723021f,.70698339f,0))>.05f
            ||!Near(carrier.localPosition,Vector3.zero)||!Near(carrier.localScale,Vector3.one)
            ||!Near(sight.localScale,Vector3.one)||!TryRotation(pitch.localRotation,out _))
        {Compatibility.Report("AASightLinkage",unit,"CHANGED_BLOCKED","direct pitch contract unavailable; synchronized native endpoints retained");return;}
        var row=new Binding(vehicle,turret,link,sight,pitch,a,b);
        bindings.Add(link.Pointer,row);
        try { Apply(row); }
        catch { bindings.Remove(link.Pointer);throw; }
        Compatibility.Report("AASightLinkage",unit,"APPLIED","actual local barrel pitch; optical carrier axis verified; native position and camera retained");
    }

    // In the audited carrier, local +X maps to the opposite gun axis.
    // Invert the actual barrel's X twist, rather than interpolating angle
    // endpoints or reading the requested/lagging targetRotation. q and -q
    // produce equivalent results; no angle wrapping or trigonometry needed.
    internal static bool Rotation(float x,float y,float z,float w,out float rx,out float rw)
    {
        rx=rw=0;
        if(!float.IsFinite(x)||!float.IsFinite(y)||!float.IsFinite(z)||!float.IsFinite(w))return false;
        float norm=x*x+y*y+z*z+w*w;
        if(!float.IsFinite(norm)||Math.Abs(norm-1)>.002f||y*y+z*z>1e-8f)return false;
        float length=x*x+w*w;
        if(length<.99f)return false;
        float inverse=1/MathF.Sqrt(length);rx=-x*inverse;rw=w*inverse;return true;
    }
    private static bool TryRotation(Quaternion q,out Quaternion rotation)
    {
        bool ok=Rotation(q.x,q.y,q.z,q.w,out float x,out float w);
        rotation=new(x,0,0,w);return ok;
    }
    private static bool Near(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<.0001f;
    private static void Apply(Binding row)
    {
        if(!TryRotation(row.Pitch.localRotation,out var rotation))
            throw new InvalidDataException("AA barrel no longer rotates about audited local X axis");
        row.Sight.localRotation=rotation;
    }
    internal static void After(TurretLinkedComponent link)
    {
        if(!ready||!bindings.TryGetValue(link.Pointer,out var row))return;
        try
        {
            if(row.Vehicle==null||row.Gun==null||row.Pitch==null||row.Sight==null)
            {bindings.Remove(link.Pointer);return;}
            // Native LateUpdate skips its own 40m LOD. Preserve that policy,
            // as well as its position update, before correcting rotation only.
            if(row.Vehicle.IsLodded(40))return;
            if(link.turret?.Pointer!=row.Gun.Pointer||(int)link.trackAxis!=0
                ||!Near(link.localEulerAnglesA,row.AppliedA)||!Near(link.localEulerAnglesB,row.AppliedB))
                throw new InvalidDataException("AA sight linkage changed after registration");
            Apply(row);
        }
        catch(Exception error)
        {
            bindings.Remove(link.Pointer);
            // Keep synchronized endpoints for the native fallback, rather
            // than reintroducing the original -10/+70 after a runtime change.
            Compatibility.Error("AASightLinkage","actual pitch tracking",error);
        }
    }
    internal static void Forget(Vehicle vehicle)
    {
        foreach(var pair in bindings.Where(p=>p.Value.Vehicle.Pointer==vehicle.Pointer).ToArray())
            bindings.Remove(pair.Key);
    }
    internal static void Clear()
    {
        ready=false;
        // The pre-existing elevation feature keeps its limits on unload, so
        // retain its synchronized native endpoints. Native LateUpdate resumes
        // its own rotation on the next tick; no camera/parent state to restore.
        bindings.Clear();
    }
}

[HarmonyPatch(typeof(TurretLinkedComponent),nameof(TurretLinkedComponent.LateUpdate))]
internal static class MixedAaSightRotation
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretLinkedComponent __instance,bool __runOriginal)
    {if(__runOriginal)MixedAaSight.After(__instance);}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class MixedAaSightDestroy
{private static void Prefix(Vehicle __instance)=>MixedAaSight.Forget(__instance);}
