using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Open-topped crews use native positional speech instead of the closed-tank
// radio path. Keep direction/mixer/voice volume, but avoid attenuating somebody
// sitting next to the listener as if they were a distant infantryman.
internal static class DestroyerCrewVoice
{
    private sealed record Voice(AudioSource Source,IntPtr Vehicle,float Distance);
    private static readonly Dictionary<IntPtr,Voice> voices=new();
    internal static void Restore(Soldier speaker)
    {
        if(speaker!=null&&voices.Remove(speaker.Pointer,out var v)&&v.Source!=null)
            v.Source.minDistance=v.Distance;
    }
    internal static void Clear()
    {
        foreach(var v in voices.Values)if(v.Source!=null)v.Source.minDistance=v.Distance;
        voices.Clear();
    }
    internal static void Leaving(Soldier unit)
    {
        if(unit.IsPlayer())Clear();else Restore(unit);
    }
    internal static void Forget(Vehicle vehicle)
    {
        foreach(var pair in voices.Where(p=>p.Value.Vehicle==vehicle.Pointer).ToArray())
        {if(pair.Value.Source!=null)pair.Value.Source.minDistance=pair.Value.Distance;voices.Remove(pair.Key);}
    }
    internal static void Apply(Soldier speaker,AudioClip clip)
    {
        Restore(speaker);
        var source=speaker.voiceSoundEmitter;
        if(source==null||clip==null||!source.isPlaying||source.clip?.Pointer!=clip.Pointer)return;
        var listener=PlayerController.currentController?.ControlledCharacter;
        if(!PlayerController.fpsCamera||listener==null||listener.Pointer==speaker.Pointer)return;
        var vehicle=listener.GetCurrentVehicle();
        if(vehicle==null||speaker.GetCurrentVehicle()?.Pointer!=vehicle.Pointer)return;
        var mount=RearDeckGun.For(vehicle);
        if(mount?.Commander==null)return; // M10/M36 family only.
        var camera=ResourcesManager.mainCamera;if(camera==null)return;
        float distance=Vector3.Distance(camera.transform.position,source.transform.position);
        if(!float.IsFinite(distance)||distance>12)return;
        voices[speaker.Pointer]=new(source,vehicle.Pointer,source.minDistance);
        source.minDistance=Mathf.Max(source.minDistance,Mathf.Max(4,distance+.5f));
    }
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.SayClip))]
internal static class DestroyerCrewSpeech
{
    private static void Postfix(Soldier __instance,AudioClip __0)
    {try{DestroyerCrewVoice.Apply(__instance,__0);}catch(Exception e){Compatibility.Error("TD crew speech","same-vehicle speech distance",e);}}
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetOnVehicle))]
internal static class DestroyerCrewSpeechSeat
{
    private static void Prefix(Soldier __instance)
    {try{DestroyerCrewVoice.Leaving(__instance);}catch(Exception e){Compatibility.Error("TD crew speech","restore on seat change",e);}}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class DestroyerCrewSpeechDestroy
{
    private static void Prefix(Vehicle __instance)
    {try{DestroyerCrewVoice.Forget(__instance);}catch(Exception e){Compatibility.Error("TD crew speech","restore on vehicle removal",e);}}
}
