using Corvostudio.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ERRFO;

// The hook records managed text only. Native hint queues contain boxed IL2CPP
// structs; never read/write those queues, lastHint or their coroutine handles.
internal static class CommanderControlHint
{
    private static bool ready;
    private static string current="";
    private static float until;
    private static int generation,rendered,appliedFrame=-1;
    private static Text? label,template;
    internal static void Initialize()
    {
        if(!Compatibility.HasHook(nameof(CommanderControlDisplayPatch)))
            throw new MissingMethodException("Commander hint interception unavailable");
        ready=true;current="";until=0;generation=rendered=0;appliedFrame=-1;
    }
    internal static void Shutdown(){ready=false;current="";DestroyLabel();}
    internal static string FormatState(string prefix,bool enabled)
    {
        string state=enabled?"On":"Off";
        return prefix.Contains("{0}",StringComparison.Ordinal)?prefix.Replace("{0}",state):prefix+state;
    }
    private static bool MatchesState(string text,string prefix,bool enabled)
        =>text==FormatState(prefix,enabled)||text==prefix+(enabled?"On":"Off");
    internal static bool IsStateText(string? text,string prefix)=>!string.IsNullOrEmpty(prefix)&&text!=null
        &&(MatchesState(text,prefix,true)||MatchesState(text,prefix,false));
    internal static bool Display(string text,float duration,bool showOnDisabled)
    {
        if(!ready||text==null)return true;
        try
        {
            string prefix=Language.GetText("on_auto_ai_enabled");
            if(!IsStateText(text,prefix))return true;
            Capture(FormatState(prefix,MatchesState(text,prefix,true)),duration);return false;
        }
        catch(Exception error){ready=false;Compatibility.Error("CommanderControlHint","capture-fallback",error);return true;}
    }
    internal static void FromVehicle(Vehicle vehicle)
    {
        if(!ready)return;
        try{Capture(FormatState(Language.GetText("on_auto_ai_enabled"),vehicle.playerCanDriveFromAnySeat),2);}
        catch(Exception error){ready=false;Compatibility.Error("CommanderControlHint","state-capture-fallback",error);}
    }
    private static void Capture(string text,float duration)
    {
        if(current==text&&appliedFrame==Time.frameCount)return;
        current=text;appliedFrame=Time.frameCount;generation++;
        until=Time.unscaledTime+(float.IsFinite(duration)?Math.Clamp(duration,.1f,10):2);
    }
    internal static void Tick()
    {
        try{Render();}
        catch(Exception error)
        {
            ready=false;Compatibility.Cleanup("CommanderControlHint",DestroyLabel);
            Compatibility.Error("CommanderControlHint","independent-label-disabled",error);
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Render()
    {
        if(!ready||string.IsNullOrEmpty(current)||Time.unscaledTime>=until)
        {if(label!=null&&label.enabled)label.enabled=false;return;}
        var source=Hint.instance?.fadeText;
        if(source==null||source.transform.parent==null)return;
        if(label==null||template==null||source.Pointer!=template.Pointer)
        {
            DestroyLabel();Build(source);rendered=-1;
        }
        var rect=label!.rectTransform;var original=source.rectTransform;
        rect.anchorMin=original.anchorMin;rect.anchorMax=original.anchorMax;rect.pivot=original.pivot;
        rect.sizeDelta=original.sizeDelta;rect.localRotation=original.localRotation;rect.localScale=original.localScale;
        var position=original.anchoredPosition3D;
        // Other native hints keep their own lifetime and queue. Give them space
        // while they are visible, without touching their text or visibility.
        if(source.enabled&&source.color.a>.01f&&!string.IsNullOrEmpty(source.text))
            position.y+=Math.Max(24,source.fontSize+8);
        rect.anchoredPosition3D=position;
        label.enabled=source.gameObject.activeInHierarchy;
        if(rendered!=generation)
        {
            LocalizationManager.FormatAndApplyText(label,current,LocalizationManager.TextMode.normal);
            label.color=Hint.fullColor;rendered=generation;
        }
    }
    private static void Build(Text source)
    {
        var go=new GameObject("ERRFO_CommanderControlHint");go.layer=source.gameObject.layer;
        try
        {
            var rect=go.AddComponent<RectTransform>();rect.SetParent(source.transform.parent,false);
            var text=go.AddComponent<Text>();text.raycastTarget=false;
            text.font=source.font;text.fontStyle=source.fontStyle;text.fontSize=source.fontSize;
            text.alignment=source.alignment;text.lineSpacing=source.lineSpacing;
            text.supportRichText=source.supportRichText;text.resizeTextForBestFit=source.resizeTextForBestFit;
            text.resizeTextMinSize=source.resizeTextMinSize;text.resizeTextMaxSize=source.resizeTextMaxSize;
            text.horizontalOverflow=source.horizontalOverflow;text.verticalOverflow=source.verticalOverflow;
            var originalShadow=source.GetComponent<Shadow>();
            if(originalShadow!=null)
            {
                var shadow=go.AddComponent<Shadow>();shadow.effectColor=originalShadow.effectColor;
                shadow.effectDistance=originalShadow.effectDistance;shadow.useGraphicAlpha=originalShadow.useGraphicAlpha;
            }
            text.enabled=false;label=text;template=source;
        }
        catch{UnityEngine.Object.Destroy(go);throw;}
    }
    private static void DestroyLabel()
    {if(label!=null)UnityEngine.Object.Destroy(label.gameObject);label=null;template=null;}
}

public sealed class CommanderControlHintRunner:MonoBehaviour
{
    public CommanderControlHintRunner(IntPtr pointer):base(pointer){}
    private void LateUpdate()=>CommanderControlHint.Tick();
    private void OnDestroy()=>CommanderControlHint.Shutdown();
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.SwitchAIDriverControlMode))]
internal static class CommanderControlSwitchPatch
{
    private static void Postfix(Vehicle __instance,bool __runOriginal)
    {if(__runOriginal)CommanderControlHint.FromVehicle(__instance);}
}
[HarmonyPatch(typeof(Hint),nameof(Hint.Display))]
internal static class CommanderControlDisplayPatch
{
    private static bool Prefix(string __0,float __1,bool __2)=>CommanderControlHint.Display(__0,__1,__2);
}
