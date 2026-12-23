using HarmonyLib;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace ERRFO;

internal static class MapGridOverlay
{
    private static readonly Dictionary<IntPtr, Overlay> overlays = new();
    private static Harmony? harmony;
    private static bool displayEnabled = true,hotkeyEnabled;
    private static int gridType,lastVisibleType,revision;
    private static readonly int hiddenProperty=Shader.PropertyToID("_MapGridHidden");
    private static float nativeHidden;
    private static bool capturedNative;
    internal static int Type=>gridType;
    internal static int Revision=>revision;
    internal static void SetType(int value)
    {
        if(value<0||value>2)throw new ArgumentOutOfRangeException(nameof(value));
        if(gridType==value)return;
        gridType=value;if(value!=2)lastVisibleType=value;
        displayEnabled=value==0;revision++;
        foreach(var overlay in overlays.Values)overlay.SetEnabled(displayEnabled);
        ApplyNativeGrid();
        GamePreferences.Save(("MapGrid",value));
    }
    private static void ApplyNativeGrid()=>Shader.SetGlobalFloat(hiddenProperty,gridType==1?0:1);
    private static int lastToggleFrame = -1;
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal static void Initialize()
    {
        var patch = new Harmony(Plugin.Id + ".mapgrid");
        try
        {
            try
            {
                gridType=GamePreferences.Read("MapGrid",0);
                if(gridType is <0 or >2)gridType=0;
                lastVisibleType=gridType==2?0:gridType;
                displayEnabled=gridType==0;revision++;
                nativeHidden=Shader.GetGlobalFloat(hiddenProperty);capturedNative=true;ApplyNativeGrid();
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning("Map grid preference unavailable; current session setting retained: " + e.Message);
            }
            patch.Patch(AccessTools.DeclaredMethod(typeof(MiniMapGUI), "Update"),
                postfix: new HarmonyMethod(typeof(MapGridOverlay), nameof(AfterUpdate)));
            harmony = patch;
            lastToggleFrame = -1;
            try
            {
                var toggle = AccessTools.DeclaredMethod(typeof(MiniMapGUI), nameof(MiniMapGUI.OpenCloseMiniMap));
                var input = AccessTools.DeclaredMethod(typeof(GamepadsAPI), nameof(GamepadsAPI.GetGamepad), System.Type.EmptyTypes);
                var released = AccessTools.DeclaredMethod(typeof(VirtualGamepad), nameof(VirtualGamepad.GetButtonUp),
                    new[] { typeof(GameInput), typeof(StickPressCondition) });
                if (toggle == null || !toggle.IsStatic || toggle.ReturnType != typeof(void) || toggle.GetParameters().Length != 0
                    || input == null || !input.IsStatic || input.ReturnType != typeof(VirtualGamepad)
                    || released == null || released.IsStatic || released.ReturnType != typeof(bool))
                    throw new InvalidOperationException("Native map/input contract changed");
                patch.Patch(toggle, prefix: new HarmonyMethod(typeof(MapGridOverlay), nameof(BeforeMapToggle)));
                hotkeyEnabled = true;
            }
            catch (Exception e)
            {
                hotkeyEnabled = false;
                Plugin.Logger.LogWarning("Map grid hotkey unavailable; grid and native map retained: " + e.Message);
            }
        }
        catch { patch.UnpatchSelf(); throw; }
    }

    private static bool BeforeMapToggle()
    {
        if (!hotkeyEnabled) return true;
        try
        {
            if (!Application.isFocused || PlayerGUI.IsChatOpen || (GetAsyncKeyState(0x12) & 0x8000) == 0) return true;
            // Native gameplay toggles the map on the configured map action's release.
            // The same method is also used by Escape: do not capture Alt+Escape.
            var input = GamepadsAPI.GetGamepad();
            if (input == null || !input.GetButtonUp(GameInput.OpenMap, default)) return true;
            if (lastToggleFrame == Time.frameCount) return false;
            lastToggleFrame = Time.frameCount;
            SetType(gridType==2?lastVisibleType:2);
            // Leave an open map open; a closed map opens through its native path.
            return !MiniMapGUI.MiniMapOpened;
        }
        catch (Exception e)
        {
            hotkeyEnabled = false;
            Plugin.Logger.LogWarning("Map grid hotkey disabled; native map retained: " + e.Message);
            return true;
        }
    }

