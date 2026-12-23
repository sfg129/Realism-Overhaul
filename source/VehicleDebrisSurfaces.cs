using UnityEngine;

namespace ERRFO;

// Prepared after vehicle assembly, before firing. These shapes only take part in debris physics.
internal sealed partial class VehicleDebrisSurfaces
{
    internal const int ProxyLayer = 2;
    private const int DebrisMask = 1 << MachineGunDebrisBudget.Layer;
    internal readonly List<Collider> Supports = new();
    internal readonly List<Collider> Replaced = new();
    private readonly HashSet<IntPtr> supportedArmor = new();
    internal readonly Dictionary<IntPtr,Collider> SupportSources = new();
    private int fittedMeshes,fittedPrimitives,virtualCapsSkipped;
    private readonly HashSet<IntPtr> contactIds=new();
    internal Bounds LocalBounds {get;private set;}
    internal Vector3 SweepMin {get;private set;}
    internal Vector3 SweepMax {get;private set;}
    private readonly Dictionary<int,Collider> byInstance=new();
    internal bool ProxyOnly {get;private set;}
    internal bool TrySupport(int id,out Collider? shape)=>byInstance.TryGetValue(id,out shape);
    internal bool Owns(Collider collider)=>contactIds.Contains(collider.Pointer);
    private void CacheBounds(Vehicle vehicle)
    {
        contactIds.Clear();byInstance.Clear();ProxyOnly=true;
        var root=vehicle.transform;
        bool first=true;Bounds combined=default;
        var toHull=root.worldToLocalMatrix;
        foreach(var support in Supports)
        {
            contactIds.Add(support.Pointer);
            byInstance[support.GetInstanceID()]=support;
            if(support.gameObject.layer!=ProxyLayer)ProxyOnly=false;
            Bounds local;
            if(support.TryCast<MeshCollider>() is {} mesh&&mesh.sharedMesh!=null)local=mesh.sharedMesh.bounds;
            else if(support.TryCast<BoxCollider>() is {} box)local=new(box.center,box.size);
            else if(support.TryCast<CapsuleCollider>() is {} capsule)
            {var size=Vector3.one*(capsule.radius*2);size[capsule.direction]=capsule.height;local=new(capsule.center,size);}
            else if(support.TryCast<SphereCollider>() is {} sphere)local=new(sphere.center,Vector3.one*(sphere.radius*2));
            else continue;
            var bounds=GroundArmorQueryBatch.WorldBounds(toHull*VehicleMotionFrames.SupportMatrix(support),local);
            if(first){combined=bounds;first=false;}else combined.Encapsulate(bounds);
        }
        combined.Expand(.3f);LocalBounds=combined;SweepMin=combined.min;SweepMax=combined.max;
    }
    internal bool ContactsEnabled {get;private set;}
    internal void SetContacts(bool active)
    {
        active&=DebrisSettings.GenerationEnabled&&DebrisSettings.Physics&&Landing!=DebrisLanding.None;
        if(ContactsEnabled==active)return;
        ContactsEnabled=active;
        foreach(var support in Supports)if(support!=null){support.enabled=active;VehicleMotionFrames.SupportEnabled(support,active);}
    }

    internal Opening? Hatch { get; private set; }

    internal readonly record struct Opening(Transform Frame, Vector3 Centre, Vector2 HalfSize, bool Round,
        float InnerSurface, float InnerSlope, Func<bool>? IsOpen, Collider? Roof, Collider? Interior = null,Collider[]? RoofSupports=null,Collider[]? InteriorSupports=null)
    {
        internal void SetPair(Collider debris,List<Collider> ignored,bool roof,bool ignore)
        {
            var copies=roof?RoofSupports:InteriorSupports;
            if(copies is {Length:>0})
            {
                foreach(var c in copies)if(ignore)MachineGunDebrisSpace.SetPair(debris,c,ignored);else MachineGunDebrisSpace.ResumePair(debris,c,ignored);
            }
            else
            {
                var original=roof?Roof:Interior;
                if(original!=null){if(ignore)MachineGunDebrisSpace.SetPair(debris,original,ignored);else MachineGunDebrisSpace.ResumePair(debris,original,ignored);}
            }
        }
        internal bool Contains(Vector3 local, float margin = 0)
        {
            float x = (local.x - Centre.x) / (HalfSize.x + margin);
            float z = (local.z - Centre.z) / (HalfSize.y + margin);
            return Round ? x * x + z * z < 1 : Mathf.Abs(x) < 1 && Mathf.Abs(z) < 1;
        }

        internal bool FullyInside(Vector3 local)
        {
            float surface = InnerSurface + (local.x - Centre.x) * InnerSlope;
            // Wait for the whole casing to clear the visible inner floor, or
            // to pass behind the inner side wall below the lip.
            return local.y <= surface - .055f
                || local.y <= Centre.y - .32f && !Contains(local, .055f);
        }
    }

