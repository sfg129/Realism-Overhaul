using HarmonyLib;
using UnityEngine;
using Corvostudio.SuperDayNightCycle;

namespace ERRFO;

// One independent multiplier on the marker container; native per-marker fades,
// aim opacity and occlusion continue to compose normally without accumulating.
internal static class NightMarkerOpacity
{
    private static CanvasGroup? group;
    private static IntPtr owner;
    private static bool failed;
    internal static void Update(Marker3DGUI gui)
    {
        if(failed)return;
        try
        {
            if(owner!=gui.Pointer||group==null)
            {
                if(gui.container==null)return;
                if(gui.container.GetComponent<CanvasGroup>()!=null)
                    throw new InvalidOperationException("marker container already owns an opacity group");
                group=gui.container.gameObject.AddComponent<CanvasGroup>();owner=gui.Pointer;
                group.blocksRaycasts=false;group.interactable=false;
            }
            float alpha=DayNightCycle.isNight ? .5f : 1f;
            if(group.alpha!=alpha)group.alpha=alpha;
        }
        catch(Exception e){failed=true;if(group!=null)group.alpha=1;Compatibility.Error("NightMarkerOpacity","marker layer",e);}
    }
    internal static void Forget(Marker3DGUI gui)
    {if(owner==gui.Pointer){group=null;owner=IntPtr.Zero;}failed=false;}
}
[HarmonyPatch(typeof(Marker3DGUI),nameof(Marker3DGUI.LateUpdate))]
internal static class NightMarkersUpdate
{private static void Postfix(Marker3DGUI __instance)=>NightMarkerOpacity.Update(__instance);}
[HarmonyPatch(typeof(Marker3DGUI),nameof(Marker3DGUI.OnDestroy))]
internal static class NightMarkersForget
{private static void Prefix(Marker3DGUI __instance)=>NightMarkerOpacity.Forget(__instance);}
