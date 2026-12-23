using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Corvostudio.SettingsData;
using UnityEngine.InputSystem;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;
using NativeIterator=Il2CppSystem.Collections.IEnumerator;

namespace ERRFO;

internal static class OverhaulSettingsPage
{
    private sealed record Row(RectTransform Root,Selectable Control,Text Label,CanvasGroup Group);
    private sealed class View
    {
        internal readonly SettingsGUI_V2 Gui;
        internal readonly Languages BuiltLanguage=Language.currentlanguage;
        internal View(SettingsGUI_V2 gui)=>Gui=gui;
        // Keep data/delegates alive for exactly the lifetime of the displayed page.
        internal readonly List<Row> Rows=new(DisplayOrder.Length);
        internal readonly List<object> Callbacks=new(DisplayOrder.Length*2);
        internal bool Updating;
        internal int SyncedRevision=-1,SyncedGridRevision=-1,SyncedCoverRevision=-1,SyncedHullRevision=-1;
    }
    private const int Cover=7,HullRange=8;
    private static readonly int[] DisplayOrder={Cover,HullRange,4,6,0,1,5,2,3};
    private static int Revision(int index)=>index switch
    {
        Cover=>CoverOrderSettings.Revision,HullRange=>HullMgRangeSettings.Revision,4=>MapGridOverlay.Revision,_=>DebrisSettings.Revision
    };
    private static int DropdownIndex(int index)=>index switch
    {
        Cover=>CoverOrderSettings.Index,HullRange=>HullMgRangeSettings.Index,4=>MapGridOverlay.Type,2=>DebrisSettings.CountIndex,
        5=>DebrisSettings.RadiusIndex,3=>DebrisSettings.LifetimeIndex,
        _=>throw new ArgumentOutOfRangeException(nameof(index))
    };
    internal static bool IsToggle(int index)=>index is 0 or 1 or 6;
    private static View? current;
    private static SettingsGUI_V2? buildingGui;
    private static int buildGeneration;
    private static bool lifecycleRegistered;
    internal static void Append(SettingsGUI_V2 gui)
    {
        // The selected tab survives a pause-menu close. Navigation alone is not
        // a reopen notification, and the stock iterator factory can be inlined.
        if(!lifecycleRegistered)
        {ClassInjector.RegisterTypeInIl2Cpp<OverhaulSettingsLifecycle>();lifecycleRegistered=true;}
        if(gui.GetComponent<OverhaulSettingsLifecycle>()==null)
            gui.gameObject.AddComponent<OverhaulSettingsLifecycle>();
        var pages=gui.settingsMenus;if(pages==null||pages.Length==0)return;
        foreach(var page in pages)if(page.pageName_id==OverhaulSettingsText.PageKey)return;
        var expanded=new Il2CppReferenceArray<SettingsPageData>(pages.Length+1);
        for(int i=0;i<pages.Length;i++)expanded[i]=pages[i];
        var added=new SettingsPageData(SettingsPage.settings){pageName_id=OverhaulSettingsText.PageKey};
        expanded[pages.Length]=added;gui.settingsMenus=expanded;
    }
    internal static bool IsOurs(SettingsGUI_V2 gui)
    {
        var pages=gui.settingsMenus;int index=SettingsGUI_V2.currentOpenedMenu;
        return pages!=null&&index>=0&&index<pages.Length&&pages[index].pageName_id==OverhaulSettingsText.PageKey;
    }
    internal static void Open(SettingsGUI_V2 gui,bool first,bool preserve)
    {
        if(!gui.isActiveAndEnabled)return;
        gui.fillingRoutine=gui.StartCoroutine(Build(gui,first,preserve).WrapToIl2Cpp());
    }
    internal static IEnumerator Build(SettingsGUI_V2 gui,bool first,bool preserve)
    {
        // Selected objects may be Unity fake-null after the stock page was
        // destroyed. Never read their transform to recover a row index.
        current=null;buildingGui=gui;int generation=++buildGeneration;
        try
        {
        if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
        if(gui.fillingRoutine!=null)gui.StopCoroutine(gui.fillingRoutine);
        LocalizationManager.FormatAndApplyText(gui.title,OverhaulSettingsText.Title,LocalizationManager.TextMode.normal);
        if(gui.l_button!=null)gui.l_button.gameObject.SetActive(SettingsGUI_V2.currentOpenedMenu>0);
        if(gui.r_button!=null)gui.r_button.gameObject.SetActive(gui.settingsMenus!=null&&SettingsGUI_V2.currentOpenedMenu+1<gui.settingsMenus.Length);
        gui.contentPage.gameObject.SetActive(false);
        gui.ClearContentPage();
        return Fill(gui,first,generation);
        }
        catch{CompleteBuild(gui,generation);throw;}
    }
    private static bool OwnsBuild(SettingsGUI_V2? gui,int generation)
        =>generation==buildGeneration&&buildingGui==gui;
    private static void CompleteBuild(SettingsGUI_V2? gui,int generation)
    {
        if(!OwnsBuild(gui,generation))return;
        buildingGui=null;
        if(gui!=null)gui.fillingRoutine=null;
    }
    internal static void Suspend(SettingsGUI_V2 gui,bool leavePage=false)
    {
        // Unity stops coroutines when the parent menu is disabled. Invalidate
        // the ticket as well, so a stopped/late iterator cannot publish a view.
        if(buildingGui==gui){buildingGui=null;++buildGeneration;}
        if(leavePage&&current?.Gui==gui)current=null;
    }
    private static IEnumerator Fill(SettingsGUI_V2 gui,bool first,int generation)
    {
        yield return null;
        if(!OwnsBuild(gui,generation))yield break;
        if(gui==null||!gui.isActiveAndEnabled||!IsOurs(gui))
        {CompleteBuild(gui,generation);yield break;}
        try{Create(gui,first);}
        catch(Exception e)
        {
            current=null;gui.fillingRoutine=null;
            if(gui.contentPage!=null)gui.contentPage.gameObject.SetActive(true);
            Compatibility.Error("OverhaulSettings","create controls",e);
        }
        finally{CompleteBuild(gui,generation);}
    }
    private static void Create(SettingsGUI_V2 gui,bool first)
    {
        var view=new View(gui);current=view;
        AddToggle(0,DebrisSettings.Physics);
        AddToggle(1,DebrisSettings.Mutual);
        AddDropdown(2,DebrisSettings.CountIndex,DebrisSettings.Counts,false);
        AddDropdown(3,DebrisSettings.LifetimeIndex,DebrisSettings.Lifetimes,true);
        AddDropdown(4,MapGridOverlay.Type,new[]{0,1,2},false);
        AddDropdown(5,DebrisSettings.RadiusIndex,DebrisSettings.Radii,false);
        AddToggle(6,DebrisSettings.Enabled);
        AddDropdown(Cover,CoverOrderSettings.Index,CoverOrderSettings.Durations,false);
        AddDropdown(HullRange,HullMgRangeSettings.Index,HullMgRangeSettings.Ranges,false);
        for(int position=0;position<DisplayOrder.Length;position++)
            view.Rows[DisplayOrder[position]].Root.SetSiblingIndex(position);
        if(gui.contentPage.TryCast<RectTransform>() is {} rect)
        {
            rect.anchorMin=new Vector2(0,1);rect.anchorMax=new Vector2(1,1);rect.pivot=new Vector2(0,1);
            var size=rect.sizeDelta;size.x=0;rect.sizeDelta=size;rect.anchoredPosition=Vector2.zero;
        }
        Sync(view);
        gui.contentPage.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        var scroll=gui.contentPage.GetComponentInParent<ScrollRect>();
        if(scroll!=null){scroll.StopMovement();scroll.verticalNormalizedPosition=1;}
        if(gui.leftScrollbar!=null){gui.leftScrollbar.interactable=true;gui.leftScrollbar.value=1;}
        if(gui.l_button!=null)gui.l_button.interactable=true;
        gui.fillingRoutine=null;
        ResourcesManager.SetSelectableSelected(view.Rows[DisplayOrder[0]].Control.gameObject);
        

        Row AddRow(string prefabName,int index)
        {
            // Reuse stock visuals, but own the UnityEvent bindings directly.
            // SettingSelectable.Create's nested event/data objects are unnecessary
            // for a page whose values live in our own configuration.
            var prefab=ItemsDatabase.Load(prefabName,"er2gui","")?.TryCast<GameObject>()
                ??throw new InvalidOperationException("Missing native settings prefab: "+prefabName);
            var row=UnityEngine.Object.Instantiate(prefab,gui.contentPage,false);
            row.name="RO option "+index;
            var root=row.TryCast<RectTransform>()??row.transform.TryCast<RectTransform>()
                ??throw new InvalidOperationException("Settings row rectangle missing");
            root.localScale=Vector3.one;root.anchorMin=new Vector2(0,1);root.anchorMax=new Vector2(1,1);root.pivot=new Vector2(.5f,.5f);
            root.sizeDelta=new Vector2(-20,60);
            var label=root.GetChild(0).GetComponent<Text>()??throw new InvalidOperationException("Settings label missing");
            label.raycastTarget=false;
            var control=IsToggle(index)?root.GetChild(1).GetComponent<Toggle>()?.TryCast<Selectable>():root.GetChild(1).GetComponent<Dropdown>()?.TryCast<Selectable>();
            if(control==null)throw new InvalidOperationException("Settings control missing");
            var group=row.GetComponent<CanvasGroup>()??row.AddComponent<CanvasGroup>();
            group.interactable=true;group.blocksRaycasts=true;
            var result=new Row(root,control,label,group);view.Rows.Add(result);return result;
        }
        void AddToggle(int index,bool initial)
        {
            var row=AddRow("Settings_Toggle",index);var control=row.Control.Cast<Toggle>();
            var rect=control.transform.Cast<RectTransform>();
            rect.localScale=Vector3.one;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.anchoredPosition=Vector2.zero;rect.sizeDelta=Vector2.zero;
            var hit=control.GetComponent<Image>()??control.gameObject.AddComponent<Image>();
            // Fully transparent Images may be culled before GraphicRaycaster
            // sees them. Keep an imperceptible alpha and disable transparent culling.
            hit.color=new Color(1,1,1,.001f);hit.raycastTarget=true;hit.canvasRenderer.cullTransparentMesh=false;
            if(rect.childCount>0&&rect.GetChild(0).TryCast<RectTransform>() is {} background)
            {background.anchorMin=background.anchorMax=new Vector2(1,.5f);background.anchoredPosition=new Vector2(-70,0);}
            control.onValueChanged=new Toggle.ToggleEvent();
            Action<bool> callback=value=>Change(view,index,value.ToString());
            var native=DelegateSupport.ConvertDelegate<UnityAction<bool>>(callback)!;
            view.Callbacks.Add(callback);view.Callbacks.Add(native);control.onValueChanged.AddListener(native);
            control.SetIsOnWithoutNotify(initial);
        }
        void AddDropdown(int index,int initial,int[] values,bool lifetime)
        {
            string Option(int value)=>index==4?OverhaulSettingsText.GridOption(value):value<0?OverhaulSettingsText.Unlimited(lifetime||index is 5 or Cover or HullRange):value.ToString(System.Globalization.CultureInfo.InvariantCulture)+(index is 5 or HullRange?"m":lifetime?"s":"");
            var row=AddRow("Settings_Dropdown",index);var control=row.Control.Cast<Dropdown>();
            var rect=control.transform.Cast<RectTransform>();rect.localScale=Vector3.one;
            // Keep the stock 130x35 rectangle and right edge. Only a genuinely
            // wider localized option may expand it; do not widen every language.
            if(control.captionText is {} caption)
            {
                float width=rect.sizeDelta.x;
                string prior=caption.text;
                foreach(int value in values)
                {
                    caption.text=Option(value);
                    width=Math.Max(width,Mathf.Ceil(caption.preferredWidth+40));
                }
                caption.text=prior;
                float extra=width-rect.sizeDelta.x;
                var position=rect.anchoredPosition;position.x-=extra*.5f;rect.anchoredPosition=position;
                var size=rect.sizeDelta;size.x=width;rect.sizeDelta=size;
            }
            if(control.targetGraphic is {} graphic){graphic.raycastTarget=true;graphic.canvasRenderer.cullTransparentMesh=false;}
            if(control.template!=null)control.template.gameObject.SetActive(false);
            var options=new Il2CppSystem.Collections.Generic.List<Dropdown.OptionData>();
            foreach(int value in values)options.Add(new Dropdown.OptionData(Option(value)));
            control.options=options;control.onValueChanged=new Dropdown.DropdownEvent();
            Action<int> callback=value=>Change(view,index,value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var native=DelegateSupport.ConvertDelegate<UnityAction<int>>(callback)!;
            view.Callbacks.Add(callback);view.Callbacks.Add(native);control.onValueChanged.AddListener(native);
            control.SetValueWithoutNotify(initial);control.RefreshShownValue();
        }
    }
    private static void Change(View view,int index,string eventValue)
    {
        if(current!=view||view.Updating||view.Gui==null||!IsOurs(view.Gui)){return;}
        try
        {
            // Read the value on the native widget before any synchronization.
            // Do not rely on primitive arguments crossing the IL2CPP delegate bridge.
            // A stock Refresh must also not overwrite this in-progress value.
            if(index!=Cover&&index!=HullRange&&!DebrisSettings.Initialized)throw new InvalidOperationException("Debris configuration is not bound");
            int revision=Revision(index);bool expectedBool=false;int expectedInt=0;bool unchanged;
            if(IsToggle(index))
            {
                expectedBool=view.Rows[index].Control.Cast<Toggle>().isOn;
                bool committed=index==6?DebrisSettings.Enabled:index==0?DebrisSettings.Physics:DebrisSettings.Mutual;
                if(expectedBool==committed&&bool.TryParse(eventValue,out bool eventBool)&&eventBool!=committed)
                {expectedBool=eventBool;}
                unchanged=expectedBool==committed;
            }
            else
            {
                expectedInt=view.Rows[index].Control.Cast<Dropdown>().value;
                int committed=DropdownIndex(index);
                int optionCount=index==HullRange?HullMgRangeSettings.Ranges.Length:index==Cover?CoverOrderSettings.Durations.Length:index==4?3:index==2?DebrisSettings.Counts.Length:index==5?DebrisSettings.Radii.Length:DebrisSettings.Lifetimes.Length;
                if(expectedInt==committed&&int.TryParse(eventValue,out int eventInt)&&eventInt>=0&&eventInt<optionCount&&eventInt!=committed)
                {expectedInt=eventInt;}
                unchanged=expectedInt==committed;
            }
            
            if(unchanged){Sync(view);return;}
            switch(index)
            {
                case Cover:CoverOrderSettings.Set(expectedInt);break;
                case HullRange:HullMgRangeSettings.Set(expectedInt);break;
                case 6:DebrisSettings.SetEnabled(expectedBool);break;
                case 0:DebrisSettings.SetPhysics(expectedBool);break;
                case 1:DebrisSettings.SetMutual(expectedBool);break;
                case 2:DebrisSettings.SetCount(expectedInt);break;
                case 3:DebrisSettings.SetLifetime(expectedInt);break;
                case 4:MapGridOverlay.SetType(expectedInt);break;
                case 5:DebrisSettings.SetRadius(expectedInt);break;
                default:throw new ArgumentOutOfRangeException(nameof(index));
            }
            bool matches=index switch
            {
                6=>DebrisSettings.Enabled==expectedBool,0=>DebrisSettings.Physics==expectedBool,1=>DebrisSettings.Mutual==expectedBool,
                _=>DropdownIndex(index)==expectedInt
            };
            if(!matches||Revision(index)<=revision)
            {Sync(view);return;}
            Sync(view);
        }
        catch(Exception e){Compatibility.Error("OverhaulSettings","apply option",e);}
    }
    private static void Sync(View view)
    {
        if(view.Rows.Count!=DisplayOrder.Length||view.Gui==null)return;
        view.Updating=true;
        try
        {
            float y=-12;
            for(int order=0;order<view.Rows.Count;order++)
            {
                int i=DisplayOrder[order];
                if(i==6)y-=8; // Separate general preferences from the casing group.
                var row=view.Rows[i];bool enabled=i is Cover or HullRange or 4 or 6||DebrisSettings.Enabled&&(i!=1||DebrisSettings.Physics);
                row.Control.interactable=enabled;row.Group.alpha=enabled?1:.4f;
                row.Group.interactable=enabled;row.Group.blocksRaycasts=enabled;
                bool warning=i==1?DebrisSettings.Mutual:i==2?DebrisSettings.CountWarning:i==3?DebrisSettings.LifetimeWarning:i==5&&DebrisSettings.RadiusWarning;
                LocalizationManager.FormatAndApplyText(row.Label,i==HullRange?OverhaulSettingsText.HullRangeLabel(Language.currentlanguage):i==Cover?OverhaulSettingsText.CoverLabel(Language.currentlanguage):i==4?OverhaulSettingsText.GridLabel:i==6?OverhaulSettingsText.EnabledLabel:i==5?OverhaulSettingsText.RadiusLabel(warning):OverhaulSettingsText.Label(i,warning),LocalizationManager.TextMode.normal);
                // The stock single-line label has lineSpacing=0.6. Reusing it
                // for a warning line overlaps CJK glyphs even in a taller row.
                row.Label.lineSpacing=1.2f;row.Label.resizeTextForBestFit=false;
                row.Label.fontSize=19;row.Label.alignment=TextAnchor.MiddleLeft;
                if(row.Control.TryCast<Toggle>() is {} toggle)toggle.SetIsOnWithoutNotify(i==6?DebrisSettings.Enabled:i==0?DebrisSettings.Physics:DebrisSettings.Mutual);
                else if(row.Control.TryCast<Dropdown>() is {} dropdown)
                {
                    if(!enabled)dropdown.Hide();
                    dropdown.SetValueWithoutNotify(DropdownIndex(i));
                    dropdown.RefreshShownValue();
                }
                // Native GetHeight is only 23px for a toggle, but its actual
                // selectable is ~53px. Explicit rows prevent overlap/clipping.
                float reserve=row.Control.TryCast<Dropdown>() is {} drop
                    ?Math.Max(151,drop.transform.Cast<RectTransform>().sizeDelta.x+21):151;
                if(row.Label.transform.TryCast<RectTransform>() is {} measureRect)
                {measureRect.anchorMin=new Vector2(0,.5f);measureRect.anchorMax=new Vector2(1,.5f);measureRect.sizeDelta=new Vector2(-reserve,160);}
                float height=Math.Max(50,row.Label.preferredHeight+12);
                var size=row.Root.sizeDelta;size.y=height;row.Root.sizeDelta=size;
                row.Root.anchoredPosition=new Vector2(0,y-height*.5f);
                if(row.Label.transform.TryCast<RectTransform>() is {} labelRect)
                {labelRect.anchorMin=new Vector2(0,.5f);labelRect.anchorMax=new Vector2(1,.5f);labelRect.anchoredPosition=new Vector2(6-reserve*.5f,0);labelRect.sizeDelta=new Vector2(-reserve,height-10);}
                y-=height+6;
            }
            if(view.Gui.contentPage.TryCast<RectTransform>() is {} content)
            {var size=content.sizeDelta;size.y=-y+8;content.sizeDelta=size;}
            view.SyncedRevision=DebrisSettings.Revision;view.SyncedGridRevision=MapGridOverlay.Revision;view.SyncedCoverRevision=CoverOrderSettings.Revision;view.SyncedHullRevision=HullMgRangeSettings.Revision;
        }
        finally{view.Updating=false;}
    }
    
    
    internal static bool Refresh(SettingsGUI_V2? gui,bool reopening=false)
    {
        if(gui==null||!IsOurs(gui))return false;
        // Consume this tab even when its controls are gone. Falling through to
        // stock Refresh builds an empty stock SettingsPage.settings instead.
        if(!gui.isActiveAndEnabled||buildingGui==gui)return true;
        var view=current;
        bool valid=view!=null&&view.Gui==gui&&view.BuiltLanguage==Language.currentlanguage&&view.Rows.Count==DisplayOrder.Length&&gui.contentPage!=null;
        if(valid)foreach(var row in view!.Rows)
            if(row.Root==null||row.Control==null||row.Label==null||row.Group==null||row.Root.parent!=gui.contentPage)
            {valid=false;break;}
        if(!valid){Open(gui,false,true);return true;}
        bool hidden=!gui.contentPage!.gameObject.activeSelf;
        if(reopening||hidden||view!.SyncedRevision!=DebrisSettings.Revision||view.SyncedGridRevision!=MapGridOverlay.Revision||view.SyncedCoverRevision!=CoverOrderSettings.Revision||view.SyncedHullRevision!=HullMgRangeSettings.Revision)Sync(view!);
        if(hidden)gui.contentPage.gameObject.SetActive(true);
        return true;
    }
}

// No Update/GUI polling: one deferred check per menu activation, after the
// stock enable handlers. Existing live controls are reused on ordinary reopen.
public sealed class OverhaulSettingsLifecycle:MonoBehaviour
{
    public OverhaulSettingsLifecycle(IntPtr p):base(p){}
    private Coroutine? pending;
    private void OnEnable()
        =>QueueRestore();
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void QueueRestore()
    {
        try{if(isActiveAndEnabled&&pending==null)pending=StartCoroutine(Restore().WrapToIl2Cpp());}
        catch(Exception e){Compatibility.Error("OverhaulSettings","schedule reopen",e);}
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private IEnumerator Restore()
    {
        yield return null;
        pending=null;
        try
        {
            var gui=GetComponent<SettingsGUI_V2>();
            if(isActiveAndEnabled&&gui!=null)OverhaulSettingsPage.Refresh(gui,true);
        }
        catch(Exception e){Compatibility.Error("OverhaulSettings","restore reopened page",e);}
    }
    private void OnDisable()
    {
        try
        {
            if(pending!=null){StopCoroutine(pending);pending=null;}
            var gui=GetComponent<SettingsGUI_V2>();
            if(gui!=null)OverhaulSettingsPage.Suspend(gui);
        }
        catch(Exception e){Compatibility.Error("OverhaulSettings","suspend page",e);}
    }
}

[HarmonyPatch(typeof(Pause),nameof(Pause.SetPause))]
internal static class OverhaulSettingsPause
{
    private static void Postfix(bool __0)
    {
        if(!__0)return;
        try
        {
            // Also cover pause menus hidden through a Canvas rather than a
            // GameObject disable. Coalesce with OnEnable's deferred check.
            var gui=SettingsGUI_V2.instance;
            if(gui==null||!gui.isActiveAndEnabled||!OverhaulSettingsPage.IsOurs(gui))return;
            var lifecycle=gui.GetComponent<OverhaulSettingsLifecycle>();
            if(lifecycle!=null)lifecycle.QueueRestore();
        }
        catch(Exception e){Compatibility.Error("OverhaulSettings","pause reopen",e);}
    }
}

[HarmonyPatch(typeof(SettingsGUI_V2),nameof(SettingsGUI_V2.UpdateOpenedMenu))]
internal static class OverhaulSettingsNavigation
{
    private static bool Prefix(SettingsGUI_V2 __instance,bool __0,bool __1)
    {
        bool handled=false;
        try
        {
            OverhaulSettingsPage.Append(__instance);
            handled=OverhaulSettingsPage.IsOurs(__instance);
            if(!handled){OverhaulSettingsPage.Suspend(__instance,true);return true;}
            OverhaulSettingsPage.Open(__instance,__0,__1);return false;
        }
        catch(Exception e){Compatibility.Error("OverhaulSettings","open page",e);return !handled;}
    }
}
[HarmonyPatch(typeof(SettingsGUI_V2),nameof(SettingsGUI_V2.Refresh))]
internal static class OverhaulSettingsRefresh
{
    private static bool Prefix()
    {
        // Refresh is static in both supported game branches.
        try{return !OverhaulSettingsPage.Refresh(SettingsGUI_V2.instance);}
        catch(Exception e){Compatibility.Error("OverhaulSettings","refresh controls",e);return false;}
    }
}
[HarmonyPatch(typeof(SettingsGUI_V2),nameof(SettingsGUI_V2.FillSettingPage))]
internal static class OverhaulSettingsFill
{
    private static bool Prefix(SettingsGUI_V2 __instance,bool __0,bool __1,ref NativeIterator __result)
    {
        if(!OverhaulSettingsPage.IsOurs(__instance))return true;
        // Normal entry uses UpdateOpenedMenu (the native caller inlines its
        // iterator factory); this also covers direct Refresh callers.
        __result=OverhaulSettingsPage.Build(__instance,__0,__1).WrapToIl2Cpp();return false;
    }
}
[HarmonyPatch(typeof(Language),nameof(Language.GetText),typeof(string))]
internal static class OverhaulSettingsTitle
{
    private static bool Prefix(string __0,ref string __result)
    {if(__0!=OverhaulSettingsText.PageKey)return true;__result=OverhaulSettingsText.Title;return false;}
}


