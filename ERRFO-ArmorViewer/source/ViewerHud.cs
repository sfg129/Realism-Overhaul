using Corvostudio.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ERRFOArmorViewer;

// Native screen UI, independent of IMGUI repaint order, tint, clipping groups
// and temporary vehicle selection. No input controls or raycaster are added.
internal sealed class ViewerHud : IDisposable
{
    private GameObject? root;
    private CanvasScaler? scaler;
    private Text? typeLabel,simulationLabel,thicknessLabel,geometricLabel,requiredLabel,armorLegend,exteriorLegend;
    private readonly List<Text> labels=new();
    private readonly List<Image> scaleColors=new();
    private readonly List<Text> scaleSteps=new();
    private readonly List<Image> exteriorColors=new();
    private readonly List<Text> exteriorSteps=new();
    private Font? font;
    private bool fontLocked;
    private float nextFont;
    private int screenHeight=-1;
    private float[]? scaleValues;
    private float[]? exteriorValues;
    private ArmorReadout? lastReadout;
    private PlateKind? lastType;
    private ViewerText? language;
    internal string State {get;private set;}="pending";

    internal void Tick(VehicleView? legend,PlateKind? plateType,ArmorReadout? readout,bool simulation)
    {
        if(root==null)Build(simulation);
        if(screenHeight!=Screen.height)
        {screenHeight=Screen.height;scaler!.scaleFactor=Mathf.Clamp(screenHeight/1080f,.7f,1.6f);}
        if((!fontLocked||font==null)&&Time.unscaledTime>=nextFont)
        {
            nextFont=Time.unscaledTime+.5f;
            var hintFont=Hint.instance?.fadeText?.font;
            var candidate=hintFont;
            if(candidate==null&&font==null)
                foreach(var loaded in Resources.FindObjectsOfTypeAll<Font>())if(loaded!=null){candidate=loaded;break;}
            if(candidate!=null&&(font==null||font.Pointer!=candidate.Pointer))
            {font=candidate;foreach(var label in labels)label.font=font;}
            fontLocked=hintFont!=null&&font!=null;
            State=font!=null?"canvas-ready":"canvas-waiting-font";
        }
        var text=ViewerText.Current;
        if(language!=text||lastReadout!=readout||lastType!=plateType)
        {
            language=text;lastReadout=readout;lastType=plateType;
            armorLegend!.text=text.Main;
            exteriorLegend!.text=text.Outside;
            typeLabel!.text=plateType switch {PlateKind.Main=>text.Main,PlateKind.Exterior=>text.Outside,_=>""};
            thicknessLabel!.text=readout is {} value?text.Normal+"  "+ArmorReadout.Mm(value.Thickness):"";
            geometricLabel!.text=readout is {} los?text.Geometric+"  "+ArmorReadout.Mm(los.Geometric):"";
            requiredLabel!.text=readout is {} needed?text.Required+"  "+ArmorReadout.Mm(needed.Required):"";
            if(simulationLabel!=null)simulationLabel.text=readout is {} sim?text.Simulated+"  "+ArmorReadout.Mm(sim.Simulated):"";
        }
        // Retain the last scale during rebuilds and selection gaps. A missing
        // temporary legend must never hide the panel or erase its UI objects.
        if(legend!=null)
        {
            if(!ReferenceEquals(scaleValues,legend.ArmorSteps))
            {scaleValues=legend.ArmorSteps;Scale(scaleColors,scaleSteps,legend.ArmorColors,scaleValues,legend.ScaleSaturated);}
            if(!ReferenceEquals(exteriorValues,legend.ExteriorSteps))
            {exteriorValues=legend.ExteriorSteps;Scale(exteriorColors,exteriorSteps,legend.ExteriorColors,exteriorValues,legend.ExteriorSaturated);}
        }
    }
    private void Build(bool simulation)
    {
        Dispose();
        root=new GameObject("ERRFO viewer HUD"){hideFlags=HideFlags.HideAndDontSave,layer=5};
        try
        {
            var rect=root.AddComponent<RectTransform>();
            var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=32760;canvas.overrideSorting=true;canvas.pixelPerfect=true;
            scaler=root.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
            var group=root.AddComponent<CanvasGroup>();group.alpha=1;group.interactable=false;group.blocksRaycasts=false;group.ignoreParentGroups=true;
            UnityEngine.Object.DontDestroyOnLoad(root);
            var panel=Rect("panel",rect,0,0,420,simulation?272:246);
            panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(1,1);panel.anchoredPosition=new Vector2(-20,-70);
            Fill(panel,new Color(.055f,.075f,.095f,.76f));
            armorLegend=Label("main legend",panel,12,7,396,20,14);
            Legend(panel,28,ArmorPalette.Count,scaleColors,scaleSteps);
            exteriorLegend=Label("exterior legend",panel,12,68,396,20,14);
            Legend(panel,89,ArmorPalette.Count,exteriorColors,exteriorSteps);
            typeLabel=Label("type",panel,12,137,396,24,18);
            if(simulation)simulationLabel=Label("simulation",panel,12,238,396,24,16);
            thicknessLabel=Label("armor thickness",panel,12,163,396,24,16);
            geometricLabel=Label("geometric LOS",panel,12,188,396,24,16);
            requiredLabel=Label("damage entry LOS",panel,12,213,396,24,16);
            var point=Rect("aim point",rect,0,0,4,4);point.anchorMin=point.anchorMax=point.pivot=new Vector2(.5f,.5f);point.anchoredPosition=Vector2.zero;Fill(point,Color.white);
            nextFont=0;State="canvas-waiting-font";
            Plugin.Instance.Log.LogInfo("ARMOR VIEWER HUD READY: independent screen-space canvas;sortingOrder=32760;input=none;temporary legend not required.");
        }
        catch{Dispose();throw;}
    }
    private static RectTransform Rect(string name,Transform parent,float x,float y,float width,float height)
    {
        var go=new GameObject("ERRFO viewer "+name){layer=5};
        var rect=go.AddComponent<RectTransform>();rect.SetParent(parent,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
        rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);return rect;
    }
    private static Image Fill(RectTransform rect,Color color)
    {var image=rect.gameObject.AddComponent<Image>();image.raycastTarget=false;image.color=color;return image;}
    private Text Label(string name,Transform parent,float x,float y,float width,float height,int size)
    {
        var text=Rect(name,parent,x,y,width,height).gameObject.AddComponent<Text>();
        text.raycastTarget=false;text.fontSize=size;text.color=Color.white;
        text.supportRichText=false;text.resizeTextForBestFit=true;text.resizeTextMinSize=10;text.resizeTextMaxSize=size;text.alignment=TextAnchor.UpperLeft;
        text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;
        labels.Add(text);return text;
    }
    private void Legend(Transform parent,float y,int count,List<Image> colors,List<Text> steps)
    {
        float width=396f/count;
        for(int i=0;i<count;i++)
        {
            colors.Add(Fill(Rect("scale",parent,12+i*width,y,width-2,12),VehicleView.Palette(i,count)));
            steps.Add(Label("thickness",parent,12+i*width,y+15,width,22,14));
        }
    }
    private static void Scale(List<Image> colors,List<Text> steps,Color[] palette,float[] values,bool saturated)
    {
        for(int i=0;i<colors.Count;i++)
        {if(i<palette.Length)colors[i].color=palette[i];steps[i].text=i<values.Length?(saturated&&i==values.Length-1?"≥":"")+ArmorReadout.Round(values[i]).ToString("0.00"):"";}
    }
    public void Dispose()
    {
        if(root!=null){root.SetActive(false);UnityEngine.Object.Destroy(root);}
        root=null;scaler=null;typeLabel=simulationLabel=thicknessLabel=geometricLabel=requiredLabel=armorLegend=exteriorLegend=null;font=null;
        labels.Clear();scaleColors.Clear();scaleSteps.Clear();exteriorColors.Clear();exteriorSteps.Clear();
        scaleValues=exteriorValues=null;lastReadout=null;language=null;lastType=null;screenHeight=-1;nextFont=0;fontLocked=false;State="closed";
    }
}
