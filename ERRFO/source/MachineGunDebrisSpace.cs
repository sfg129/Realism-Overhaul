using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Debris sees a hollow compartment. The original collision stays in use
// for shells, crew entry and movement. Proxies live on Ignore Raycast and
// accept contacts from the ejected-casing layer.
internal sealed class MachineGunDebrisSpace
{
    private const int ProxyLayer = 2;
    internal readonly Collider[] GunParts;
    internal readonly M10Interior? Interior;
    internal readonly FixedGunBeltSupport? BeltSupport;
    internal readonly VehicleDebrisSurfaces VehicleSurfaces;
    internal readonly Rigidbody? CarrierBody;
    internal readonly Vehicle Owner;
    internal readonly Transform OwnerTransform;

    internal MachineGunDebrisSpace(TurretGun gun, Vehicle owner, bool includeInterior, VehicleDebrisSurfaces surfaces)
    {
        Owner=owner;OwnerTransform=owner.transform;
        VehicleSurfaces = surfaces;
        CarrierBody = owner.GetComponent<Rigidbody>();
        var gunColliders=gun.GetComponentsInChildren<Collider>(true);
        var parts = gunColliders
            .Where(c => c != null && c.gameObject.layer != VehicleDebrisSurfaces.ProxyLayer
                && !c.isTrigger && c.TryCast<WheelCollider>() == null)
            .ToList();
        // Include contact copies of those same weapon shapes, without ignoring
        // the turret/deck supports elsewhere on the vehicle.
        foreach(var collider in gunColliders)
            if(collider!=null&&!collider.isTrigger&&ArmorCollision.IsContactHull(collider.transform))parts.Add(collider);
        // Stuart's fixed socket is attached to the tank turret, outside the gun.
        if(StuartRoofLayout.For(VehicleRoofDetails.Id(owner.transform))!=null)
        {
            var socket=owner.transform.Find("TurretPivot/Turret1/ERRFO armour group Stuart M1919 socket");
            if(socket!=null)parts.AddRange(socket.GetComponentsInChildren<Collider>(true));
        }
        if(GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(owner))=="M5A11944STUART"&&
            owner.transform.Find("TurretPivot/Turret1/tirret m5a1") is {} housing)
            foreach(int section in new[]{22,23,24,25,26})
                if(GroundArmorGeometry.Marker(housing,GroundArmorGeometry.LayerPrefix+"M5 AA mount "+section) is {} mount)
                    parts.AddRange(mount.GetComponents<Collider>());
        var sources=new HashSet<IntPtr>(parts.Select(c=>c.Pointer));
        foreach(var support in surfaces.Supports)
            if(surfaces.SupportSources.TryGetValue(support.Pointer,out var source)&&sources.Contains(source.Pointer))parts.Add(support);
        GunParts=parts.DistinctBy(c=>c.Pointer).ToArray();
        if (includeInterior)
        {
            Interior = M10Interior.Find(owner);
            if(Interior!=null)surfaces.IncludeContacts(owner,Interior.Surfaces);
        }
        else BeltSupport = FixedGunBeltSupport.Find(gun);
        // Layer exclusions belong to the preserved vehicle contact shape,
        // not a short-lived pooled debris/rigidbody pair. They survive native
        // collider enable/disable and exclude cases fired by other mounts too.
        foreach(var collider in surfaces.Replaced)DebrisContactExclusions.Exclude(collider);
        if(Interior!=null)foreach(var collider in Interior.Shells)DebrisContactExclusions.Exclude(collider);
    }

    // Mount and interior are immutable per space. Late landing routes append
    // to Replaced. Cache the retained identities only, never activation state.
    private HashSet<IntPtr>? ignoreIds;
    private int indexed;
    internal bool IgnoresMount(Collider other)
    {
        var list=VehicleSurfaces.Replaced;
        if(ignoreIds==null || indexed>list.Count)
        {
            var ids=new HashSet<IntPtr>();
            foreach(var c in GunParts)if(c!=null)ids.Add(c.Pointer);
            if(Interior!=null)foreach(var c in Interior.Shells)if(c!=null)ids.Add(c.Pointer);
            ignoreIds=ids;indexed=0;
        }
        while(indexed<list.Count)
        {
            var next=list[indexed];
            if(next!=null)ignoreIds.Add(next.Pointer);
            indexed++;
        }
        return ignoreIds.Contains(other.Pointer);
    }

    internal void Apply(Collider debris, List<Collider> ignored, bool ignoreMount = true)
    {
        if(DebrisSettings.GenerationEnabled&&DebrisSettings.Physics)VehicleSurfaces.SetContacts(true);
        if (ignoreMount) foreach (var mount in GunParts) SetPair(debris, mount, ignored);
        foreach (var replaced in VehicleSurfaces.Replaced) SetPair(debris, replaced, ignored);
        if (Interior == null || Interior.Surfaces.Any(c => c == null)) return;
        foreach (var shell in Interior.Shells) SetPair(debris, shell, ignored);
    }

    internal static void SetPair(Collider debris, Collider? target, List<Collider> ignored)
    {
        if (target == null || !target.enabled || !target.gameObject.activeInHierarchy || Physics.GetIgnoreCollision(debris, target)) return;
        Physics.IgnoreCollision(debris, target);
        ignored.Add(target);
    }

    internal static void ResumePair(Collider debris, Collider target, List<Collider> ignored)
    {
        if (target != null && ignored.Remove(target) && target.gameObject.activeInHierarchy)
            Physics.IgnoreCollision(debris, target, false);
    }

    internal static void Restore(Collider debris, List<Collider> ignored)
    {
        if (debris != null)
        {
            foreach (var target in ignored) if (target != null && target.gameObject.activeInHierarchy) Physics.IgnoreCollision(debris, target, false);
        }
        ignored.Clear();
    }

    internal sealed class M10Interior
    {
        private readonly Transform tower;
        internal readonly Collider[] Shells;
        internal readonly Collider[] Surfaces;
        private static readonly Dictionary<IntPtr, M10Interior> interiors = new();
        private M10Interior(Transform tower, Collider[] shells, Collider[] surfaces)
        { this.tower = tower; Shells = shells; Surfaces = surfaces; }

        internal static M10Interior? Find(Vehicle vehicle)
        {
            if (interiors.TryGetValue(vehicle.Pointer, out var old) && old.tower != null) return old;
            string id = GroundWeaponPolicy.Normalize(vehicle.gameObject.name);
            if (!id.StartsWith("M10WOLVERINE", StringComparison.Ordinal) && id != "M10ACHILLES") return null;
            var tower = vehicle.transform.Find("TurretData/TurretY");
            var body = vehicle.transform.Find("Hull");
            if(tower==null||body==null)return null;
            var roof=tower.GetComponents<MeshCollider>().Concat(DebrisContactExclusions.Shapes<MeshCollider>(tower))
                .FirstOrDefault(c=>c.sharedMesh?.name=="Turret_armor"&&c.sharedMesh.vertexCount==135);
            var hull=body.GetComponents<MeshCollider>().Concat(DebrisContactExclusions.Shapes<MeshCollider>(body))
                .FirstOrDefault(c=>c.sharedMesh?.name=="M10_Wolverine_armor"&&c.sharedMesh.vertexCount==240);
            if (roof == null || hull == null)
                return null;

            var surfaces = new List<Collider>(10);
            try
            {
                // Inner rear and side plates follow the traversing turret.
                Wall(new(-.92f, 1.05f, -.546f), new(-.58f, 1.05f, .755f), new(-1.082f, .355f, -.43f), new(-.72f, .355f, .66f));
                Wall(new(.58f, 1.05f, .755f), new(.92f, 1.05f, -.546f), new(.72f, .355f, .66f), new(1.082f, .355f, -.43f));
                Wall(new(-.92f, 1.05f, -.546f), new(0, 1.05f, -1.017f), new(-1.082f, .355f, -.43f), new(0, .355f, -1.08f));
                Wall(new(0, 1.05f, -1.017f), new(.92f, 1.05f, -.546f), new(0, .355f, -1.08f), new(1.082f, .355f, -.43f));
                Wall(new(-.58f, 1.05f, .755f), new(.58f, 1.05f, .755f), new(-.54f, .33f, 1.1f), new(.54f, .33f, 1.1f));
                // Measured against the hull visual: 1.22m floor and 1.72m decks.
                Box(vehicle.transform, new(0, 1.19f, .23f), new(2.2f, .06f, 1.87f));
                Box(vehicle.transform, new(0, 1.69f, 1.74f), new(2.18f, .06f, 1.17f));
                Box(vehicle.transform, new(-.92f, 1.69f, .23f), new(.32f, .06f, 1.87f));
                Box(vehicle.transform, new(.92f, 1.69f, .23f), new(.32f, .06f, 1.87f));
                var shells=DebrisContactExclusions.Shapes<MeshCollider>(tower).Concat(DebrisContactExclusions.Shapes<MeshCollider>(body)).ToArray();
                return interiors[vehicle.Pointer] = new M10Interior(tower!, shells, surfaces.ToArray());
            }
            catch
            {
                foreach (var surface in surfaces) if (surface != null) UnityEngine.Object.Destroy(surface.gameObject);
                throw;
            }

            void Wall(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var across = (b - a + d - c) * .5f;
                var down = (c - a + d - b) * .5f;
                var rotation = Quaternion.LookRotation(Vector3.Cross(across, -down), -down);
                Box(tower!, (a + b + c + d) * .25f, new((b - a).magnitude, down.magnitude, .055f), rotation);
            }

            void Box(Transform parent, Vector3 position, Vector3 size, Quaternion? rotation = null)
            {
                var obj = M4SplitHatch.Child("ERRFO M10 debris surface", parent);
                obj.SetActive(false);
                obj.layer = ProxyLayer;
                obj.transform.SetLocalPositionAndRotation(position, rotation ?? Quaternion.identity);
                var box = obj.AddComponent<BoxCollider>();
                surfaces.Add(box);
                box.size = size;
                box.includeLayers = (LayerMask)(1 << MachineGunDebrisBudget.Layer);
                box.excludeLayers = (LayerMask)~(1 << MachineGunDebrisBudget.Layer);
                box.layerOverridePriority = 90;
                VehicleMotionFrames.AttachSupport(box);
                obj.SetActive(true);
            }
        }

        internal static void Forget(Vehicle vehicle) => interiors.Remove(vehicle.Pointer);
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.OnDestroy))]
internal static class M10DebrisInteriorDestroy
{
    private static void Prefix(Vehicle __instance) => MachineGunDebrisSpace.M10Interior.Forget(__instance);
}
