using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class AircraftExternalArmor
{
    internal sealed class State
    {
        internal readonly List<GameObject> Added = new();
        internal readonly List<Collider> Replaced = new();
        internal VehiclePlane Plane=null!;
        internal readonly List<Mesh> Meshes=new();
        internal readonly HashSet<IntPtr> Structural=new();
        internal readonly List<(VehicleDamagablePart Part,float Armor)> NativeArmor=new();
        internal readonly Dictionary<IntPtr,float> MetalSkin=new();
    }
    private static readonly Dictionary<IntPtr,State> states=new();
    internal static IntPtr AddingTo;
    internal static bool Physical(AircraftArmorPanel panel)=>panel.PhysicalOverride??(panel.Name.Contains("glass",StringComparison.Ordinal)
        || panel.Name is "seat back 5/16 inch" or "head plate 7/16 inch" or "firewall 1/4 inch" or "coolant header front 1/4 inch"
        or "pilot rear armor" or "pilot upper rear armor" or "pilot upper canopy armor" or "gunner rear armor" or "gunner left lower skin" or "gunner right lower skin");
    internal static bool CoarseCanopy(string name,System.Numerics.Vector3 center,System.Numerics.Vector3 size)
        =>name=="aroundArmor" && center.Y>2.4f && size.X<.8f && size.Y<.8f && size.Z<2.2f;
    internal static void Install(VehiclePlane plane,AircraftArmorPanel[] panels)
    {
        if(states.ContainsKey(plane.Pointer))return;
        var state=new State{Plane=plane};states.Add(plane.Pointer,state);
        var rb=plane.rb;Vector3 center=default,inertia=default;Quaternion inertiaRotation=default;
        if(rb!=null){center=rb.centerOfMass;inertia=rb.inertiaTensor;inertiaRotation=rb.inertiaTensorRotation;}
        try
        {
            InstallNativeArmor(plane,state);
            foreach(var collider in plane.GetComponentsInChildren<BoxCollider>(true))
                if(collider.enabled && CoarseCanopy(collider.gameObject.name,AircraftProtection.V(collider.center),AircraftProtection.V(collider.size)))
                    Retire(state,collider);
            InstallShell(plane,state);
            InstallNativeDisabled(plane,state);
            foreach(var panel in panels.Where(Physical))
            {
                var go=new GameObject("ERRFO external "+panel.Name);state.Added.Add(go);
                go.transform.SetParent(plane.transform,false);go.layer=plane.gameObject.layer;
                if(panel.ClipPlanes!=null||panel.Polygon2D!=null)
                {
                    var mesh=AircraftArmorMeshes.Panel(panel);
                    var solid=go.AddComponent<MeshCollider>();AircraftArmorMeshes.Bind(solid,mesh);
                    ArmorCollision.QueryOnly(solid);
                    AddPart(plane,go,panel.Thickness,ImpactType.metal);solid.enabled=true;continue;
                }
                go.transform.localPosition=new(panel.Center.X,panel.Center.Y,panel.Center.Z);
                var up=System.Numerics.Vector3.Cross(panel.Normal,panel.Right);
                go.transform.localRotation=Quaternion.LookRotation(new(panel.Normal.X,panel.Normal.Y,panel.Normal.Z),new(up.X,up.Y,up.Z));
                var collider=go.AddComponent<BoxCollider>();collider.enabled=false;
                collider.isTrigger=false;collider.center=Vector3.zero;collider.size=new(panel.Width,panel.Height,.015f);
                ArmorCollision.QueryOnly(collider);
                AddPart(plane,go,panel.Thickness,panel.Name.EndsWith("lower skin",StringComparison.Ordinal)?ImpactType.wood:ImpactType.metal);
                collider.enabled=true;
            }
        }
        catch {Rollback(plane.Pointer);throw;}
        finally
        {if(rb!=null){rb.centerOfMass=center;rb.inertiaTensor=inertia;rb.inertiaTensorRotation=inertiaRotation;}}
    }
    internal static bool StructuralOriginal(IntPtr plane,Collider collider)=>states.TryGetValue(plane,out var s)&&s.Structural.Contains(collider.Pointer);
    internal static float SkinArmor(IntPtr plane,VehicleDamagablePart part)=>states.TryGetValue(plane,out var s)&&s.MetalSkin.TryGetValue(part.Pointer,out float armor)?armor:0;
    private static void InstallNativeArmor(VehiclePlane plane,State state)
    {
        var configured=AircraftArmorPresets.Find(plane.gameObject.name)??AircraftArmorPresets.Find(plane.name_id);
        if(configured==null)return;
        AircraftNativeArmor.Apply(plane,configured.NativeArmor,state.NativeArmor,state.MetalSkin);
    }
    private static void InstallNativeDisabled(VehiclePlane plane,State state)
    {
        var configured=AircraftArmorPresets.Find(plane.gameObject.name)??AircraftArmorPresets.Find(plane.name_id);
        if(configured==null)return;
        foreach(var entry in configured.NativeDisabled)
        {
            var collider=AircraftNativeArmor.Locate(plane,entry);
            if(collider==null){Plugin.Logger.LogWarning($"AIR NATIVE COLLIDER: no unique contained {plane.gameObject.name}/{entry.Name}/{entry.Kind}; replacement skipped.");continue;}
            if(collider.enabled)Retire(state,collider);
        }
    }

    private static void Retire(State state,Collider collider,bool structural=false)
    {
        if(!collider.isTrigger)state.Added.Add(ArmorCollision.CopyContact(collider));
        state.Replaced.Add(collider);
        if(structural)state.Structural.Add(collider.Pointer);
        collider.enabled=false;
    }

    private static VehicleDamagablePart AddPart(VehiclePlane plane,GameObject go,float armor,ImpactType impact)
    {
        AddingTo=go.Pointer;VehicleDamagablePart part;
        try{part=go.AddComponent<VehicleDamagablePart>();}finally{AddingTo=IntPtr.Zero;}
        part.rootVeh=plane;part.armorThickness=armor;part.impactType=impact;
        part.considerAngledArmor=true;part.canRicochet=false;
        part.damagePlayerOnCollision=false;part.damageHullOnGettingRammed=false;part.Awake();
        bool registered=false;
        if(plane.damageableParts!=null)for(int i=0;i<plane.damageableParts.Count;i++)if(plane.damageableParts[i]?.Pointer==part.Pointer){registered=true;break;}
        if(!registered)plane.RegisterDamageablePart(part);return part;
    }
    private static void InstallShell(VehiclePlane plane,State state)
    {
        var configured=AircraftArmorPresets.Find(plane.gameObject.name)??AircraftArmorPresets.Find(plane.name_id);
        if(configured!=null){InstallConfiguredShell(plane,state,configured.Shells);return;}
        if(!AircraftArmorLayout.Key(plane.gameObject.name).StartsWith("IL2",StringComparison.Ordinal))return;
        foreach(var source in plane.GetComponentsInChildren<Collider>(true).ToArray())
        {
            if(!source.enabled||source.isTrigger||source.gameObject.name!="aroundArmor")continue;
            System.Numerics.Vector3[][] faces;bool wing=false;
            if(source.TryCast<CapsuleCollider>() is CapsuleCollider capsule && capsule.direction==2)
                faces=AircraftShellGeometry.Capsule(AircraftProtection.V(capsule.center),capsule.radius,capsule.height,capsule.direction);
            else if(source.TryCast<BoxCollider>() is BoxCollider box && box.size.x>3 && box.center.y<2.4f)
            {faces=AircraftShellGeometry.Box(AircraftProtection.V(box.center),AircraftProtection.V(box.size)*.5f);wing=true;}
            else continue;
            foreach(var face in faces)for(int i=0;i<face.Length;i++)
            {
                var v=face[i];var p=plane.transform.InverseTransformPoint(source.transform.TransformPoint(new(v.X,v.Y,v.Z)));face[i]=AircraftProtection.V(p);
            }
            int built=0;
            foreach(var piece in AircraftShellGeometry.Split(faces,wing))
            {
                var vertices=new List<Vector3>();var triangles=new List<int>();
                foreach(var face in piece.Faces)
                {
                    int start=vertices.Count;vertices.AddRange(face.Select(v=>new Vector3(v.X,v.Y,v.Z)));
                    for(int i=1;i<face.Length-1;i++)
                    {
                        if(Vector3.Cross(vertices[start+i]-vertices[start],vertices[start+i+1]-vertices[start]).sqrMagnitude<1e-12f)continue;
                        triangles.Add(start);triangles.Add(start+i);triangles.Add(start+i+1);
                    }
                }
                if(triangles.Count<12)continue;
                if(triangles.Count/3>250)throw new InvalidOperationException("Aircraft hull convex mesh exceeds safe face limit");
                var go=new GameObject("ERRFO native shell "+piece.Armor+"mm");state.Added.Add(go);
                go.transform.SetParent(plane.transform,false);go.layer=source.gameObject.layer;
                var mesh=new Mesh();state.Meshes.Add(mesh);mesh.name=go.name;
                mesh.vertices=vertices.ToArray();mesh.triangles=triangles.ToArray();mesh.RecalculateBounds();
                var collider=go.AddComponent<MeshCollider>();collider.enabled=false;collider.sharedMesh=mesh;collider.convex=true;
                collider.sharedMaterial=source.sharedMaterial;collider.contactOffset=source.contactOffset;
                ArmorCollision.QueryOnly(collider);
                var part=AddPart(plane,go,piece.Armor,ImpactType.metal);
                var original=source.GetComponentInParent<VehicleDamagablePart>();
                if(original!=null)
                {
                    part.impactType=original.impactType;part.canRicochet=original.canRicochet;
                    part.damagePlayerOnCollision=original.damagePlayerOnCollision;
                    part.damageHullOnGettingRammed=original.damageHullOnGettingRammed;
                }
                collider.enabled=true;built++;
            }
            if(built==0)throw new InvalidOperationException("No native armor hull pieces");
            Retire(state,source,structural:true);
        }
        if(state.Structural.Count!=2)throw new InvalidOperationException("IL2 hull baseline differs: expected engine capsule and wing-root box");
    }
    private static void InstallConfiguredShell(VehiclePlane plane,State state,AircraftArmorPresets.Shell[] shells)
    {
        if(shells.Length==0)return;
        var sources=plane.GetComponentsInChildren<Collider>(true).ToArray().Where(c=>c.enabled&&!c.isTrigger&&c.gameObject.name=="aroundArmor")
            .Where(c=>c.TryCast<CapsuleCollider>()is CapsuleCollider cap&&cap.direction==2||c.TryCast<BoxCollider>()is BoxCollider box&&box.size.x>3&&box.center.y<2.4f).ToArray();
        if(sources.Length!=2)throw new InvalidOperationException("Configured IL2 hull baseline differs: expected two original primitives");
        foreach(var shell in shells)
        {
            var source=sources.Single(c=>shell.SourcePrimitive=="CapsuleCollider"?c.TryCast<CapsuleCollider>()!=null:c.TryCast<BoxCollider>()!=null);
            var mesh=AircraftArmorMeshes.Shell(shell);
            var go=new GameObject("ERRFO native shell "+shell.Armor+"mm "+shell.Id);state.Added.Add(go);go.transform.SetParent(plane.transform,false);go.layer=source.gameObject.layer;
            var collider=go.AddComponent<MeshCollider>();AircraftArmorMeshes.Bind(collider,mesh);collider.sharedMaterial=source.sharedMaterial;collider.contactOffset=source.contactOffset;
            ArmorCollision.QueryOnly(collider);
            var part=AddPart(plane,go,shell.Armor,ImpactType.metal);var original=source.GetComponentInParent<VehicleDamagablePart>();
            if(original!=null){part.impactType=original.impactType;part.canRicochet=original.canRicochet;part.damagePlayerOnCollision=original.damagePlayerOnCollision;part.damageHullOnGettingRammed=original.damageHullOnGettingRammed;}
            collider.enabled=true;
        }
        foreach(var source in sources)Retire(state,source,structural:true);
    }
    internal static void Rollback(IntPtr plane)
    {
        if(!states.Remove(plane,out var state))return;
        foreach(var original in state.NativeArmor)if(original.Part!=null)original.Part.armorThickness=original.Armor;
        foreach(var go in state.Added)
        {
            if(go==null)continue;
            var part=go.GetComponent<VehicleDamagablePart>();if(part!=null)state.Plane.damageableParts?.Remove(part);
            var collider=go.GetComponent<Collider>();if(collider!=null)collider.enabled=false;
            UnityEngine.Object.Destroy(go);
        }
        foreach(var collider in state.Replaced)if(collider!=null)collider.enabled=true;
        foreach(var mesh in state.Meshes)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
    }
    internal static void Shutdown()
    {foreach(var plane in states.Keys.ToArray())Rollback(plane);AircraftArmorMeshes.Clear();}
    internal static void Forget(IntPtr plane)
    {if(states.Remove(plane,out var state))foreach(var mesh in state.Meshes)if(mesh!=null)UnityEngine.Object.Destroy(mesh);}
}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.Awake))]
internal static class AircraftExternalPartAwake
{
    private static bool Prefix(VehicleDamagablePart __instance)
        =>AircraftExternalArmor.AddingTo==IntPtr.Zero || __instance.gameObject.Pointer!=AircraftExternalArmor.AddingTo;
}
