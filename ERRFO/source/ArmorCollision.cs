using UnityEngine;

namespace ERRFO;

// Armor shapes are queried by projectiles. Preserve the original shape for
// existing rigidbody contacts when an armor layout replaces or resizes it.
internal static class ArmorCollision
{
    internal const int ContactLayer = 2; // Unity Ignore Raycast
    internal const string ContactPrefix = "ERRFO armor contact hull ";

    internal readonly record struct Filter(LayerMask Include, LayerMask Exclude, int Priority)
    {
        internal static Filter Read(Collider collider) =>
            new(collider.includeLayers, collider.excludeLayers, collider.layerOverridePriority);

        internal void Apply(Collider collider)
        {
            collider.includeLayers = Include;
            collider.excludeLayers = Exclude;
            collider.layerOverridePriority = Priority;
        }
    }

    internal static bool IsQueryOnly(Collider collider) => collider.layerOverridePriority == int.MaxValue
        && collider.includeLayers.value == 0 && collider.excludeLayers.value == -1;

    internal static bool IsContactHull(Transform child) => child.gameObject.layer == ContactLayer
        && child.name.StartsWith(ContactPrefix, StringComparison.Ordinal);

    internal static IEnumerable<T> ActiveContactColliders<T>(Transform parent) where T : Collider
    {
        foreach (var collider in parent.GetComponents<T>())
            if (collider.enabled && !collider.isTrigger && !IsQueryOnly(collider)) yield return collider;
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (!IsContactHull(child)) continue;
            foreach (var collider in child.GetComponents<T>())
                if (collider.enabled) yield return collider;
        }
    }

    internal static void QueryOnly(Collider collider)
    {
        ArmorBodyInertia.Request(collider);
        new Filter((LayerMask)0, (LayerMask)(-1), int.MaxValue).Apply(collider);
    }

    internal static GameObject CopyContact(Collider original) => CopyContactCore(original,null);

    // Preserved hulls move from the native Vehicle layer to ContactLayer.
    // Carry vehicle contact permission to that destination as well; keeping
    // only the native layer bit makes two preserved hulls exclude each other.
    internal static int RemapVehicleContacts(int contacts,int vehicleLayer)
        => vehicleLayer>=0&&vehicleLayer<32&&(contacts&(1<<vehicleLayer))!=0
            ? contacts|(1<<ContactLayer) : contacts;

    internal static int ContactPriority(int sourcePriority)
    {
        if (sourcePriority >= int.MaxValue - 1)
            throw new InvalidOperationException("Contact collider override priority cannot exceed query-only sentinel.");
        return Math.Max(2, sourcePriority + 1);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static GameObject CopyContactCore(Collider original,Dictionary<int,int>? matrix)
    {
        if (((int)ResourcesManager.bulletMask & (1 << ContactLayer)) != 0)
            throw new InvalidOperationException("The stock contact layer is included in the projectile mask.");

        var mesh = original.TryCast<MeshCollider>();
        var obj = M4SplitHatch.Child(ContactPrefix + (mesh?.sharedMesh?.name ?? original.name), original.transform);
        obj.SetActive(false);
        try
        {
            obj.layer = ContactLayer;
            // LandingCraft hulls (LVT2/LVT4 transport variants) have no root
            // Rigidbody and move via Transform while autoSyncTransforms=false.
            // Give bodyless contact copies a kinematic Rigidbody so PhysX and
            // CharacterController track them reliably like dynamic vehicle hulls.
            if (original.attachedRigidbody == null && original.GetComponentInParent<Rigidbody>() == null)
            {
                var body = obj.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.None;
                body.detectCollisions = true;
            }
            var collider = CopyShape(original, mesh, obj);
            collider.sharedMaterial = original.sharedMaterial;
            collider.contactOffset = original.contactOffset;

            int originalLayer = original.gameObject.layer;
            if(matrix==null||!matrix.TryGetValue(originalLayer,out int baseContacts))
            {
                baseContacts=0;
                for(int layer=0;layer<32;layer++)
                    if(!Physics.GetIgnoreLayerCollision(originalLayer,layer))baseContacts|=1<<layer;
                matrix?.Add(originalLayer,baseContacts);
            }
            int contacts = baseContacts | original.includeLayers.value;
            contacts &= ~original.excludeLayers.value;
            contacts = RemapVehicleContacts(contacts,LayerMask.NameToLayer("Vehicle"));
            new Filter((LayerMask)contacts, (LayerMask)~contacts, ContactPriority(original.layerOverridePriority)).Apply(collider);
            obj.SetActive(true);
            return obj;
        }
        catch
        {
            UnityEngine.Object.Destroy(obj);
            throw;
        }
    }

    private static Collider CopyShape(Collider original, MeshCollider? mesh, GameObject obj)
    {
        if (mesh?.sharedMesh is {} stockMesh && stockMesh != null)
        {
            var result = obj.AddComponent<MeshCollider>();
            result.cookingOptions = mesh.cookingOptions;
            result.convex = mesh.convex;
            result.sharedMesh = stockMesh;
            return result;
        }
        if (original.TryCast<BoxCollider>() is {} box && box != null)
        {
            var result = obj.AddComponent<BoxCollider>();
            result.center = box.center;
            result.size = box.size;
            return result;
        }
        if (original.TryCast<CapsuleCollider>() is {} capsule && capsule != null)
        {
            var result = obj.AddComponent<CapsuleCollider>();
            result.center = capsule.center;
            result.direction = capsule.direction;
            result.radius = capsule.radius;
            result.height = capsule.height;
            return result;
        }
        if (original.TryCast<SphereCollider>() is {} sphere && sphere != null)
        {
            var result = obj.AddComponent<SphereCollider>();
            result.center = sphere.center;
            result.radius = sphere.radius;
            return result;
        }
        throw new InvalidDataException("Unsupported stock armor contact shape: " + original.name);
    }
}
