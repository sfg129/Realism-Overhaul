using HarmonyLib;
using Corvostudio.Weapons;
using UnityEngine;

namespace ERRFO;

// Surface perforation is needed by native impact FX, but is not the same as
// penetrating damageable armor. Keep the two results separate for this hit.
internal static class GroundArmorIndicator
{
    internal struct Frame
    {internal bool Active,Outer,MainPenetrated;internal IntPtr Vehicle;}
    [ThreadStatic]private static Frame current;
    internal static bool Ready {get;private set;}
    internal static void Initialize()
    {
        foreach(var hook in new[]{nameof(GroundArmorIndicatorHit),nameof(GroundArmorIndicatorLocal),nameof(GroundArmorIndicatorRemote),nameof(GroundLayeredArmorHit)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException(hook);
        Ready=true;
        Compatibility.Report("GroundArmorIndicator","startup","APPLIED","outer-only perforation uses blocked-hit direction feedback; penetrating damageable backing remains penetrating; local and network paths");
    }
    internal static void Clear(){Ready=false;current=default;}
    internal static Frame Enter(){var previous=current;current=new(){Active=Ready};return previous;}
    internal static void Exit(Frame previous)=>current=previous;
    internal static void Outer(IntPtr vehicle)
    {
        if(!current.Active||vehicle==IntPtr.Zero)return;
        if(current.Outer)return;
        current.Outer=true;current.Vehicle=vehicle;current.MainPenetrated=false;
    }
    internal static void Observe(IntPtr vehicle,bool outer,bool penetrated)
    {
        if(current.Active&&current.Outer&&current.Vehicle==vehicle&&!outer&&penetrated)current.MainPenetrated=true;
    }
    internal static bool Correct(bool original,bool remote)
    {
        if(!current.Active||!current.Outer)return original;
        bool corrected=current.MainPenetrated;
        return corrected;
    }
}

[HarmonyPatch(typeof(BulletInstance),nameof(BulletInstance.OnHit))]
internal static class GroundArmorIndicatorHit
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(BulletInstance __instance,Vector3 __0,float __1,BulletData __2,RaycastHit __3,out GroundArmorIndicator.Frame __state)
    {__state=GroundArmorIndicator.Enter();}
    private static Exception? Finalizer(GroundArmorIndicator.Frame __state,Exception? __exception)
    {GroundArmorIndicator.Exit(__state);return __exception;}
}
[HarmonyPatch(typeof(DamageIndicator),nameof(DamageIndicator.ShowIndicator))]
internal static class GroundArmorIndicatorLocal
{private static void Prefix(ref bool __1)=>__1=GroundArmorIndicator.Correct(__1,false);}
[HarmonyPatch(typeof(DamageIndicator),nameof(DamageIndicator.SendShowIndicator))]
internal static class GroundArmorIndicatorRemote
{private static void Prefix(ref bool __2)=>__2=GroundArmorIndicator.Correct(__2,true);}
