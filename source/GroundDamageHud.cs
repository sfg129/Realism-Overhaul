using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ERRFO;

// Display reads independent health only; the native pool remains available to AI/repair code.
internal static class GroundDamageHud
{
    private sealed class Cell
    {
        internal readonly GroundPartHealth Part;
        internal readonly Image Icon;
        internal int Last = -1;
        internal Cell(GroundPartHealth part, Image icon) { Part=part; Icon=icon; }
    }
    private static readonly List<Cell> cells = new();
    private static GroundMotion.State? state;
    private static VehicleGUI? gui;
    private static RectTransform? root,compassFrame;
    private static int partCount;
    private static bool ready,failed,savedTrack,savedWheel;
    private static float next;

    internal static void Initialize()
    {
        if(!Compatibility.HasHook(nameof(GroundDamageHudPatch)))
            throw new InvalidOperationException("VehicleGUI.UpdateDamageGUI hook unavailable");
        ready=true; failed=false; next=0;
    }
    internal static void Shutdown() { ready=false; Clear(); }
    internal static void Tick()
    {
        if(!ready||failed)return;
        try
        {
            if(Time.unscaledTime<next)return;
            next=Time.unscaledTime+.1f;
            var vehicle=PlayerController.currentController?.ControlledCharacter?.GetCurrentVehicle();
            var current=GroundMotion.FindVehicle(vehicle);
            if(current==null||current.Parts.Count==0) { Clear(); return; }
            // instance is a lazy native getter that dereferences PlayerGUI even in menus.
            // Read only the existing instance; normal game UI creation owns initialization.
            var owner=VehicleGUI._this;
            if(owner==null||owner.status_Panel==null||!owner.status_Panel.activeInHierarchy)
            { Clear(); return; }
            var parent=owner.compass?.parent;
            if(owner.trackDamage==null||owner.wheelDamage==null||owner.trackDamage.transform.parent==null||parent==null||!NativeVehicleViews.Is<RectTransform>(parent))
            {
                Clear();
                Compatibility.Report("GroundDamageHud","ui-resources","WAITING","native UI is not ready; retry while in vehicle");
                return;
            }
            if(!ReferenceEquals(current,state)||gui==null||gui.Pointer!=owner.Pointer||root==null||compassFrame==null||compassFrame.Pointer!=parent.Pointer||partCount!=current.Parts.Count)
            { Clear(); Build(owner,current); }
            Refresh();
        }
        catch(Exception error) { Disable(error); }
    }
    internal static void AfterNative(Vehicle vehicle)
    {
        if(!ready||failed||root==null||state==null||gui==null||vehicle==null||vehicle.Pointer!=state.Vehicle.Pointer)return;
        try
        {
            // Save the freshly evaluated native state before hiding pooled mobility icons.
            savedTrack=gui.trackDamage.enabled; savedWheel=gui.wheelDamage.enabled;
            Refresh();
        }
        catch(Exception error) { Disable(error); }
    }
    private static void Disable(Exception error)
    {
        failed=true;
        Compatibility.Cleanup("GroundDamageHud",Clear);
        Compatibility.Error("GroundDamageHud","display-disabled-native-retained",error);
    }
    private static void Clear()
    {
        try
        {
            if(gui!=null)
            {
                if(gui.trackDamage!=null)gui.trackDamage.enabled=savedTrack;
                if(gui.wheelDamage!=null)gui.wheelDamage.enabled=savedWheel;
            }
        }
        finally
        {
            if(root!=null)UnityEngine.Object.Destroy(root.gameObject);
            root=null; compassFrame=null; gui=null; state=null; cells.Clear(); partCount=0;
        }
    }
    private static void Build(VehicleGUI owner,GroundMotion.State current)
    {
        if(owner.trackDamage==null||owner.wheelDamage==null)
            throw new InvalidOperationException("Native mobility icons missing");
        gui=owner; state=current; partCount=current.Parts.Count;
        savedTrack=owner.trackDamage.enabled; savedWheel=owner.wheelDamage.enabled;
        // compass is the rotating inner image. Attach to its stationary frame.
        compassFrame=owner.compass?.parent?.TryCast<RectTransform>()
            ??throw new InvalidOperationException("Native compass frame missing");
        root=Rect("ERRFO independent running gear",compassFrame,0,0,56,22);
        root.anchorMin=root.anchorMax=new Vector2(0,.5f); root.pivot=new Vector2(1,.5f);
        int wheelRows=0;
        for(int side=0;side<2;side++)
        {
            var wheels=current.Parts.Where(p=>!p.Track&&p.Side==side)
                .OrderByDescending(p=>p.LocalZ).ToArray();
            wheelRows=Math.Max(wheelRows,wheels.Length);
            for(int i=0;i<wheels.Length;i++)AddCell(wheels[i],i,owner.wheelDamage);
        }
        bool tracks=false;
        foreach(var part in current.Parts)
            if(part.Track) { AddCell(part,wheelRows,owner.trackDamage); tracks=true; }
        if(cells.Count!=current.Parts.Count)throw new InvalidOperationException("Independent health/layout count mismatch");
        root.sizeDelta=new Vector2(56,22+32*(wheelRows+(tracks?1:0)-1));
        Position();
        Compatibility.Report("GroundDamageHud",current.Vehicle.name,"APPLIED",$"independent icons={cells.Count};wheel rows={wheelRows};tracks={tracks};left of compass;22px native icons;colors only");
    }
    private static void AddCell(GroundPartHealth part,int row,Image original)
    {
        float x=part.Side==0?-17:17,y=-11-row*32;
        var rect=Rect(part.Track?"track":"wheel",root!,x,y,22,22);
        var icon=rect.gameObject.AddComponent<Image>(); icon.sprite=original.sprite;
        icon.preserveAspect=true; icon.raycastTarget=false;
        var shadow=rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor=new Color(.03f,.04f,.04f,.7f);shadow.effectDistance=new Vector2(1,-1);
        shadow.useGraphicAlpha=true;
        cells.Add(new Cell(part,icon));
    }
    private static void Position()
    {
        if(root==null||compassFrame==null)return;
        // Few parts are centered beside the compass. Long lists grow downwards
        // from its top edge instead of clipping above the screen.
        float height=compassFrame.rect.height;
        if(!float.IsFinite(height)||height<=0)return;
        var desired=new Vector2(-16,-Math.Max(0,(root.sizeDelta.y-height)*.5f));
        if(root.anchoredPosition.x!=desired.x||root.anchoredPosition.y!=desired.y)
            root.anchoredPosition=desired;
    }
    private static void Refresh()
    {
        if(root==null||gui==null)return;
        Position();
        foreach(var cell in cells)
        {
            int percent=GroundDamageHudPolicy.Percent(cell.Part.Life,cell.Part.Maximum);
            if(percent==cell.Last)continue;
            cell.Last=percent;
            var color=percent==0?new Color(1,.22f,.15f,1):percent==100?new Color(.9f,.94f,.9f,1):Color.Lerp(new Color(1,.3f,.12f,1),new Color(1,.87f,.3f,1),percent/100f);
            cell.Icon.color=color;
        }
        gui.trackDamage.enabled=false; gui.wheelDamage.enabled=false;
    }
    private static RectTransform Rect(string name,Transform parent,float x,float y,float width,float height)
    {
        var go=new GameObject(name); go.layer=parent.gameObject.layer;
        try
        {
            var rect=go.AddComponent<RectTransform>(); rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=new Vector2(.5f,1); rect.pivot=new Vector2(.5f,.5f);
            rect.anchoredPosition=new Vector2(x,y); rect.sizeDelta=new Vector2(width,height); rect.localScale=Vector3.one;
            return rect;
        }
        catch { UnityEngine.Object.Destroy(go); throw; }
    }

}

[HarmonyPatch(typeof(VehicleGUI),nameof(VehicleGUI.UpdateDamageGUI))]
internal static class GroundDamageHudPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __0)=>GroundDamageHud.AfterNative(__0);
}

