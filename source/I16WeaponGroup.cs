using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace ERRFO;

// Keep real native weapons/cooldowns and network slots intact. Only expose the
// existing combined MG control and rocket control to the player's selector.
internal static class I16WeaponGroup
{
    private sealed class Group
    {
        internal readonly TurretGun Gun;
        internal readonly TurretWeapon Nose,Wing;
        internal Group(TurretGun gun){Gun=gun;Nose=gun.weapons[0];Wing=gun.weapons[1];}
        internal VehGuiArmamentDisplay? Row;
        internal readonly List<(UnityEngine.UI.Image Image,Vector2 Position,bool Active)> Ui=new();
        internal Text? Label;internal string? OldLabel;
        internal int LastTotal=-1;
        internal void RestoreUi()
        {
            foreach(var r in Ui)if(r.Image!=null){r.Image.rectTransform.anchoredPosition=r.Position;r.Image.gameObject.SetActive(r.Active);}
            if(Label!=null&&OldLabel!=null)Label.text=OldLabel;
            Ui.Clear();Row=null;Label=null;LastTotal=-1;
        }
    }
    private static readonly Dictionary<IntPtr,Group> groups=new();
    private static Group? displayed;
    private static IntPtr displayGui;
    [ThreadStatic] internal static IntPtr CycleGun;
    internal static bool Has(TurretGun? gun)=>gun!=null&&groups.ContainsKey(gun.Pointer);
    internal static void Register(TurretGun gun)
    {
        if(gun.weapons.Length!=3||gun.weapons[0].data.name!="TWD_dp28_mag49_multi"
            ||gun.weapons[1].data.name!=AircraftVariantPolicy.I16WingWeapon
            ||gun.weapons[2].data.name!="TWD_RBS-82Rocket"
            ||gun.weapons.Any(w=>(w.ammos?.Length>0?w.ammos.Length:w.data.ammos?.Length)!=1))
            throw new CompatibilityMismatchException("I16 grouped selector requires nose/wing/rocket single-ammo slots");
        groups[gun.Pointer]=new Group(gun);
        gun.combinedFireWeapons=new Il2CppStructArray<byte>(new byte[]{0,1});
        Normalize(gun);
    }
    internal static void Remove(TurretGun gun)
    {
        if(!groups.Remove(gun.Pointer,out var group))return;
        if(displayed==group){displayed=null;displayGui=IntPtr.Zero;}
        group.RestoreUi();
    }
    internal static void Normalize(TurretGun gun)
    {
        if(!Has(gun)||gun.combinedFireActive||gun.selectedWeapon_id is not (0 or 1))return;
        gun.combinedFireActive=true;gun.selectedWeapon_id=0;gun.selectedAmmo_id=0;
    }
    internal static void Select(TurretGun gun,ref int requested)
    {
        if(!Has(gun))return;
        requested=I16WeaponGroupPolicy.Select(requested,CycleGun==gun.Pointer,
            I16WeaponGroupPolicy.MachineGuns(gun.combinedFireActive,gun.selectedWeapon_id));
    }
    internal static void Build(VehicleGUI gui,Turret? turret)
    {
        // SelectTurret also runs on seat/vehicle changes; never retain a HUD
        // binding from the previously selected vehicle.
        displayed=null;displayGui=IntPtr.Zero;
        var gun=turret?.TryCast<TurretGun>();
        if(gun==null||!groups.TryGetValue(gun.Pointer,out var g))return;
        g.RestoreUi();
        var rows=gui.weaponDataDisplay?.ToArray();if(rows==null)return;
        var combined=rows.FirstOrDefault(r=>r!=null&&r.weap_id<0);
        var nose=rows.FirstOrDefault(r=>r!=null&&r.weap_id==0);
        var wing=rows.FirstOrDefault(r=>r!=null&&r.weap_id==1);
        var rocket=rows.FirstOrDefault(r=>r!=null&&r.weap_id==2);
        if(combined?.rect==null||nose?.rect==null||wing?.rect==null||rocket?.rect==null)return;
        // Current native prefab puts the weapon name on child 1.
        var root=combined.rect.transform;
        var label=root.childCount>1?root.GetChild(1).GetComponent<Text>():null;
        if(label==null)return;
        foreach(var row in new[]{combined,nose,wing,rocket})
            g.Ui.Add((row.rect,row.rect.rectTransform.anchoredPosition,row.rect.gameObject.activeSelf));
        g.Label=label;g.OldLabel=label.text;label.text=I16WeaponGroupPolicy.Label;
        float spacing=MathF.Abs(nose.rect.rectTransform.anchoredPosition.y-wing.rect.rectTransform.anchoredPosition.y);
        var position=combined.rect.rectTransform.anchoredPosition;
        position.y=rocket.rect.rectTransform.anchoredPosition.y+spacing;
        combined.rect.rectTransform.anchoredPosition=position;
        nose.rect.gameObject.SetActive(false);wing.rect.gameObject.SetActive(false);
        g.Row=combined;displayed=g;displayGui=gui.Pointer;Refresh(gui,gun,true);
    }
    internal static void Refresh(VehicleGUI gui,TurretGun? gun,bool force)
    {
        // Native VehicleGUI.Update calls RefreshAllAmmoCounts(null,false).
        // Resolve that ordinary frame refresh from the current HUD binding,
        // not by scanning vehicles or waiting for a forced selection refresh.
        var g=displayed;
        if(g==null||displayGui!=gui.Pointer||g.Gun==null||g.Row?.ammo_text==null
            ||(gun!=null&&gun.Pointer!=g.Gun.Pointer))return;

        int total=g.Nose.loadedAmmoCount+g.Wing.loadedAmmoCount;
        if(!force&&total==g.LastTotal)return;
        g.Row.ammo_text.text=VehicleGUI.GetAmmoText(true,total,0);g.LastTotal=total;
    }
}

