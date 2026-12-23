using UnityEngine;

namespace ERRFO;

internal static class AircraftNativeArmor
{
    internal static bool OwnedBy(VehiclePlane plane,VehicleDamagablePart part)
    {
        // rootVeh is the game's cached association, not a hierarchy locator.
        // Resolve the real containing plane, including inherited detachable parts.
        var owner=part.GetComponentInParent<VehiclePlane>();
        return owner!=null&&owner.Pointer==plane.Pointer;
    }
    internal static VehicleDamagablePart? Resolve(VehiclePlane plane,AircraftArmorPresets.NativeArmor entry)
    {
        // Use the game's actual propeller damage components first. Their visual
        // object/collider may be renamed or moved by initialization/LOD setup.
        if(entry.Name.StartsWith("Propeller",StringComparison.Ordinal)&&plane.detachablePropellers!=null)
        {
            var propellers=plane.detachablePropellers.Where(p=>p!=null&&OwnedBy(plane,p)).ToArray();
            var exact=propellers.Where(p=>p.gameObject.name==entry.Name).ToArray();
            if(exact.Length==1)return exact[0];
            if(propellers.Length==1)return propellers[0];
        }
        var collider=Locate(plane,entry);
        var part=collider?.GetComponentInParent<VehicleDamagablePart>();
        // Never fall through to the root vehicle's general armor component.
        return part!=null&&part.transform.Pointer!=plane.transform.Pointer&&OwnedBy(plane,part)?part:null;
    }
    internal static Collider? Locate(VehiclePlane plane,AircraftArmorPresets.NativeArmor entry)
    {
        var target=plane.transform;bool valid=true;
        foreach(int index in entry.ChildIndices)
        {
            if(index>=target.childCount){valid=false;break;}
            target=target.GetChild(index);
        }
        bool Kind(Collider c)=>entry.Kind switch
        {"BoxCollider"=>c.TryCast<BoxCollider>()!=null,"SphereCollider"=>c.TryCast<SphereCollider>()!=null,"CapsuleCollider"=>c.TryCast<CapsuleCollider>()!=null,_=>false};
        Collider? collider=null;
        if(valid&&target.gameObject.name==entry.Name)
            collider=target.GetComponents<Collider>().Where(Kind).Skip(entry.ComponentTypeIndex).FirstOrDefault();
        if(collider==null)
        {
            var matches=plane.GetComponentsInChildren<Collider>(true).Where(c=>c.gameObject.name==entry.Name&&Kind(c)).ToArray();
            if(matches.Length==1)collider=matches[0];
        }
        var owner=collider?.GetComponentInParent<VehiclePlane>();
        return owner!=null&&owner.Pointer==plane.Pointer?collider:null;
    }
    internal static int Apply(VehiclePlane plane,AircraftArmorPresets.NativeArmor[] entries,List<(VehicleDamagablePart Part,float Armor)> originals,Dictionary<IntPtr,float>? metalSkin=null)
    {
        int applied=0;
        foreach(var entry in entries)
        {
            var part=Resolve(plane,entry);
            if(part==null)
            {Plugin.Logger.LogWarning($"AIR NATIVE ARMOR: no unique contained component {plane.gameObject.name}/{entry.Name}; other protection remains active.");continue;}
            if(!originals.Any(x=>x.Part.Pointer==part.Pointer))originals.Add((part,part.armorThickness));
            float before=part.armorThickness;part.armorThickness=entry.Minimum?MathF.Max(before,entry.Armor):entry.Armor;applied++;
            if(entry.Minimum&&part.armorThickness==entry.Armor&&metalSkin!=null)metalSkin[part.Pointer]=entry.Armor;
        }
        return applied;
    }
}
