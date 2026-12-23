using System.Diagnostics;
using ROInput;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

#if !BUILTIN_VIEWER
[assembly:System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
namespace ERRFOArmorViewer;

#if !BUILTIN_VIEWER
[BepInPlugin("errfo.armorviewer","RO Armor Viewer","0.1.47")]
[BepInDependency("er2realismfixesnoverhaul",BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public static bool Delegated {get;private set;}
    public override void Load()
    {
        var main=MainAssembly;
        Delegated=false;
        if(main?.GetType("ERRFOArmorViewer.ViewerBoot")!=null)
        {
            Delegated=true;
            Log.LogInfo("Using the built-in RO viewer. No standalone renderer registered.");
            return;
        }
        StartViewer(this);
    }
    public override bool Unload(){if(ReferenceEquals(Instance,this))Stop();return true;}
#else
// Wait until BepInEx has resolved the older standalone plugin too. Never
// register the same IL2CPP component names twice.
public sealed class ViewerBoot : MonoBehaviour
{
    public ViewerBoot(IntPtr pointer):base(pointer){}
    public void Update()
    {
        enabled=false;
        try { Plugin.StartEmbedded(); }
        catch(Exception e){Plugin.Instance.Log.LogError("Armor viewer initialization failed: "+e);}
        finally { UnityEngine.Object.Destroy(this); }
    }
}
internal static class Plugin
{
    private static ViewerBoot? boot;
    internal static void Schedule(BasePlugin host){Instance=host;boot=host.AddComponent<ViewerBoot>();}
    internal static void StartEmbedded()
    {
        boot=null;
        var standalone=Find("errfo.armorviewer");
        if(standalone!=null&&standalone.GetType().GetProperty("Delegated")?.GetValue(null) is not true)
        {Instance.Log.LogInfo("Standalone armor viewer active. Built-in viewer skipped.");return;}
        StartViewer(Instance);
    }
#endif
    internal static BasePlugin Instance=null!;
    private static BasePlugin? Find(string id)=>IL2CPPChainloader.Instance?.Plugins.TryGetValue(id,out var info)==true?info.Instance as BasePlugin:null;
    internal static System.Reflection.Assembly? MainAssembly=>
#if BUILTIN_VIEWER
        typeof(Plugin).Assembly;
#else
        Find("er2realismfixesnoverhaul")?.GetType().Assembly;
#endif
    internal static ViewerSettings Settings=null!;
    internal static bool HighlightEnabled=true;
    private static Viewer? viewer;
    private static void StartViewer(BasePlugin host)
    {
        Instance=host;
        Settings=ViewerSettings.Load(Paths.ConfigPath,message=>host.Log.LogWarning(message));
#if DEBUG
        if(RenderSelfTest.RunIfRequested())return;
#endif
        viewer=host.AddComponent<Viewer>();
        host.Log.LogInfo("Armor viewer ready.");
    }
    internal static void Stop()
    {
#if BUILTIN_VIEWER
        if(boot!=null){boot.enabled=false;UnityEngine.Object.Destroy(boot);boot=null;}
#endif
        if(viewer!=null){viewer.enabled=false;viewer.Close();UnityEngine.Object.Destroy(viewer);viewer=null;}
    }
}

// Always-on component: only the toggle chord. No session, Unity time reads,
// render callbacks or GUI/LateUpdate messages while the viewer is closed.
public sealed class Viewer : MonoBehaviour
{
    public Viewer(IntPtr pointer):base(pointer){}
    private ViewerActive? active;
    private bool held,highlightHeld;
    public void Update()
    {
        bool ctrlAlt=ShortcutKeys.ViewerModifiers;
        var keys=Plugin.Settings;
        bool toggle=ShortcutKeys.Held(keys.ToggleKey);
        bool highlight=ShortcutKeys.Held(keys.HighlightKey);
        if(ctrlAlt&&Application.isFocused)
        {
            if(highlight&&!highlightHeld)Plugin.HighlightEnabled=!Plugin.HighlightEnabled;
            else if(toggle&&!held&&!highlight)
            {
                active??=Plugin.Instance.AddComponent<ViewerActive>();
                active.Toggle();
            }
        }
        held=toggle;highlightHeld=highlight;
    }
    public void OnDestroy()=>Close();
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void Close()
    {if(active!=null){active.Close();UnityEngine.Object.Destroy(active);active=null;}}
}

// Added only on first use and disabled on close. No native GUI/LateUpdate
// dispatches or retained session collections between activations.
public sealed class ViewerActive : MonoBehaviour
{
    public ViewerActive(IntPtr pointer):base(pointer){}
    private ViewerSession? session;
    private ViewerNoticeOverlay? noticeOverlay;
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void Toggle()
    {
        if(session?.IsOpen==true){Close();return;}
        noticeOverlay?.Hide();
        session?.Close();session=new ViewerSession();
        session.Open();
        if(session.IsOpen)enabled=true;
        else
        {
            if(session.PendingNotice is {} msg)ShowNotice(msg,12f);
            session=null;enabled=false;
        }
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void ShowNotice(string text,float seconds)
    {
        noticeOverlay??=Plugin.Instance.AddComponent<ViewerNoticeOverlay>();
        noticeOverlay.Show(text,seconds);
    }
    public void LateUpdate()
    {
        session?.LateUpdate();
        if(session?.IsOpen!=true)
        {
            if(session?.PendingNotice is {} msg)ShowNotice(msg,12f);
            session=null;enabled=false;
        }
    }
    public void OnDestroy()
    {
        session?.Close();session=null;
        if(noticeOverlay!=null){UnityEngine.Object.Destroy(noticeOverlay);noticeOverlay=null;}
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void Close()
    {
        session?.Close();session=null;enabled=false;
        noticeOverlay?.Hide();
    }
}

// Separate lightweight component enabled ONLY while displaying a closed-viewer error notice.
public sealed class ViewerNoticeOverlay : MonoBehaviour
{
    public ViewerNoticeOverlay(IntPtr pointer):base(pointer){}
    private GUIStyle? label;
    private string message="";
    private float until;
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void Show(string text,float seconds){message=text;until=Time.unscaledTime+seconds;enabled=true;}
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void Hide(){until=0;message="";enabled=false;}
    public void Update(){if(until<=0||Time.unscaledTime>until)Hide();}
    public void OnGUI()
    {
        if(until<=0||Event.current.type!=EventType.Repaint)return;
        var oldMatrix=GUI.matrix;var oldColor=GUI.color;var oldContent=GUI.contentColor;var oldBackground=GUI.backgroundColor;int oldDepth=GUI.depth;bool oldEnabled=GUI.enabled;
        try
        {
            GUI.matrix=Matrix4x4.identity;GUI.color=GUI.contentColor=GUI.backgroundColor=Color.white;GUI.depth=-32760;GUI.enabled=true;
            label??=new GUIStyle{font=GUI.skin.label.font,wordWrap=true,fontSize=16};label.normal.textColor=Color.white;
            GUI.Box(new Rect(25,80,620,75),GUIContent.none);GUI.Label(new Rect(38,90,590,58),message,label);
        }
        catch(Exception e){Hide();Plugin.Instance.Log.LogWarning("ARMOR VIEWER notice skipped: "+e.Message);}
        finally{GUI.matrix=oldMatrix;GUI.color=oldColor;GUI.contentColor=oldContent;GUI.backgroundColor=oldBackground;GUI.depth=oldDepth;GUI.enabled=oldEnabled;}
    }
}

// Only the two message components are injected. Helper signatures, local functions,
// managed collections and GUI arrays remain ordinary managed implementation.
internal sealed class ViewerSession
{
    private readonly Dictionary<IntPtr,VehicleView> views=new();
    private readonly Dictionary<(int,bool),Geometry.Data?> geometry=new();
    private readonly List<IntPtr> expired=new();
    private readonly HashSet<IntPtr> wanted=new();
    private readonly Dictionary<IntPtr,float> failures=new();
    private readonly Queue<(IntPtr Id,Vehicle Vehicle,List<ArmorBridge.Shape> Shapes)> pending=new();
    private readonly HashSet<IntPtr> queued=new();
    private ArmorBridge? bridge;
    private RenderAssets? render;
    private ViewerHud? hud;
    private bool hudFailed;
    private VehicleView? building,aimed;
    private IEnumerator<int>? build;
    private VehicleView.Pick? pick;
    private bool open;
    internal bool IsOpen=>open;
    internal string? PendingNotice;
    private float nextScan,nextPick;
    private PlateKind? plateType;
    private readonly List<(float Distance,IntPtr Id,Vehicle Vehicle)> candidates=new();
    private static float Radius=>Plugin.Settings.Range;
    private ArmorReadout? plateReadout;
    private readonly Il2CppStructArray<RaycastHit> aimHits=new(64);
    private Collider? aimBlocker;
    internal static bool Target(string name)
    {
        return !string.IsNullOrWhiteSpace(name);
    }
    internal void Open()
    {
        try
        {
            bridge=new ArmorBridge();render=new RenderAssets();render.Load();
            open=true;nextScan=nextPick=0;
            Plugin.Instance.Log.LogInfo("ARMOR VIEWER OPEN: private collision depth + isolated selection + translucent composite.");
        }
        catch(Exception e){Close();PendingNotice=ViewerText.Current.Error+" "+e.Message;Plugin.Instance.Log.LogError("ARMOR VIEWER unavailable: "+e);}
    }
    public void LateUpdate()
    {
        if(!open)return;
        try{Frame();UpdateHud();}
        catch(Exception e){Close();PendingNotice=ViewerText.Current.Error+" "+e.Message;Plugin.Instance.Log.LogError("ARMOR VIEWER stopped safely: "+e);}
    }
    private void Frame()
    {
        var camera=ResourcesManager.mainCamera;
        if(camera==null||!camera.isActiveAndEnabled)return;
        Vector3 observer=camera.transform.position;
        var character=PlayerController.currentController?.ControlledCharacter;
        if(character!=null)observer=character.transform.position;
        float now=Time.unscaledTime;
        if(now>=nextScan){Scan(observer);nextScan=now+.5f;}
        BuildSlice();
        if(now>=nextPick){Aim(camera);nextPick=now+1f/30;}
        render!.Record(camera,views.Values,views.Count>0,Plugin.Settings.NormalOpacity,Plugin.Settings.SelectedOpacity);
    }
    private static double Milliseconds(long value)=>1000.0*value/Stopwatch.Frequency;
    private void UpdateHud()
    {
        if(hudFailed)return;
        try{hud??=new ViewerHud();hud.Tick(aimed??views.Values.FirstOrDefault(),plateType,plateReadout,bridge!.HasSimulation);}
        catch(Exception e)
        {
            hudFailed=true;hud?.Dispose();hud=null;
            Plugin.Instance.Log.LogError("ARMOR VIEWER HUD unavailable; armor preview remains active: "+e);
        }
    }
    private void Scan(Vector3 observer)
    {
        wanted.Clear();candidates.Clear();
        float radius=Radius;
        var list=Vehicle.allVehicles;
        if(list!=null)foreach(var vehicle in list)
        {
            if(vehicle==null||!vehicle.gameObject.activeInHierarchy||!Target(vehicle.gameObject.name))continue;
            float distance=(vehicle.transform.position-observer).sqrMagnitude;
            if(distance<=radius*radius)candidates.Add((distance,vehicle.Pointer,vehicle));
        }
        candidates.Sort(static (a,b)=>a.Distance!=b.Distance?a.Distance.CompareTo(b.Distance):a.Id.ToInt64().CompareTo(b.Id.ToInt64()));
        foreach(var item in candidates)
        {
            if(wanted.Count>=Plugin.Settings.MaxVehicles)break;
            var vehicle=item.Vehicle;var id=item.Id;
            if(failures.TryGetValue(id,out float retry)&&Time.unscaledTime<retry)continue;
            if(!wanted.Add(id)||queued.Contains(id)||building?.Vehicle.Pointer==id)continue;
            failures.Remove(id);
            var shapes=bridge!.Read(vehicle);ulong signature=VehicleView.Signature(shapes,bridge);
            if(views.TryGetValue(id,out var old)&&old.Fingerprint==signature)continue;
            pending.Enqueue((id,vehicle,shapes));queued.Add(id);
        }
        expired.Clear();foreach(var entry in views)if(!wanted.Contains(entry.Key)||entry.Value.Vehicle==null)expired.Add(entry.Key);
        foreach(var id in expired){views[id].Dispose();views.Remove(id);}
        render?.PruneModelMaterials();
        if(views.Count==0&&pending.Count==0&&building==null)
        {geometry.Clear();render?.PruneModelMaterials(0);}
    }
    private void BuildSlice()
    {
        if(building==null)
        {
            while(pending.Count>0)
            {
                var item=pending.Dequeue();
                queued.Remove(item.Id);
                if(item.Vehicle==null)continue;
                if(!wanted.Contains(item.Vehicle.Pointer))continue;
                building=new VehicleView(item.Vehicle,render!);build=building.Build(item.Shapes,bridge!,geometry).GetEnumerator();
                break;
            }
        }
        if(building==null)return;
        if(building.Vehicle==null||!wanted.Contains(building.Vehicle.Pointer)){CancelBuild();return;}
        long start=Stopwatch.GetTimestamp();
        try
        {
            do
            {
                if(build!.MoveNext()){if(build.Current==3)return;continue;}
                var result=building;building=null;build.Dispose();build=null;
                if(result.Surfaces.Count==0){failures[result.Vehicle.Pointer]=Time.unscaledTime+5;result.Dispose();return;}
                if(views.Remove(result.Vehicle.Pointer,out var previous))previous.Dispose();
                views[result.Vehicle.Pointer]=result;
                return;
            }while(Milliseconds(Stopwatch.GetTimestamp()-start)<2);
        }
        catch(Exception e)
        {
            if(building!=null)failures[building.Vehicle.Pointer]=Time.unscaledTime+10;CancelBuild();
            Plugin.Instance.Log.LogWarning("ARMOR VIEWER vehicle skipped: "+e);
        }
    }
    private void CancelBuild(){build?.Dispose();build=null;building?.Dispose();building=null;}
    private void Aim(Camera camera)
    {
        foreach(var view in views.Values)view.Highlight=-1;
        aimed=null;pick=null;aimBlocker=null;float nearest=float.PositiveInfinity;
        var origin=camera.transform.position;var direction=camera.transform.forward;
        foreach(var view in views.Values)
        {
            if(view.Vehicle==null)continue;
            var value=view.PickAt(origin,direction,nearest+25f);
            if(value is {} hit&&hit.Distance<nearest){nearest=hit.Distance;pick=hit;aimed=view;}
        }
        plateType=null;plateReadout=null;
        if(pick is not {} selected||aimed==null)return;
        // A single existing-world query rejects terrain, buildings and other
        // foreground objects. Actual selection uses logical armor poses directly.
        int hitCount=Physics.RaycastNonAlloc(new Ray(origin,direction),aimHits,nearest-.01f,ResourcesManager.bulletMask,QueryTriggerInteraction.Collide);
        var self=PlayerController.currentController?.ControlledCharacter;
        var held=self?.TryCast<Soldier>()?.GetHeldGun();
        Collider? Blocking(Collider? collider)
        {
            if(collider==null)return null;
            var t=collider.transform;
            if(self!=null&&t.IsChildOf(self.transform)||held!=null&&t.IsChildOf(held.transform))return null;
            var part=collider.GetComponentInParent<VehicleDamagablePart>();
            var vehicle=part?.rootVeh??collider.GetComponentInParent<Vehicle>();
            return vehicle!=null&&vehicle.Pointer==aimed.Vehicle.Pointer?null:collider;
        }
        if(hitCount<aimHits.Length){for(int i=0;i<hitCount&&aimBlocker==null;i++)aimBlocker=Blocking(aimHits[i].collider);}
        else foreach(var hit in Physics.RaycastAll(new Ray(origin,direction),nearest-.01f,ResourcesManager.bulletMask,QueryTriggerInteraction.Collide))
            if((aimBlocker=Blocking(hit.collider))!=null)break;
        if(aimBlocker!=null){pick=null;aimed=null;return;}
        if(Plugin.HighlightEnabled)aimed.Highlight=selected.Group;
        plateType=selected.Surface.Kind;
        float required=aimed.Required(bridge!,origin,direction,out float simulated);
        plateReadout=bridge!.Readout(selected.Surface.Part,selected.Surface.Thickness,origin,direction,origin+direction*selected.Distance,selected.Normal)
            with{Required=required,Simulated=simulated};
    }
    internal void Close()
    {
        bool was=open;open=false;PendingNotice=null;
        try{hud?.Dispose();}catch(Exception e){Plugin.Instance.Log.LogWarning("ARMOR VIEWER HUD cleanup: "+e.Message);}hud=null;hudFailed=false;
        // Disconnect native callbacks before destroying any geometry they use.
        // A failed resource cleanup must not leave the renderer attached.
        var renderer=render;render=null;
        try{renderer?.Dispose();}catch(Exception e){Plugin.Instance.Log.LogWarning("ARMOR VIEWER render cleanup: "+e.Message);}
        try{CancelBuild();}catch(Exception e){Plugin.Instance.Log.LogWarning("ARMOR VIEWER build cleanup: "+e.Message);}
        foreach(var view in views.Values)
            try{view.Dispose();}catch(Exception e){Plugin.Instance.Log.LogWarning("ARMOR VIEWER surface cleanup: "+e.Message);}
        views.Clear();geometry.Clear();pending.Clear();queued.Clear();wanted.Clear();failures.Clear();pick=null;aimed=null;plateType=null;plateReadout=null;
        if(was)Plugin.Instance.Log.LogInfo("ARMOR VIEWER CLOSED: preview resources released; game state untouched.");
    }
}