    private static void AfterUpdate(MiniMapGUI __instance)
    {
        if (harmony == null || __instance == null || __instance.miniMap == null
            || !__instance.miniMap.gameObject.activeInHierarchy) return;
        try
        {
            // The stock shader exposes its own grid mask; leave terrain and markers intact.
            ApplyNativeGrid();
            // Several GUI components can reference the same map canvas.
            // Key the overlay by its actual drawing surface, not its controller.
            var surface = __instance.miniMap.Pointer;
            if (!overlays.TryGetValue(surface, out var overlay) || !overlay.Alive)
            {
                if (!displayEnabled) return;
                // Closing the native map destroys its canvas. Retire only our managed references.
                foreach (var key in overlays.Where(x => !x.Value.Alive).Select(x => x.Key).ToArray())
                { overlays[key].Dispose(); overlays.Remove(key); }
                if (__instance.mapName == null || __instance.mapName.font == null) return;
                overlay = new Overlay(__instance);
                overlays.Add(surface, overlay);
            }
            overlay.Refresh(__instance);
        }
        catch (Exception e)
        {
            Shutdown();
            Plugin.Logger.LogWarning("Map grid unavailable; native map and gameplay retained: " + e);
        }
    }

    internal static void Shutdown()
    {
        harmony?.UnpatchSelf(); harmony = null;
        hotkeyEnabled = false; lastToggleFrame = -1;
        if(capturedNative){Shader.SetGlobalFloat(hiddenProperty,nativeHidden);capturedNative=false;}
        foreach (var overlay in overlays.Values) overlay.Dispose();
        overlays.Clear();
    }

    private sealed class Overlay
    {
        private MiniMapGUI map;
        private readonly RectTransform content,viewport,frame,grid,scale;
        private readonly List<(Image Edge, Image Face)> lines = new();
        private readonly Text zero,end;
        private readonly Image bar,tick0,tick2,background;
        private readonly Il2CppStructArray<Vector3> corners = new(4);
        private Snapshot? previous;
        private float nextRefresh;
        internal bool Alive => content != null && grid != null && scale != null;

        private readonly record struct Snapshot(MapGridMath.Bounds Terrain, MapGridMath.Layout Layout,
            Vector2 Origin, float X, float Z, float WidthScale, float HeightScale);

        internal Overlay(MiniMapGUI owner)
        {
            map = owner; content = map.miniMap;
            viewport = content.parent.TryCast<RectTransform>() ?? throw new InvalidOperationException("Map viewport unavailable");
            frame = viewport.parent.TryCast<RectTransform>() ?? viewport;
            // Native Update rescales every child of detailsContainer and pools unitsContainer.
            // Our own content child avoids both operations, and inherits the existing stencil mask.
            try
            {
                // Remove only our named roots if a previous UI owner left them behind.
                RemoveOldRoots(content, "ERRFO distance grid");
                RemoveOldRoots(frame, "ERRFO map scale");
                grid = Rect("ERRFO distance grid", content);
                grid.SetAsFirstSibling();
                scale = Rect("ERRFO map scale", frame);
                scale.anchorMin = scale.anchorMax = scale.pivot = Vector2.zero;
                scale.anchoredPosition = new Vector2(14, 14);
                foreach (var root in new[] { grid, scale })
                {
                    var group = root.gameObject.AddComponent<CanvasGroup>();
                    group.blocksRaycasts = false; group.interactable = false;
                }
                background = Image("Background", scale, new Color(0, 0, 0, .30f));
                zero = Label("Zero", scale, TextAnchor.MiddleLeft);
                end = Label("Distance", scale, TextAnchor.MiddleRight);
                var color = new Color(1, 1, 1, .9f);
                bar = Image("Scale bar", scale, color);
                tick0 = Image("Start tick", scale, color);
                tick2 = Image("End tick", scale, color);
                // Fixed-size legend; only its text follows the current cell size.
                scale.sizeDelta = new Vector2(180, 38);
                Place(background.rectTransform, 0, 0, 180, 38);
                Place(zero.rectTransform, 10, 15, 50, 20); zero.text = "0";
                Place(end.rectTransform, 100, 15, 70, 20); end.text = MapGridMath.Distance(MapGridMath.CellMetres);
                Place(bar.rectTransform, 10, 9, 160, 1.5f);
                Place(tick0.rectTransform, 10, 6, 1.5f, 7);
                Place(tick2.rectTransform, 168.5f, 6, 1.5f, 7);
            }
            catch { Dispose(); throw; }
        }

