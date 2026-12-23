using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class RoofGunArmor
{
    private static readonly HashSet<IntPtr> isolated=new();
    private static readonly Dictionary<IntPtr,List<IntPtr>> parts=new();
    internal static bool Isolated(VehicleDamagablePart hit)=>isolated.Contains(hit.Pointer);
    internal static void CopyImpactRules(VehicleDamagablePart target, VehicleDamagablePart source)
    {
        target.canRicochet=source.canRicochet;
        target.impactType=source.impactType;
    }
    internal static void Forget(Vehicle v)
    {
        if(parts.Remove(v.Pointer,out var list))foreach(var part in list)isolated.Remove(part);
    }
    internal static void RemovePart(Vehicle vehicle,VehicleDamagablePart part)
    {
        isolated.Remove(part.Pointer);
        if(parts.TryGetValue(vehicle.Pointer,out var list))list.Remove(part.Pointer);
    }
    internal static VehicleDamagablePart Armor(Vehicle v,GameObject obj,float thickness,bool isolate)
    {
        obj.layer=v.gameObject.layer;
        foreach(var collider in obj.GetComponents<Collider>())ArmorCollision.QueryOnly(collider);
        var plate=obj.AddComponent<VehicleDamagablePart>();
        plate.rootVeh=v;
        plate.impactType=ImpactType.metal;plate.armorThickness=thickness;
        plate.considerAngledArmor=true;plate.canRicochet=false;
        plate.damageHullOnGettingRammed=false;plate.damagePlayerOnCollision=false;
        if(!isolate)return plate;
        if(!parts.TryGetValue(v.Pointer,out var list))parts.Add(v.Pointer,list=new());
        list.Add(plate.Pointer);isolated.Add(plate.Pointer);
        return plate;
    }
    internal static void AmmoBox(Vehicle vehicle,Transform part,Vector3 center,Vector3 size,string side="",float thickness=1)
    {
        if(RoofGunSurfaces.Ammo(vehicle,part))return;
        string name="ERRFO roof ammunition box collision"+side;
        if(part.Find(name)!=null)return;
        var hit=M4SplitHatch.Child(name,part);
        hit.SetActive(false);
        try
        {
            var box=hit.AddComponent<BoxCollider>();
            box.center=center;box.size=size;
            var armor=Armor(vehicle,hit,thickness,true);GroundLayeredArmor.Add(vehicle,armor);ArmorViewerQueries.Register(vehicle,armor,true,false);
            hit.SetActive(true);
        }
        catch{UnityEngine.Object.Destroy(hit);throw;}
    }
    internal static void BrowningBox(Vehicle vehicle,Transform pitch)
    {
        if(RoofGunSurfaces.Install(vehicle,pitch))return;
        var body=pitch.Find("M2_Browning_Body");
        if(body!=null)AmmoBox(vehicle,body,new(-.343f,-.029f,-.061f),new(.20f,.17f,.18f));
    }
    internal static void NativeBoxes(Vehicle vehicle)
    {
        if(vehicle.TryCast<VehicleWithWheels>()==null)return;
        string unit=GroundWeaponPolicy.Normalize(vehicle.name_id);
        foreach(var gun in vehicle.GetComponentsInChildren<TurretGun>(true))
        {
            if(gun?.weapons==null)continue;
            foreach(var weapon in gun.weapons)
            {
                if(weapon?.data==null || !HmgBeltPolicy.Weapon(weapon.data.name) || weapon.firePosMulti==null)continue;
                var pivot=weapon.firePosMulti.Length>0?weapon.firePosMulti[0]?.parent:null;
                if(pivot==null)continue;
                if(RoofGunSurfaces.Install(vehicle,pivot))continue;
                foreach(var muzzle in weapon.firePosMulti)if(muzzle?.parent!=null)BrowningBox(vehicle,muzzle.parent);
                if(gun.gameObject.name=="AA_Turret" && pivot.name=="AixsX" && weapon.firePosMulti.Length==2)
                {
                    float y=unit=="M15A1CGMC"?-.028f:.399f;
                    AmmoBox(vehicle,pivot,new(-.439f,y,.817f),new(.316f,.511f,.191f)," left");
                    AmmoBox(vehicle,pivot,new(.439f,y,.817f),new(.316f,.511f,.191f)," right");
                }
                if(gun.gameObject.name=="M45Quadmount" && pivot.name=="pivotX" && weapon.firePosMulti.Length==4)
                {
                    var size=new Vector3(.263f,.478f,.132f);
                    float thickness=unit=="M3HALFTRACKM45QUADMOUNT"?4f:1f;
                    AmmoBox(vehicle,pivot,new(-1.011f,.223f,.141f),size," upper left",thickness);
                    AmmoBox(vehicle,pivot,new(.436f,.223f,.141f),size," upper right",thickness);
                    AmmoBox(vehicle,pivot,new(-1.083f,-.006f,-.103f),size," lower left",thickness);
                    AmmoBox(vehicle,pivot,new(.508f,-.006f,-.103f),size," lower right",thickness);
                }
            }
        }
    }
    internal static void Install(Vehicle v,Transform pitch,bool browning,float advance=M4CommanderMotion.GunAdvance)
    {
        if(pitch!=null&&RoofGunSurfaces.Install(v,pitch))return;
        if(pitch==null)return;
        if(pitch.Find("ERRFO roof gun steel")is {} existing)
        {foreach(var part in existing.GetComponentsInChildren<VehicleDamagablePart>(true))GroundMechanismEntry.Add(v,part);return;}
        var muzzle=pitch.Find("firePos");
        if(muzzle==null || muzzle.localPosition.z<1)return;
        var root=M4SplitHatch.Child("ERRFO roof gun steel",pitch);
        root.SetActive(false);
        try
        {
            root.layer=v.gameObject.layer;
            var tip=muzzle.localPosition;
            float rear=browning?-.34f+advance:-.19f;
            float front=browning?.24f+advance:.31f;
            // Two narrow solids on the elevation axis. The muzzle and both grips remain clear.
            var receiver=root.AddComponent<BoxCollider>();
            receiver.center=new(tip.x,tip.y-.025f,(front+rear)*.5f);
            receiver.size=new(browning?.14f:.16f,.155f,front-rear);
            var barrelOwner=M4SplitHatch.Child("External machine-gun barrel",root.transform);
            var barrel=barrelOwner.AddComponent<BoxCollider>();
            float end=tip.z-.10f;
            barrel.center=new(tip.x,tip.y,(front+end)*.5f);
            barrel.size=new(.052f,.052f,end-front);
            var tube=Armor(v,barrelOwner,5,true);GroundLayeredArmor.Add(v,tube);ArmorViewerQueries.Register(v,tube,true,false);
            var body=Armor(v,root,5,true);GroundLayeredArmor.Add(v,body);ArmorViewerQueries.Register(v,body,true,false);
            GroundMechanismEntry.Add(v,tube);GroundMechanismEntry.Add(v,body);
            root.SetActive(true); // Native Awake registers this component with the owning vehicle.
        }
        catch{root.SetActive(false);UnityEngine.Object.Destroy(root);throw;}
    }
    internal static void Soviet(Vehicle v)
    {
        string id=string.IsNullOrEmpty(v.name_id)?v.gameObject.name:v.name_id;
        if(!id.Contains("DSHK",StringComparison.OrdinalIgnoreCase))return;
        try
        {
            // The closed-hatch seat can already point at the periscope during Start.
            var mount=v.transform.Find("DSHK")??v.transform.Find("MainTurret/AxisY/DSHK");
            var gun=mount?.GetComponent<TurretGun>();
            if(gun?.xAxis==null || gun.yAxis==null || gun.xAxis.transform.Find("DSHK_Mounted")==null)return;
            Install(v,gun.xAxis.transform,false);
            var ammo=gun.xAxis.transform.Find("DSHK_Mounted/DSHK_Mounted_Mag");
            if(ammo!=null)AmmoBox(v,ammo,new(-.194f,-.197f,-.061f),new(.308f,.158f,.224f));
            RoofMountCollision.Soviet(v,gun.yAxis.transform);
        }
        catch(Exception e){Plugin.Logger.LogWarning("Roof DShK collision "+v.name_id+": "+e.Message);}
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class RoofGunSteelSpawn
{
    private static void Postfix(Vehicle __instance)
    {
        RoofGunArmor.Soviet(__instance);
        try{RoofGunArmor.NativeBoxes(__instance);}
        catch(Exception e){Compatibility.Error("Roof ammunition boxes",__instance.name_id,e);}
        try{RoofGunSurfaces.Native(__instance);}
        catch(Exception e){Compatibility.Error("Roof gun native surfaces",__instance.name_id,e);}
        try{RoofMountCollision.LateSherman(__instance);}
        catch(Exception e){Compatibility.Error("Late Sherman cupola",__instance.name_id,e);}
    }
}

[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryPenetrateArmor))]
internal static class RoofSteelPenetration
{
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(VehicleDamagablePart __instance,BulletData __0,Vector3 __1,Vector3 __2,float __4,ref bool __result)
    {
        if(!RoofGunArmor.Isolated(__instance)||GroundLayeredArmor.IsSkirt(__instance)||GroundMechanismEntry.Contains(__instance))return true;
        float thickness=__0.IsHe()?__instance.armorThickness:__instance.GetPenetrationAtAngle(__4);
        __result=__0.CalculateMmPenetrationWithFallof(Vector3.Distance(__1,__2))>thickness;
        return false;
    }
}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryDamageWithExplosion))]
internal static class RoofSteelBlast
{
    private static bool Prefix(VehicleDamagablePart __instance)=>!RoofGunArmor.Isolated(__instance)||
        GroundMechanismEntry.Contains(__instance)&&GroundLayeredArmor.AllowsSupportDamage(__instance);
}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.HitPart))]
internal static class RoofSteelHit
{
    private static bool Prefix(VehicleDamagablePart __instance,ref bool __result)
    {
        if(!RoofGunArmor.Isolated(__instance)||GroundMechanismEntry.Contains(__instance)&&GroundLayeredArmor.AllowsSupportDamage(__instance))return true;
        __result=false;return false;
    }
}
