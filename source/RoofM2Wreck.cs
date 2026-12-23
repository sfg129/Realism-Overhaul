using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// A disabled hull can retain a rear-deck gun. Actual internal-explosion
// detachment is terminal, even when the original logical TurretY stays alive.
internal static class RoofM2Wreck
{
    internal static void Begin(Vehicle vehicle,bool detach)
    {
        if(vehicle==null)return;
        try{M4RoofGun.Cookoff(vehicle,detach);}
        catch(Exception e){Compatibility.Error("RoofM2Wreck","cupola",e);}
        try{RearDeckGun.Cookoff(vehicle,detach);}
        catch(Exception e){Compatibility.Error("RoofM2Wreck","rear-deck",e);}
    }
    internal static void Complete(Vehicle vehicle)
    {
        // Let the stock explosion finish its occupant damage before dismounting
        // survivors. Leaving in Prefix would remove them from SittedSoldiers.
        try{M4RoofGun.LeaveWreck(vehicle);RearDeckGun.LeaveWreck(vehicle);}
        catch(Exception e){Compatibility.Error("RoofM2Wreck","survivor exit",e);}
    }
    internal static void Drop(Vehicle vehicle,TurretGun gun,GameObject holder)
    {
        GameObject? debris=null;Mesh? baked=null;bool detached=false;
        try
        {
            var pitch=gun.xAxis.transform;
            Transform? source=null;Renderer? renderer=null;Mesh? mesh=null;
            RoofGunDropGeometry.Box[] shapes=Array.Empty<RoofGunDropGeometry.Box>();
            foreach(var candidate in pitch.GetComponentsInChildren<Renderer>(true))
            {
                if(candidate.name.Contains("LOD",StringComparison.OrdinalIgnoreCase))continue;
                var skin=candidate.TryCast<SkinnedMeshRenderer>();
                var nativeMesh=skin!=null?skin.sharedMesh:candidate.GetComponent<MeshFilter>()?.sharedMesh;
                if(nativeMesh==null)continue;
                bool audited=RoofGunSurfaces.Loose(nativeMesh,out var boxes);
                if(!audited&&candidate.transform.name!="M2_Browning_Body")continue;
                source=candidate.transform;renderer=candidate;mesh=nativeMesh;shapes=boxes;
                if(skin!=null){baked=new Mesh{name="ERRFO fallen gun baked visual"};skin.BakeMesh(baked,false);mesh=baked;}
                break;
            }
            if(source==null||mesh==null||renderer==null)
                throw new InvalidDataException("Loose roof gun model unavailable; vehicle="+vehicle.name_id+";gun="+gun.name+";axis="+pitch.name);
            // Copy ONLY the gun mesh/materials. Never clone TurretGun, seats,
            // vehicle armor callbacks, audio, muzzle effects or interaction scripts.
            debris=new GameObject("ERRFO fallen roof gun");debris.SetActive(false);
            debris.transform.SetPositionAndRotation(pitch.position,pitch.rotation);
            debris.transform.localScale=pitch.lossyScale;
            var model=new GameObject("M2HB mesh");model.transform.SetParent(debris.transform,false);
            var local=MotionFrameMath.Multiply(pitch.worldToLocalMatrix,source!.localToWorldMatrix);
            if(!SupportPoseMath.Decompose(local,out var visualPosition,out var visualRotation,out var visualScale))throw new InvalidDataException("Nonrigid loose roof gun visual");
            model.transform.SetLocalPositionAndRotation(visualPosition,visualRotation);model.transform.localScale=visualScale;
            model.AddComponent<MeshFilter>().sharedMesh=mesh;
            var copy=model.AddComponent<MeshRenderer>();copy.sharedMaterials=renderer.sharedMaterials;
            copy.shadowCastingMode=renderer.shadowCastingMode;copy.receiveShadows=renderer.receiveShadows;
            if(shapes.Length>0)
            {
                var collision=M4SplitHatch.Child("M2HB dynamic compound",debris.transform);
                collision.transform.SetLocalPositionAndRotation(visualPosition,visualRotation);
                collision.transform.localScale=visualScale;
                foreach(var shape in shapes)
                {
                    var box=collision.AddComponent<BoxCollider>();
                    box.center=new(shape.Center.X,shape.Center.Y,shape.Center.Z);
                    box.size=new(shape.Size.X,shape.Size.Y,shape.Size.Z);
                }
            }
            else
            {
                // Preserve audited legacy box variants, including the barrel
                // child. Never attach the non-convex armor query mesh here.
                var steel=pitch.Find("ERRFO roof gun steel");
                var boxes=steel?.GetComponentsInChildren<BoxCollider>(true);
                if(boxes==null||boxes.Length==0)throw new InvalidDataException("Loose gun collision unavailable; vehicle="+vehicle.name_id+";gun="+gun.name+";mesh="+mesh.name);
                foreach(var original in boxes)
                {
                    var relative=MotionFrameMath.Multiply(pitch.worldToLocalMatrix,original.transform.localToWorldMatrix);
                    if(!SupportPoseMath.Decompose(relative,out var pos,out var rot,out var scale))throw new InvalidDataException("Nonrigid loose M2 box");
                    var collision=M4SplitHatch.Child("M2HB legacy compound",debris.transform);
                    collision.transform.SetLocalPositionAndRotation(pos,rot);collision.transform.localScale=scale;
                    var box=collision.AddComponent<BoxCollider>();box.center=original.center;box.size=original.size;
                }
            }
            var body=debris.AddComponent<Rigidbody>();body.mass=25;body.useGravity=true;
            body.interpolation=RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            body.angularDrag=.15f;
            var parentBody=vehicle.GetComponent<Rigidbody>();
            var velocity=parentBody!=null?parentBody.GetPointVelocity(pitch.position):Vector3.zero;
            // Stock stationary M2's loose-part path uses 25 kg, a short upward
            // kick and tumble; keep that behavior instead of launching another turret.
            debris.SetActive(true);
            body.velocity=velocity+new Vector3(UnityEngine.Random.Range(-1.5f,1.5f),2,
                UnityEngine.Random.Range(-1.5f,1.5f));
            body.angularVelocity=new(UnityEngine.Random.Range(-2f,2f),UnityEngine.Random.Range(-1f,1f),UnityEngine.Random.Range(-2f,2f));
            Object.Destroy(debris,90);if(baked!=null)Object.Destroy(baked,90);detached=true;
        }
        catch
        {
            if(debris!=null)Object.Destroy(debris);if(baked!=null)Object.Destroy(baked);
            throw;
        }
        finally
        {
            gun.StopFire();gun.enabled=false;
            // A cupola occupant can be parented under this holder. Do not
            // deactivate the hierarchy and suspend the soldier's native death
            // or dismount coroutine along with the gun.
            if(detached&&holder!=null)
            {
                foreach(var visual in holder.GetComponentsInChildren<Renderer>(true))
                    if(visual.GetComponentInParent<Soldier>()==null)visual.enabled=false;
                foreach(var collider in holder.GetComponentsInChildren<Collider>(true))
                    if(collider.GetComponentInParent<Soldier>()==null)collider.enabled=false;
            }
        }
    }
}