[HarmonyPatch]
internal static class I16GroupedFire
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(TurretGun),nameof(TurretGun.HoldFire));
        yield return AccessTools.Method(typeof(TurretGun),nameof(TurretGun.HoldFireCombined));
    }
    private static void Prefix(TurretGun __instance)=>I16WeaponGroup.Normalize(__instance);
}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.SelectAmmo))]
internal static class I16GroupedSelection
{
    private static void Prefix(TurretGun __instance,ref int __0)=>I16WeaponGroup.Select(__instance,ref __0);
    private static void Postfix(TurretGun __instance,ref string __result)
    {if(I16WeaponGroup.Has(__instance)&&__instance.combinedFireActive)__result=I16WeaponGroupPolicy.Label;}
}

[HarmonyPatch]
internal static class I16GroupedCycle
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(VehicleGUI),nameof(VehicleGUI.SelectNextWeapon));
        yield return AccessTools.Method(typeof(VehicleGUI),nameof(VehicleGUI.SelectPreviousWeapon));
    }
    private static void Prefix(Turret __0,out IntPtr __state)
    {__state=I16WeaponGroup.CycleGun;var gun=__0?.TryCast<TurretGun>();I16WeaponGroup.CycleGun=I16WeaponGroup.Has(gun)?gun!.Pointer:IntPtr.Zero;}
    private static Exception? Finalizer(Exception? __exception,IntPtr __state)
    {I16WeaponGroup.CycleGun=__state;return __exception;}
}

[HarmonyPatch(typeof(VehicleGUI),nameof(VehicleGUI.SelectTurret))]
internal static class I16GroupedHud
{
    private static void Postfix(VehicleGUI __instance,Turret __0)
    {try{I16WeaponGroup.Build(__instance,__0);}catch(Exception e){Compatibility.Error("I16WeaponGroup","HUD layout",e);}}
}

[HarmonyPatch(typeof(VehicleGUI),nameof(VehicleGUI.RefreshAllAmmoCounts))]
internal static class I16GroupedAmmoHud
{
    private static void Postfix(VehicleGUI __instance,TurretGun? __0,bool __1)
    {I16WeaponGroup.Refresh(__instance,__0,__1);}
}