        private static void RemoveOldRoots(Transform parent, string name)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child != null && child.name == name)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name); go.layer = parent.gameObject.layer;
            try
            {
                var rect = go.AddComponent<RectTransform>();
                rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = Vector2.zero; rect.localScale = Vector3.one;
                return rect;
            }
            catch { UnityEngine.Object.Destroy(go); throw; }
        }

        private static Image Image(string name, Transform parent, Color color)
        {
            var rect = Rect(name, parent); var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false; image.color = color; return image;
        }

        private Text Label(string name, Transform parent, TextAnchor alignment)
        {
            var rect = Rect(name, parent); var text = rect.gameObject.AddComponent<Text>();
            text.font = map.mapName.font; text.fontStyle = map.mapName.fontStyle;
            text.fontSize = Math.Clamp(map.mapName.fontSize, 14, 18); text.resizeTextForBestFit = false;
            text.alignment = alignment; text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow; text.supportRichText = false;
            text.raycastTarget = false; text.color = new Color(1, 1, 1, .94f);
            var shadow = rect.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .95f); shadow.effectDistance = new Vector2(1, -1);
            return text;
        }

        // Bottom-left coordinates within the fixed legend box, independent of map zoom/rotation.
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(width, height);
        }

        internal void Refresh(MiniMapGUI owner)
        {
            if (!Alive) return;
            map = owner;
            if (!displayEnabled) { Show(false); return; }
            // Geometry rides on the native map transform every frame. Only its density/legend
            // need recomputing; cap this work while the native map pans continuously.
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .05f;
            var terrain = map.terrain;
            Vector3 origin,size;
            if (terrain != null && terrain.terrainData != null)
            { origin = terrain.transform.position; size = terrain.terrainData.size; }
            else
            { origin = new Vector3(-2000, 0, -2000); size = new Vector3(4000, 0, 4000); } // Same native fallback.
            var bounds = new MapGridMath.Bounds(origin.x, origin.z, origin.x + size.x, origin.z + size.z);
            var p0 = map.GetPositionInContainer(Vector3.zero, false);
            var px = map.GetPositionInContainer(new Vector3(1000, 0, 0), false);
            var pz = map.GetPositionInContainer(new Vector3(0, 0, 1000), false);
            float sx = (px.x - p0.x) / 1000,sz = (pz.y - p0.y) / 1000;
            if (!bounds.Valid || sx <= 0 || sz <= 0 || !float.IsFinite(sx) || !float.IsFinite(sz)) { Show(false); return; }
            var localX = frame.InverseTransformVector(content.TransformVector(Vector3.right));
            var localZ = frame.InverseTransformVector(content.TransformVector(Vector3.up));
            if (localX.magnitude <= 0 || localZ.magnitude <= 0) { Show(false); return; }
            viewport.GetWorldCorners(corners);
            double minX = double.PositiveInfinity,minZ = minX,maxX = double.NegativeInfinity,maxZ = maxX;
            for (int i = 0; i < 4; i++)
            {
                var p = content.InverseTransformPoint(corners[i]);
                double x = (p.x - p0.x) / sx,z = (p.y - p0.y) / sz;
                minX = Math.Min(minX, x); minZ = Math.Min(minZ, z); maxX = Math.Max(maxX, x); maxZ = Math.Max(maxZ, z);
            }
            var visible = new MapGridMath.Bounds(minX, minZ, maxX, maxZ);
            if (!MapGridMath.TryLayout(bounds, visible, Math.Min(localX.magnitude * sx, localZ.magnitude * sz), out var layout))
            { Show(false); return; }
            var now = new Snapshot(bounds, layout, p0, sx, sz, localX.magnitude, localZ.magnitude);
            if (previous.HasValue && previous.Value == now) { Show(true); return; }
            // Replace the existing geometry as one hidden update on scale changes.
            if (previous.HasValue && previous.Value.Layout.Step != layout.Step) Show(false);
            previous = now; grid.sizeDelta = content.sizeDelta;
            DrawGrid(now);
            end.text = MapGridMath.Distance(layout.Step);
            Show(true);
        }

        internal void SetEnabled(bool enabled)
        {
            if (!Alive) return;
            previous = null; nextRefresh = 0;
            if (!enabled) Show(false);
        }

        private void Show(bool visible)
        {
            if (grid.gameObject.activeSelf != visible) grid.gameObject.SetActive(visible);
            if (scale.gameObject.activeSelf != visible) scale.gameObject.SetActive(visible);
        }

        private void DrawGrid(Snapshot snapshot)
        {
            var l = snapshot.Layout; int used = 0;
            for (int i = l.FirstX; i <= l.LastX; i++)
            {
                float x = snapshot.Origin.x + (float)(snapshot.Terrain.MinX + i * l.Step) * snapshot.X;
                float z1 = snapshot.Origin.y + (float)l.StartZ * snapshot.Z,z2 = snapshot.Origin.y + (float)l.EndZ * snapshot.Z;
                Line(used++, x, (z1 + z2) / 2, 1 / snapshot.WidthScale, z2 - z1, true);
            }
            for (int i = l.FirstZ; i <= l.LastZ; i++)
            {
                float z = snapshot.Origin.y + (float)(snapshot.Terrain.MinZ + i * l.Step) * snapshot.Z;
                float x1 = snapshot.Origin.x + (float)l.StartX * snapshot.X,x2 = snapshot.Origin.x + (float)l.EndX * snapshot.X;
                Line(used++, (x1 + x2) / 2, z, x2 - x1, 1 / snapshot.HeightScale, false);
            }
            for (int i = used; i < lines.Count; i++)
            { lines[i].Edge.gameObject.SetActive(false); lines[i].Face.gameObject.SetActive(false); }
        }

        private void Line(int index, float x, float y, float width, float height, bool vertical)
        {
            if (index == lines.Count) lines.Add((Image("Grid outline", grid, new Color(0, 0, 0, .28f)), Image("Grid line", grid, Color.white)));
            var pair = lines[index];
            pair.Edge.gameObject.SetActive(true); pair.Face.gameObject.SetActive(true);
            pair.Face.color = new Color(1, 1, 1, .38f);
            pair.Face.rectTransform.anchoredPosition = pair.Edge.rectTransform.anchoredPosition = new Vector2(x, y);
            pair.Face.rectTransform.sizeDelta = new Vector2(width, height);
            pair.Edge.rectTransform.sizeDelta = new Vector2(vertical ? width * 2.4f : width, vertical ? height : height * 2.4f);
        }

        internal void Dispose()
        {
            // Unity defers destruction until frame end; hide immediately to prevent ghosts.
            if (grid != null) { grid.gameObject.SetActive(false); UnityEngine.Object.Destroy(grid.gameObject); }
            if (scale != null) { scale.gameObject.SetActive(false); UnityEngine.Object.Destroy(scale.gameObject); }
            lines.Clear();
        }
    }
}