[HarmonyPatch]
internal static class RoofM2CookoffSequence
{
    private static readonly Dictionary<Type,(PropertyInfo State,PropertyInfo Owner)> access=new();
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach(var parent in new[]{typeof(MovableVehicle),typeof(Vehicle)})
        {
            var type=parent.GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
                .Single(t=>t.Name.StartsWith("_LoosePartsFX_d__",StringComparison.Ordinal));
            access[type]=(type.GetProperty("__1__state")??throw new MissingMemberException(type.Name,"state"),
                type.GetProperty("__4__this")??throw new MissingMemberException(type.Name,"vehicle"));
            yield return AccessTools.Method(type,"MoveNext");
        }
    }
    private static void Prefix(object __instance,out Vehicle? __state)
    {
        __state=null;
        try
        {
            var fields=access[__instance.GetType()];
            int stage=(int)fields.State.GetValue(__instance)!;
            if(stage!=0&&stage!=1)return;
            var vehicle=fields.Owner.GetValue(__instance) as Vehicle;
            if(vehicle==null)return;
            RoofM2Wreck.Begin(vehicle,stage==1);
            if(stage==1)__state=vehicle;
        }
        catch(Exception e){Compatibility.Error("RoofM2Wreck","detach sequence",e);}
    }
    private static void Postfix(Vehicle? __state){if(__state!=null)RoofM2Wreck.Complete(__state);}
}

[HarmonyPatch(typeof(MovableVehicle),nameof(MovableVehicle.OnFuelTankDestroyed))]
internal static class RoofM2FuelDestroyed
{
    private static void Prefix(MovableVehicle __instance)
    {if(__instance.loosePartsOnInternalExplosion?.Length>0)RoofM2Wreck.Begin(__instance,false);}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.LoosePartsFXImmediate))]
internal static class RoofM2ImmediateDetach
{
    private static void Prefix(Vehicle __instance)=>RoofM2Wreck.Begin(__instance,true);
    private static void Postfix(Vehicle __instance)=>RoofM2Wreck.Complete(__instance);
}

[HarmonyPatch]
internal static class RoofM2WreckFire
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach(var method in typeof(TurretGun).GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly))
            if(method.Name is "StartFire" or "HoldFire")yield return method;
    }
    private static bool Prefix(TurretGun __instance)
        =>!M4RoofGun.Lost(__instance)&&(RearDeckGun.For(__instance) is not {Intact:false});
}
