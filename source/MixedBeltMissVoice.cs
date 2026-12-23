using Corvostudio.Weapons;
using HarmonyLib;

namespace ERRFO;

// The stock miss call (and its network copy) are synchronous inside OnHit.
// Bind to that projectile, not the weapon currently selected at impact time.
internal static class MixedBeltMissVoice
{
    [ThreadStatic] private static IntPtr shooter;
    private static readonly HashSet<IntPtr> views=new();
    internal static void Inherit(BulletData copy,BulletData source)
    {if(MixedBeltArmorHint.Owns(source)||views.Contains(source.Pointer))views.Add(copy.Pointer);}
    internal static void Clear()=>views.Clear();
    internal static IntPtr Enter(BulletData? data,Soldier? owner)
    {
        var previous=shooter;
        shooter=owner!=null&&data!=null&&(MixedBeltArmorHint.Owns(data)||views.Contains(data.Pointer))?owner.Pointer:IntPtr.Zero;
        return previous;
    }
    internal static void Exit(IntPtr previous)=>shooter=previous;
    internal static bool Allow(IntPtr owner,VoiceManager.VoiceClip clip)
        =>clip!=VoiceManager.VoiceClip.enemyMissedTank||owner==IntPtr.Zero||owner!=shooter;
}
[HarmonyPatch(typeof(BulletInstance),nameof(BulletInstance.OnHit))]
internal static class MixedBeltMissImpact
{
    [HarmonyPriority(Priority.First+100)]
    private static void Prefix(BulletInstance __instance,BulletData __2,out IntPtr __state)
        =>__state=MixedBeltMissVoice.Enter(__2,__instance.shooter);
    private static Exception? Finalizer(Exception? __exception,IntPtr __state)
    {MixedBeltMissVoice.Exit(__state);return __exception;}
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.Say))]
internal static class MixedBeltMissSpeech
{
    private static bool Prefix(Soldier __instance,VoiceManager.VoiceClip __0)
        =>MixedBeltMissVoice.Allow(__instance.Pointer,__0);
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SyncSay))]
internal static class MixedBeltMissNetworkSpeech
{
    private static bool Prefix(Soldier __instance,VoiceManager.VoiceClip __0)
        =>MixedBeltMissVoice.Allow(__instance.Pointer,__0);
}
