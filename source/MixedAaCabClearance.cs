using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Query-only angular envelopes: no extra colliders or per-frame model/physics queries.
internal static class MixedAaCabClearance
{
    private sealed record Mount(Vehicle Vehicle,TurretGun Gun,float[] Envelope,int OldYaw);
    private static readonly Dictionary<IntPtr,Mount> mounts=new();
    internal static bool Has(IntPtr id)=>mounts.ContainsKey(id);
    private static readonly float[] m15=UniformEnvelope(MixedAaEnvelope.M15),        m15a1=UniformEnvelope(MixedAaEnvelope.M15A1),mk28=UniformEnvelope(MixedAaEnvelope.Mk28);
    internal static float[] UniformEnvelope(float[] source)
    {
        float lowest=source.Min(),free=source.Max();var result=new float[source.Length];
        for(int i=0;i<source.Length;i++)result[i]=source[i]<free?lowest:free;
        return result;
    }
    private static bool HooksReady() => Compatibility.HasHook(nameof(MixedAaCabRotation))
        && Compatibility.HasHook(nameof(MixedAaCabTrigger)) && Compatibility.HasHook(nameof(MixedAaCabDestroy));

    internal static void Add(Vehicle vehicle,Turret turret,string id)
    {
        if(turret.TryCast<TurretGun>() is not {} gun||mounts.ContainsKey(gun.Pointer))return;
        float[]? limits=id switch{"M3HALFTRACKAA"=>m15,"M15A1CGMC"=>m15a1,"MK28E1CGMC"=>mk28,_=>null};
        if(limits==null||turret.name!="AA_Turret")return;
        if(!HooksReady())return;
        var yaw=gun.yAxis?.transform;var pitch=gun.xAxis?.transform;
        if(yaw==null||pitch==null||gun.currentRotation==null||gun.targetRotation==null||gun.weapons?.Length!=2
            ||(vehicle.transform.InverseTransformPoint(yaw.position)-new Vector3(.0025f,1.1129f,-1.7019f)).sqrMagnitude>.0004f
            ||(yaw.InverseTransformPoint(pitch.position)-new Vector3(0,.6259f,.0089f)).sqrMagnitude>.0004f)
        {Compatibility.Report("MixedAaCabClearance",id,"CHANGED_BLOCKED","gun/cab pivot contract changed; native traverse retained");return;}
        // Validate actual muzzle arrangement, including the lower M15A1 pair.
        int muzzles=0;float mgHeight=id=="M15A1CGMC"?-.052f:.3719f;
        foreach(var weapon in gun.weapons)
        {
            if(weapon?.firePosMulti==null)return;
            bool cannon=weapon.data?.name==MixedAAPolicy.Weapon;
            foreach(var muzzle in weapon.firePosMulti)
            {
                if(muzzle==null)return;
                var p=pitch.InverseTransformPoint(muzzle.position);
                if(cannon?Mathf.Abs(p.x)>.02f||Mathf.Abs(p.y-.1023f)>.02f||Mathf.Abs(p.z-2.446f)>.025f
                    :Mathf.Abs(Mathf.Abs(p.x)-.21f)>.025f||Mathf.Abs(p.y-mgHeight)>.025f||Mathf.Abs(p.z-1.875f)>.025f)
                {Compatibility.Report("MixedAaCabClearance",id,"CHANGED_BLOCKED","muzzle geometry changed; native traverse retained");return;}
                muzzles++;
            }
        }
        if(muzzles!=3)return;
        mounts.Add(gun.Pointer,new(vehicle,gun,limits,gun.yAxisBond));gun.yAxisBond=180;
        Plugin.Logger.LogInfo($"AA CAB CLEARANCE: {id};full traverse;forward minimum elevation={-limits[180]}deg;cab margin >=0.06m;roof margin0.12m;native slew retained");
    }
    internal static float Ceiling(float[] envelope,float yaw)
    {
        float value=Mathf.Repeat(yaw,360);int index=(int)value;
        return Math.Min(envelope[index],envelope[index+1]);
    }
    internal static float PathCeiling(float[] envelope,float current,float target)
    {
        float delta=Mathf.DeltaAngle(current,target),limit=Ceiling(envelope,current);
        int steps=Math.Max(1,(int)Math.Ceiling(Math.Abs(delta)));
        for(int i=1;i<=steps;i++)limit=Math.Min(limit,Ceiling(envelope,current+delta*i/steps));
        return limit;
    }
    internal static void Before(Turret gun,out (bool Changed,float Yaw,float Pitch) request)
    {
        request=default;
        if(!mounts.TryGetValue(gun.Pointer,out var m)||gun.currentRotation==null||gun.targetRotation==null)return;
        var target=gun.targetRotation;var current=gun.currentRotation;
        request=(true,target.leftRight,target.upDown);
        float ceiling=PathCeiling(m.Envelope,current.leftRight,target.leftRight);
        target.upDown=Math.Min(target.upDown,ceiling);
        // Raise at the native elevation speed first. Never rotate through the cab
        // while the gun is still catching up vertically, or snap its transform.
        if(current.upDown>ceiling+.02f)target.leftRight=current.leftRight;
    }
    internal static void After(Turret gun,(bool Changed,float Yaw,float Pitch) request)
    {
        if(!request.Changed||gun.targetRotation==null)return;
        // Preserve the player's/AI's requested bearing while automatically lifting.
        gun.targetRotation.leftRight=request.Yaw;gun.targetRotation.upDown=request.Pitch;
    }
    internal static bool CanFire(TurretGun gun)
        =>!mounts.TryGetValue(gun.Pointer,out var m)||gun.currentRotation is {} a&&a.upDown<=Ceiling(m.Envelope,a.leftRight)+.02f;
    internal static void Forget(Vehicle vehicle)
    {foreach(var pair in mounts.Where(x=>x.Value.Vehicle.Pointer==vehicle.Pointer).ToArray())mounts.Remove(pair.Key);}
    internal static void Clear()
    {
        foreach(var m in mounts.Values) if(m.Gun!=null)
            m.Gun.yAxisBond=m.OldYaw;
        mounts.Clear();
    }
}
[HarmonyPatch(typeof(Turret),nameof(Turret.ApplyRotation))]
internal static class MixedAaCabRotation
{
    private static void Prefix(Turret __instance,out (bool Changed,float Yaw,float Pitch) __state)=>MixedAaCabClearance.Before(__instance,out __state);
    private static void Postfix(Turret __instance,(bool Changed,float Yaw,float Pitch) __state)=>MixedAaCabClearance.After(__instance,__state);
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.SetGunTriggerPressed),typeof(bool),typeof(Soldier))]
internal static class MixedAaCabTrigger
{
    private static void Prefix(TurretGun __instance,ref bool __0)
    {if(__0&&!MixedAaCabClearance.CanFire(__instance))__0=false;}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class MixedAaCabDestroy
{private static void Prefix(Vehicle __instance)=>MixedAaCabClearance.Forget(__instance);}
