using UnityEngine;
using UnityEngine.UI;
using Il2CppInterop.Runtime;

namespace ERRFO;

internal static class HowitzerChargeHud
{
    private static RectTransform? root;
    private static GameObject? highSelection,lowSelection;
    private static IntPtr owner,template;
    private static bool? lastHigh;
    internal static void Tick(VehicleGUI gui,HowitzerCharges.Mount? mount)
    {
        if(mount==null||gui.ammos_Panel==null||!gui.ammos_Panel.activeInHierarchy)
        {if(root!=null)root.gameObject.SetActive(false);return;}
        VehGuiArmamentDisplay? native=null;
        var rows=gui.weaponDataDisplay;
        if(rows!=null)foreach(var row in rows)
            if(row!=null&&row.linked_wt?.Pointer==mount.Weapon.Pointer&&row.rect!=null&&row.ammo_text!=null){native=row;break;}
        if(native==null){if(root!=null)root.gameObject.SetActive(false);return;}
        if(root==null||owner!=gui.Pointer||template!=native.Pointer)Build(gui,native);
        if(root==null)return;
        root.gameObject.SetActive(true);
        if(lastHigh==mount.IsHigh)return;
        highSelection!.SetActive(mount.IsHigh);lowSelection!.SetActive(!mount.IsHigh);lastHigh=mount.IsHigh;
    }
    private static void Build(VehicleGUI gui,VehGuiArmamentDisplay native)
    {
        Clear();var source=native.rect.rectTransform;float h=source.rect.height;
        if(h<2||source.parent==null)return; // layout has not settled
        float w=h*.9f;
        root=new GameObject("ERRFO_Howitzer_HL",Il2CppType.Of<RectTransform>(),Il2CppType.Of<LayoutElement>()).GetComponent<RectTransform>();
        root.SetParent(source.parent,false);root.GetComponent<LayoutElement>().ignoreLayout=true;
        root.anchorMin=root.anchorMax=source.anchorMin;root.pivot=new(1,1);
        root.localRotation=source.localRotation;root.localScale=source.localScale;
        root.sizeDelta=new(w,h*1.5f);
        root.position=source.TransformPoint(new Vector3(source.rect.xMin-5,source.rect.yMax,0));
        GameObject Cell(string label,float top)
        {
            var cell=new GameObject(label,Il2CppType.Of<RectTransform>(),Il2CppType.Of<Image>());var r=cell.GetComponent<RectTransform>();
            r.SetParent(root,false);r.anchorMin=r.anchorMax=new(0,1);r.pivot=new(0,1);r.anchoredPosition=new(0,-top);r.sizeDelta=new(w,h*.75f);
            var image=cell.GetComponent<Image>();CopyImage(native.rect,image);
            var selected=new GameObject("Selected",Il2CppType.Of<RectTransform>(),Il2CppType.Of<Image>());var sr=selected.GetComponent<RectTransform>();sr.SetParent(r,false);Stretch(sr);
            var selection=selected.GetComponent<Image>();CopyImage(native.sel_rect??native.rect,selection);
            var text=new GameObject("Label",Il2CppType.Of<RectTransform>(),Il2CppType.Of<Text>());var tr=text.GetComponent<RectTransform>();tr.SetParent(r,false);Stretch(tr);
            var t=text.GetComponent<Text>();var original=native.ammo_text;t.font=original.font;t.fontStyle=original.fontStyle;t.fontSize=original.fontSize;t.color=original.color;t.alignment=TextAnchor.MiddleCenter;
            t.horizontalOverflow=HorizontalWrapMode.Overflow;t.verticalOverflow=VerticalWrapMode.Overflow;t.raycastTarget=false;t.text=label;
            return selected;
        }
        highSelection=Cell("H",0);lowSelection=Cell("L",h*.75f);owner=gui.Pointer;template=native.Pointer;
    }
    private static void CopyImage(Image source,Image target)
    {target.sprite=source.sprite;target.type=source.type;target.color=source.color;target.material=source.material;target.raycastTarget=false;}
    private static void Stretch(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;}
    internal static void Clear()
    {if(root!=null)UnityEngine.Object.Destroy(root.gameObject);root=null;highSelection=lowSelection=null;owner=template=IntPtr.Zero;lastHigh=null;}
}