    internal VehicleDebrisSurfaces(Vehicle vehicle,DebrisLanding landing)
    {
        Landing=landing;
        InitializeLanding(vehicle);
        var root = vehicle.transform;
        try
        {
            string raw = vehicle.gameObject.name.Replace("(Clone)", "", StringComparison.Ordinal).TrimEnd();
            string id = GroundWeaponPolicy.Normalize(raw);
            // Start postfix order can put the stowage pass before the main armor
            // marker exists. Ensure its idempotent groups before caching supports.
            if(id=="M3A3RECCE"||StuartRoofLayout.For(raw)!=null)StuartRearStowage.AddArmor(vehicle);
            if(GroundArmorGeometry.SurfaceApplied(vehicle))
            {
                SurfaceArmor(vehicle);
                if((Landing&(DebrisLanding.HullInside|DebrisLanding.TurretInside))!=0)OpenVehicle(root,id);
                if(StuartRoofLayout.For(raw)!=null&&!USArmorSurfaceScope.Contains(GroundArmorGeometry.LayoutRoot(vehicle)))StuartRearDebris(root);
            }
            else if (id == "M3A3RECCE")
            {
                Recce(root);
                StuartRearDebris(root);
            }
            else if (StuartRoofLayout.For(raw) is { } stuart)
            {
                Stuart(root, id, stuart);
                StuartRearDebris(root);
            }
            else if (id is "SDKFZ251" or "SDKFZ2511939") Halftrack(root);
            else if (id is "STUGIII" or "STUGIIIF8" or "STUH42") AssaultGun(root, id);
            else if (id is "ISU122SDSHK" or "ISU152DSHK" or "ISU122DSHK") Isu(vehicle, root);
            else if (id is "IS21944DSHK" or "IS21944" or "IS2") Is2(root);
            else if (id.Contains("SHERMAN", StringComparison.Ordinal)) Sherman(root, raw);
            else OpenVehicle(root, id);
            FittedPanzerAndSkirts(vehicle);
            // Fitted external armor is also query-only. Prepare its contact copy
            // with the live vehicle, including inactive camouflage
            // children so later skin switches retain the same support.
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name.StartsWith(GroundArmorGeometry.LayerPrefix, StringComparison.Ordinal)
                    || child.name.StartsWith(GroundArmorGeometry.Prefix,StringComparison.Ordinal))
                    AddArmorSupport(child);
            NativeBasic(vehicle);
            NativeGuns(vehicle);
            RefreshLids(vehicle);
            ApplyLanding(vehicle);
            CacheBounds(vehicle);
            Plugin.Logger.LogInfo($"DEBRIS SURFACES: vehicle={vehicle.name_id}; supports={Supports.Count}; fittedMeshes={fittedMeshes}; fittedPrimitives={fittedPrimitives}; replaced={Replaced.Count}; virtualCapsSkipped={virtualCapsSkipped}; casePriority={MachineGunDebrisBudget.ContactPriority}; contactPriority>=1; armor query-only retained");
        }
        catch
        {
            foreach(var support in Supports)if(support!=null)VehicleMotionFrames.DiscardSupport(support);
            Supports.Clear();SupportSources.Clear();throw;
        }
    }

    private void SurfaceArmor(Vehicle vehicle)
    {
        var root=vehicle.transform;
        foreach(var native in GroundArmorGeometry.SurfaceNativeFrames(vehicle))
        {
            if(native!=null)Replaced.AddRange(DebrisContactExclusions.Shapes<Collider>(native));
        }
        foreach(var binding in VehicleMotionFrames.ArmorBindings(vehicle).ToArray())
            if(binding.View!=null)
                foreach(var mesh in binding.View.GetComponentsInChildren<MeshCollider>(true))
                    if(mesh.sharedMesh!=null&&GroundArmorQueryBatch.IsSurface(mesh.sharedMesh))AddArmorSupport(mesh.transform);
        if(GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(vehicle))=="M4A375SHERMAN"&&!USArmorSurfaceScope.Contains(GroundArmorGeometry.LayoutRoot(vehicle)))
            VehicleRoofDetails.InstallCupola(vehicle);
        FittedDetails(root);
    }

    private void Stuart(Transform root, string id, StuartRoofLayout layout)
    {
        // Armor replacements are query-only. Debris needs explicit copies of
        // the fitted closed hull and roof, including pieces on native owners.
        AddArmorSupport(root);
        var body = root.Find("hull m5") ?? root.Find("hull") ?? root.Find("lhhu m3a3.018");
        if (body != null) AddArmorSupport(body);
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            if (child.name.StartsWith(GroundArmorGeometry.Prefix + "Hull roof", StringComparison.Ordinal)
                || child.name.StartsWith(GroundArmorGeometry.Prefix + "Stuart hull", StringComparison.Ordinal))
                AddArmorSupport(child);
        var tower = root.Find("TurretPivot/Turret1");
        if (tower == null) return;
        var cupola = tower.Find("m3a0 turret");
        if (cupola != null)
        {
            AddArmorSupport(GroundArmorGeometry.Marker(cupola,GroundArmorGeometry.Prefix + "Stuart commander cupola walls"));
            AddArmorSupport(GroundArmorGeometry.Marker(cupola,GroundArmorGeometry.Prefix + "Stuart commander cupola lid"));
        }
        if (StuartRearStowage.Layout(root) == StuartRearStowage.Hull.EarlyM3)
        {
            // M3 deck: broad flat plate and the sloped strip at the rear.
            Box(root, new(0, 1.56f, -1.13f), new(1.85f, .055f, 1.53f));
            Box(root, new(0, 1.535f, -2.005f), new(1.07f, .05f, .30f), Quaternion.Euler(-17, 0, 0));
        }
        else if (root.Find("hull m5") != null)
        {
            Deck(root, 0, 2.10f, -1.78f, -.69f, 1.697f, 1.697f);
            Deck(root, 0, 1.85f, -2.13f, -1.78f, 1.48f, 1.697f);
        }
        else
        {
            Deck(root, 0, 1.80f, -1.80f, -.69f, 1.588f, 1.588f);
            Deck(root, 0, 1.45f, -2.13f, -1.80f, 1.35f, 1.588f);
        }
        // Match the rear and chamfered sides independently of the armour layer.
        bool rounded = layout.style is "side" or "fold";
        float rear = rounded ? -.72f : -.61f;
        const float deck = -.022f;
        Wall(tower, new(-.40f, deck, rear), new(.40f, deck, rear), .68f);
        Wall(tower, new(-.40f, deck, rear), new(-.66f, deck, -.43f), .68f);
        Wall(tower, new(.40f, deck, rear), new(.66f, deck, -.43f), .68f);
        Wall(tower, new(-.66f, deck, -.43f), new(-.67f, deck, .44f), .66f);
        Wall(tower, new(.66f, deck, -.43f), new(.67f, deck, .44f), .66f);
    }

    private void Halftrack(Transform root)
    {
        if (!ReplaceMesh(root.Find("251_hull"), "251_hull_COLL")) return;
        // The convex armour mesh bridges the passenger compartment. Keep its
        // shape for gameplay and supply the open floor and walls to debris.
        Box(root, new(0, .70f, -1.16f), new(1.50f, .12f, 2.90f));
        ExteriorBox(root, new(0, 1.70f, .41f), new(1.50f, .08f, .66f));
        Box(root, new(0, 1.20f, -2.64f), new(1.49f, .91f, .10f));
        for (int side = -1; side <= 1; side += 2)
        {
            Box(root, new(side * .50f, .936f, -1.37f), new(.39f, .10f, 1.94f));
            Box(root, new(side * .755f, 1.24f, -1.16f), new(.10f, .97f, 2.91f));
            Box(root, new(side * .89f, 1.426f, -.04f), new(.24f, .10f, 2.86f));
        }
    }

    private void Recce(Transform root)
    {
        var hull = root.Find("hull m3a3");
        if (hull == null) return;
        var colliders=hull.GetComponents<MeshCollider>().Concat(DebrisContactExclusions.Shapes<MeshCollider>(hull));
        if (!colliders.Any(c => c.sharedMesh?.name == "hull_COLL" && c.sharedMesh.vertexCount == 236)) return;
        ReplaceMesh(hull,"hull_COLL");
        // The second stock collider is a transverse strip at the front edge
        // of the opening. It should not catch cases or links in mid-air.
        ReplaceBox(root,new(0,1.333f,.616f));

        // Model-space floor, deck and walls around the open compartment.
        // The convex gameplay hull still handles every other contact.
        Box(root, new(0, .515f, .13f), new(1.36f, .050f, 1.22f));
        Box(root, new(0, 1.057f, -1.28f), new(1.45f, 1.064f, 1.65f));
        Box(root, new(0, 1.062f, .86f), new(1.45f, 1.040f, .32f));
        Box(root, new(0, 1.368f, 1.46f), new(1.84f, .056f, .91f), Quaternion.Euler(23, 0, 0));
        Box(root, new(0, 1.13f, .61f), new(.16f, 1.12f, .16f));
        for (int side = -1; side <= 1; side += 2)
            Box(root, new(side * .895f, 1.062f, -.53f), new(.45f, 1.054f, 3.09f));
    }

    private void AssaultGun(Transform root, string id)
    {
        var hull = root.Find("STUG_III_G_Early");
        var back = hull?.Find("STUH_42_hatch_1.001");
        var front = hull?.Find("STUH_42_hatch_2.001");
        if (back == null || front == null) return;
        Lid(back);
        Lid(front);
        bool early = id == "STUGIIIF8";
        // Visible aperture lies between the two leaves, aft of the MG shield.
        var roof = root.Find("centerArmour");
        Hatch = new(root, early ? new(.675f, 1.955f, -.235f) : new(.625f, 2.025f, -.22f),
            new(.195f, .245f), false, early ? 1.128f : 1.432f, early ? 0 : -.216f,
            null, roof == null ? null : ArmorCollision.ActiveContactColliders<MeshCollider>(roof).FirstOrDefault());
    }

    private void Isu(Vehicle vehicle, Transform root)
    {
        var top = root.Find("ER2_ISU_152_Hull_COLL_TOP");
        var roof = top?.GetComponent<MeshCollider>();
        if (roof?.sharedMesh?.name != "ER2_ISU_152_Hull_COLL_TOP") return;
        Vector3 centre = top!.localPosition + new Vector3(.73f, 2.255f, .467f);
        var floor = root.Find("ER2_ISU_152_Hull_COLL_BASE");
        Hatch = new(root, centre, new(.245f, .245f), true, .374f, 0,
            () => DshkCommanderHatch.DebrisOpening(vehicle),
            ArmorCollision.ActiveContactColliders<MeshCollider>(top).FirstOrDefault(c => c.sharedMesh?.name == roof.sharedMesh.name),
            floor == null ? null : ArmorCollision.ActiveContactColliders<MeshCollider>(floor).FirstOrDefault());
        Box(root, centre + new Vector3(0, .025f, -.294f), new(.41f, .09f, .046f));
        Box(root, centre + new Vector3(-.294f, .025f, 0), new(.043f, .09f, .41f));
        Box(root, new(.14f, 2.292f, .89f), new(.20f, .10f, .16f));
        Box(root, new(-.50f, 2.27f, 1.13f), new(.54f, .064f, .48f));
    }

    private void Is2(Transform root)
    {
        var tower = root.Find("MainTurret/AxisY");
        if (tower == null) return;
        Ring(tower, new(-.48f, .96f, -.56f), .30f, .29f, .27f);
        Box(tower, new(.19f, .862f, -.44f), new(.48f, .055f, .38f));
        Box(tower, new(.055f, .856f, .41f), new(.23f, .12f, .12f));
    }

    private void Sherman(Transform root, string raw)
    {
        ShermanRearDeck(root);
        var tower = root.Find("TurretData/TurretY");
        var skin = tower?.Find("m4_erla_tower")?.GetComponent<MeshFilter>()?.sharedMesh;
        if (tower == null || skin == null) return;
        var vehicle=root.GetComponent<Vehicle>();
        if(vehicle!=null)VehicleRoofDetails.InstallCupola(vehicle);
        var markers=tower.GetComponentsInChildren<Transform>(true);
        // Keep the native fallback if the main armor layout was skipped after
        // a game update. Do not remove the only remaining turret support.
        if(markers.Any(t=>t.name.StartsWith(GroundArmorGeometry.Prefix+"Turret roof",StringComparison.Ordinal)))
            Replaced.AddRange(DebrisContactExclusions.Shapes<Collider>(tower));
        AddArmorSupport(tower);
        foreach(var marker in markers)
            // Replacing the stock solid turret excludes its rounded shoulders
            // and side walls too. Copy every rebuilt turret plate, not only the
            // thin horizontal roof; otherwise cases fall through the shoulders.
            if(marker.name.StartsWith(GroundArmorGeometry.Prefix,StringComparison.Ordinal)
                ||marker.name.StartsWith(GroundArmorGeometry.LayerPrefix,StringComparison.Ordinal)
                ||marker.name is "Vertical armor" or "Top 25.4 mm")AddArmorSupport(marker);
        FittedDetails(root);
    }

    private void ShermanRearDeck(Transform root)
    {
        var hull = root.Find("Hull") ?? root.Find("hull m4a1") ?? root.Find("hull m4a2 erla") ?? root.Find("hull m4a1.014");
        string? mesh = hull?.GetComponent<MeshCollider>()?.sharedMesh?.name;
        if (mesh is not ("m4a0_hull_coll" or "m4a0_hull_steeper_coll" or "m4a1 coll hull" or "m4a0_hull_long_coll")) return;
        bool cast = mesh == "m4a1 coll hull";
        float rear = mesh == "m4a0_hull_long_coll" ? -2.70f : cast ? -2.51f : -2.55f;
        float rearY = cast ? 1.645f : 1.651f;
        const float front = -.76f,frontY = 1.868f,half = .78f,slopeWidth = .52f,depth = .10f;
        Deck(root, 0, 2 * half + .023f, rear, front, rearY, frontY, depth);
        // Chamfered outer edges drop across the hull as well as to the
        // rear. Fit each of them to that plane instead of using a flat lid.
        for (int side = -1; side <= 1; side += 2)
        {
            float drop = cast ? .305f : .223f;
            var along = new Vector3(0, frontY - rearY, front - rear);
            var across = new Vector3(side * slopeWidth, -drop, 0);
            var normal = Vector3.Cross(along, across).normalized * side;
            var rotation = Quaternion.LookRotation(along, normal);
            var top = new Vector3(side * (half + slopeWidth / 2), (rearY + frontY - drop) / 2, (rear + front) / 2);
            Box(root, top - normal * (depth / 2), new(across.magnitude + .024f, depth, along.magnitude), rotation);
        }
    }

    private void Ring(Transform frame, Vector3 centre, float x, float z, float height)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            Box(frame, centre + new Vector3(side * x, 0, 0), new(.046f, height, z * 1.30f));
            Box(frame, centre + new Vector3(0, 0, side * z), new(x * 1.38f, height, .046f));
        }
    }

    private void Wall(Transform frame, Vector3 a, Vector3 b, float height)
    {
        var delta = b - a;
        Box(frame, (a + b) * .5f + Vector3.up * (height * .5f),
            new(.045f, height, delta.magnitude + .04f), Quaternion.LookRotation(delta));
    }

    private void Box(Transform frame, Vector3 centre, Vector3 size, Quaternion? rotation = null)
    {
        Supports.Add(AddBox(frame, centre, size, rotation ?? Quaternion.identity));
    }

    private bool AddArmorSupport(Transform? marker)
    {
        if (marker == null||!MayBuildArmor(marker)) return false;
        if(FittedDebrisMarker(marker))return false;
        // These 6mm query faces deliberately close a modelled open roof only
        // for projectile rules. They are not visible metal. Keep the genuine
        // M10 front 20mm / Scott rear 10mm strips, and the measured inner floor.
        if(DebrisContactExclusions.VirtualOpenRoof(marker.name))
        {virtualCapsSkipped++;return false;}
        bool added = false;
        foreach (var armor in marker.GetComponents<Collider>())
        {
            if (!armor.enabled || armor.isTrigger || !ArmorCollision.IsQueryOnly(armor)
                || supportedArmor.Contains(armor.Pointer)) continue;
            // Accessory boxes and baskets use primitive armor, not MeshCollider.
            // Preserve the same local shape and its camouflage/moving parent.
            var sourceMesh = armor.TryCast<MeshCollider>();
            if (sourceMesh != null && sourceMesh.sharedMesh == null) continue;
            if (sourceMesh == null && armor.TryCast<BoxCollider>() == null
                && armor.TryCast<CapsuleCollider>() == null && armor.TryCast<SphereCollider>() == null) continue;
            if(sourceMesh!=null&&GroundArmorQueryBatch.ConvexSupports(sourceMesh.sharedMesh) is {} pieces)
            {
                // Recreate each original convex piece, then place it on a
                // debris-only actor, separate from projectile query actors.
                var parent=marker;
                foreach(var piece in pieces)
                {
                    var proxy=CreateSurface(parent,Vector3.zero,Quaternion.identity);
                    try
                    {
                        var support=proxy.AddComponent<MeshCollider>();RoofMeshCache.Bind(support,piece);
                        support.sharedMaterial=armor.sharedMaterial;EnableSurface(support);
                        Supports.Add(support);SupportSources.Add(support.Pointer,armor);fittedMeshes++;added=true;
                    }
                    catch{DestroySupportObject(proxy);throw;}
                }
                supportedArmor.Add(armor.Pointer);continue;
            }
            var surface = CreateSurface(marker, Vector3.zero, Quaternion.identity);
            try
            {
                Collider collider;
                if (sourceMesh != null)
                {
                    var target=surface.AddComponent<MeshCollider>();
                    RoofMeshCache.Bind(target,sourceMesh.sharedMesh);
                    collider=target;
                }
                else if (armor.TryCast<BoxCollider>() is {} box && box != null)
                {
                    var target=surface.AddComponent<BoxCollider>();
                    target.center=box.center;target.size=box.size;collider=target;
                }
                else if (armor.TryCast<CapsuleCollider>() is {} capsule && capsule != null)
                {
                    var target=surface.AddComponent<CapsuleCollider>();
                    target.center=capsule.center;target.direction=capsule.direction;
                    target.radius=capsule.radius;target.height=capsule.height;collider=target;
                }
                else
                {
                    var sphere=armor.Cast<SphereCollider>();
                    var target=surface.AddComponent<SphereCollider>();
                    target.center=sphere.center;target.radius=sphere.radius;collider=target;
                }
                collider.sharedMaterial=armor.sharedMaterial;
                EnableSurface(collider);
                Supports.Add(collider);supportedArmor.Add(armor.Pointer);
                SupportSources.Add(collider.Pointer,armor);
                if(sourceMesh!=null)fittedMeshes++;else fittedPrimitives++;
                added = true;
            }
            catch
            {
                DestroySupportObject(surface);
                throw;
            }
        }
        return added;
    }

    internal static void Lid(Transform leaf)
    {
        // Register a lightweight request, not an always-active physics actor.
        // Some hatches are assembled before the weapon/vehicle Start callbacks.
        const string request="ERRFO deferred debris lid";
        if(leaf.Find(request)!=null)return;
        var marker=M4SplitHatch.Child(request,leaf);marker.SetActive(false);
        MountedMachineGunCases.QueuePreparation(leaf.GetComponentInParent<Vehicle>());
    }

    private static BoxCollider AddBox(Transform frame, Vector3 centre, Vector3 size, Quaternion rotation,bool active=false)
    {
        var box = CreateSurface(frame, centre, rotation).AddComponent<BoxCollider>();
        box.size = size;
        EnableSurface(box,active);
        return box;
    }

    private static void DestroySupportObject(GameObject obj)
    {if(obj!=null&&obj.GetComponent<Collider>() is {} collider)VehicleMotionFrames.DiscardSupport(collider);else UnityEngine.Object.Destroy(obj);}
    private static GameObject CreateSurface(Transform frame, Vector3 centre, Quaternion rotation)
    {
        var obj = M4SplitHatch.Child("ERRFO debris contact surface", frame);
        obj.SetActive(false);
        obj.layer = ProxyLayer;
        obj.transform.SetLocalPositionAndRotation(centre, rotation);
        return obj;
    }

    private static void EnableSurface(Collider collider,bool active=false)
    {
        collider.enabled=active;
        VehicleMotionFrames.AttachSupport(collider);
        collider.includeLayers = (LayerMask)DebrisMask;
        collider.excludeLayers = (LayerMask)~DebrisMask;
        collider.layerOverridePriority = 90;
        collider.gameObject.SetActive(true);
    }
    internal void IncludeContacts(Vehicle owner,IEnumerable<Collider> shapes)
    {
        bool changed=false;
        foreach(var shape in shapes)
        {
            if(shape==null||Supports.Any(c=>c.Pointer==shape.Pointer))continue;
            Supports.Add(shape);shape.enabled=ContactsEnabled;VehicleMotionFrames.SupportEnabled(shape,ContactsEnabled);changed=true;
        }
        if(changed)CacheBounds(owner);
    }

}
