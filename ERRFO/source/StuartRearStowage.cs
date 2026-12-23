using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class StuartRearStowage
{
    internal enum Hull { EarlyM3, CastM3, M5 }
    private const string GroupPrefix = "ERRFO armour group ";

    // These are the high-detail hulls. Lower LODs are children or renderers
    // of the same model, so the collision should stay at any viewing distance.
    internal static Hull Layout(Transform root)
    {
        if (root.Find("hull m5") != null) return Hull.M5;
        return root.Find("hull/hull m3a3") != null || root.Find("hull m3a3") != null
            ? Hull.CastM3 : Hull.EarlyM3;
    }

    internal static void AddArmor(Vehicle vehicle)
    {
        var root = vehicle.transform;
        string raw = vehicle.gameObject.name.Replace("(Clone)", "", StringComparison.Ordinal).TrimEnd();
        var roofGun = StuartRoofLayout.For(raw);
        if (raw != "M3A3 Recce" && roofGun == null) return;
        if (!GroundLayeredArmor.Available) return;
        if(USArmorSurfaceScope.Contains(GroundArmorGeometry.LayoutRoot(vehicle))&&GroundArmorGeometry.SurfaceApplied(vehicle))return;

        var hull = Layout(root);
        if (hull == Hull.EarlyM3)
        {
            if (GroundArmorGeometry.Marker(root,"ERRFO armor geometry Stuart hull sides and roof") != null
                && (root.Find("hull") ?? root.Find("lhhu m3a3.018")) is { } hullModel)
                EarlyWingChests(vehicle, root, hullModel);
        }
        else
        {
            var hullModel = hull == Hull.M5 ? root.Find("hull m5") : root.Find("hull") ?? root.Find("hull m3a3");
            var mesh = hullModel?.GetComponent<MeshFilter>()?.sharedMesh;
            // Only the late M5 mesh has the same rear chest and cradle as
            // the cast-body M3. Earlier M5s have a different engine cover.
            if (mesh != null && mesh.vertexCount is 9324 or 9414 or 9113)
            {
                float bottom = hull == Hull.M5 ? 1.160f : 1.064f;
                StorageChest(vehicle, root, hullModel!, hull, bottom, -2.458f, -1.961f, -2.224f);
                StorageBasket(vehicle, root, hullModel!, bottom);
            }
        }

        var turret = root.Find("TurretPivot/Turret1");
        if (roofGun == null || turret == null) return;
        if (roofGun.baseIndex == 3 && turret.Find("tirret m5a1") is { } housing)
            StowageMount(vehicle, turret, housing);
        else if (roofGun.baseIndex != 3)
            RoofGunSocket(vehicle, turret, roofGun);
    }

    internal static void RetireReplacedLateM5(Vehicle vehicle)
    {
        foreach(string path in new[]{"hull m5/ERRFO armour group Stuart stowage chest",
            "hull m5/ERRFO armour group Stuart open stowage basket",
            "TurretPivot/Turret1/tirret m5a1/ERRFO armour group M5A1 AA machine gun stowage"})
            vehicle.transform.Find(path)?.gameObject.SetActive(false);
    }

    internal static void RetireReplacedSurfaceHardware(Vehicle vehicle)
    {
        // Old generated containers must not coexist with the new actual-model
        // sheets. Explicit known paths only, once after successful replacement.
        foreach(string model in new[]{"hull","hull m3a3","hull m5","lhhu m3a3.018"})
            foreach(string group in new[]{"Stuart left rear chest","Stuart right rear chest","Stuart stowage chest","Stuart open stowage basket"})
                vehicle.transform.Find(model+"/"+GroupPrefix+group)?.gameObject.SetActive(false);
        vehicle.transform.Find("TurretPivot/Turret1/tirret m5a1/"+GroupPrefix+"M5A1 AA machine gun stowage")?.gameObject.SetActive(false);
    }

    internal static IEnumerable<Transform> DebrisPlates(Transform root)
    {
        var hull = Layout(root);
        var model = hull == Hull.M5 ? root.Find("hull m5")
            : root.Find("hull") ?? root.Find(hull == Hull.CastM3 ? "hull m3a3" : "lhhu m3a3.018");
        if (hull == Hull.EarlyM3)
        {
            foreach (var plate in Plates(model, "Stuart left rear chest", "lid", "sloped lid")) yield return plate;
            foreach (var plate in Plates(model, "Stuart right rear chest", "lid", "sloped lid")) yield return plate;
        }
        else
        {
            foreach (var plate in Plates(model, "Stuart stowage chest", "lid")) yield return plate;
            foreach (var plate in Plates(model, "Stuart open stowage basket", "rear rim", "floor",
                "sloped floor", "left rim", "right rim")) yield return plate;
        }
        var turret = root.Find("TurretPivot/Turret1/tirret m5a1");
        foreach (var plate in Plates(turret, "M5A1 AA machine gun stowage", "rear shield",
            "centre shield", "front shield")) yield return plate;

        static IEnumerable<Transform> Plates(Transform? frame, string name, params string[] names)
        {
            var group = frame?.Find(GroupPrefix + name);
            if (group == null) yield break;
            foreach (var n in names)
                if (GroundArmorGeometry.Marker(group,GroundArmorGeometry.LayerPrefix + n) is { } plate && plate != null) yield return plate;
        }
    }

    private const int StowageWallMm = 1;
    private const float StowageWallMetres = StowageWallMm * .001f;

    private static void EarlyWingChests(Vehicle vehicle, Transform frame, Transform visual)
    {
        const float inner = .7483f,outer = 1.1485f,bottom = 1.1177f;
        const float backShoulder = 1.482f,top = 1.5753f,rear = -1.9816f,shoulder = -1.8008f,front = -1.4121f;
        const float wall = StowageWallMetres,width = outer - inner;
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * (inner + outer) / 2;
            AddGroup(frame, visual, side < 0 ? "Stuart left rear chest" : "Stuart right rear chest", group =>
            {
                Plate(vehicle, group, "rear", new(x, (bottom + backShoulder) / 2, rear + wall / 2),
                    new(width, backShoulder - bottom, wall), StowageWallMm);
                Plate(vehicle, group, "front", new(x, (bottom + top) / 2, front - wall / 2),
                    new(width, top - bottom, wall), StowageWallMm);
                Plate(vehicle, group, "floor", new(x, bottom + wall / 2, (rear + front) / 2),
                    new(width, wall, front - rear), StowageWallMm);
                Plate(vehicle, group, "lid", new(x, top - wall / 2, (shoulder + front) / 2),
                    new(width, wall, front - shoulder), StowageWallMm);
                float rise = top - backShoulder,run = shoulder - rear;
                Plate(vehicle, group, "sloped lid", new(x, (top + backShoulder) / 2 - wall / 2, (rear + shoulder) / 2),
                    new(width, wall, Mathf.Sqrt(run * run + rise * rise)), StowageWallMm,
                    Quaternion.Euler(-Mathf.Atan2(rise, run) * Mathf.Rad2Deg, 0, 0));
                Side("inboard", side * (inner + wall / 2));
                Side("outboard", side * (outer - wall / 2));

                void Side(string name, float sideX)
                {
                    var panel = Part(vehicle, group, name, new(sideX, bottom, rear), StowageWallMm);
                    Box(panel, new(0, (backShoulder - bottom) / 2, run / 2), new(wall, backShoulder - bottom, run));
                    Box(panel, new(0, (top - bottom) / 2, (shoulder + front) / 2 - rear), new(wall, top - bottom, front - shoulder));
                }
            });
        }
    }

    private static void StorageChest(Vehicle vehicle, Transform frame, Transform visual, Hull hull,
        float bottom, float rear, float front, float slopeStart)
    {
        const float width = 1.10f,height = .476f,wall = StowageWallMetres;
        const float slopeRise = .218f;
        AddGroup(frame, visual, "Stuart stowage chest", group =>
        {
            // Each wall owns its own armour entry. The continuation ray
            // skips only the pierced wall and can find the opposite side.
            Plate(vehicle, group, "rear", new(0, bottom + height / 2, rear + wall / 2), new(width, height, wall), StowageWallMm);
            float slopedRun = front - slopeStart;
            // Keep the fitted chest just outside the sloped hull collider.
            float joinLow = hull == Hull.M5 ? 1.350f - bottom : 1.335f - bottom;
            float joinHigh = hull == Hull.M5 ? 1.568f - bottom : 1.535f - bottom;
            FrontWall("lower inboard wall", 0, slopeStart, joinLow, slopeStart);
            FrontWall("sloped inboard wall", joinLow, slopeStart, joinHigh, front);
            FrontWall("upper inboard wall", joinHigh, front, height, front);
            Plate(vehicle, group, "lid", new(0, bottom + height - wall / 2, (rear + front) / 2),
                new(width, wall, front - rear - 2 * wall), StowageWallMm);
            Plate(vehicle, group, "floor", new(0, bottom + wall / 2, (rear + slopeStart) / 2),
                new(width, wall, slopeStart - rear), StowageWallMm);

            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (width - wall) / 2;
                string name = side < 0 ? "left wall" : "right wall";
                var plate = Part(vehicle, group, name, new(x, bottom, 0), StowageWallMm);
                Box(plate, new(0, height / 2, (rear + slopeStart) / 2), new(wall, height - 2 * wall, slopeStart - rear - wall));
                Box(plate, new(0, (slopeRise + height) / 2, (slopeStart + front) / 2),
                    new(wall, height - slopeRise - wall, slopedRun - wall));
                // The short tapered edge is approximated by the diagonal floor.
            }

            void FrontWall(string name, float fromY, float fromZ, float toY, float toZ)
            {
                var rise = new Vector3(0, toY - fromY, toZ - fromZ);
                var tilt = Quaternion.Euler(Mathf.Atan2(rise.z, rise.y) * Mathf.Rad2Deg, 0, 0);
                Plate(vehicle, group, name, new(0, bottom + (fromY + toY) / 2, (fromZ + toZ) / 2 - wall / 2),
                    new(width, rise.magnitude, wall), StowageWallMm, tilt);
            }
        });
    }

    private static void StorageBasket(Vehicle vehicle, Transform frame, Transform visual, float bottom)
    {
        const float wall = StowageWallMetres,rear = -2.694f,front = -2.459f,width = 1.10f;
        AddGroup(frame, visual, "Stuart open stowage basket", group =>
        {
            Plate(vehicle, group, "rear rim", new(0, bottom + .174f, rear + wall / 2), new(width, .196f, wall), StowageWallMm);
            Plate(vehicle, group, "floor", new(0, bottom + wall / 2, -2.527f), new(width, wall, .136f), StowageWallMm);
            Plate(vehicle, group, "sloped floor", new(0, bottom + .039f, -2.644f),
                new(width, wall, .132f), StowageWallMm, Quaternion.Euler(36, 0, 0));
            foreach (int side in new[] { -1, 1 })
                Plate(vehicle, group, side < 0 ? "left rim" : "right rim",
                    new(side * (width - wall) / 2, bottom + .155f, (rear + front) / 2),
                    new(wall, .233f, front - rear - wall), StowageWallMm);
        });
    }

    private static void StowageMount(Vehicle vehicle, Transform turret, Transform visual)
    {
        AddGroup(turret, visual, "M5A1 AA machine gun stowage", group =>
        {
            // Three sections approximate the curved shield without covering
            // the opening above it. The projecting socket is part of it.
            Plate(vehicle, group, "rear shield", new(.769f, .349f, -.690f), new(.013f, .36f, .34f), StuartRoofHardware.ArmorThickness, Quaternion.Euler(0, 17, 0));
            Plate(vehicle, group, "centre shield", new(.846f, .418f, -.385f), new(.013f, .49f, .32f), StuartRoofHardware.ArmorThickness, Quaternion.Euler(0, 12, 0));
            Plate(vehicle, group, "front shield", new(.892f, .371f, -.063f), new(.013f, .40f, .33f), StuartRoofHardware.ArmorThickness, Quaternion.Euler(0, 2, 0));
            // The visible mount has no continuous floor beneath these guards.
            // A broad base here seals the open underside for armor and debris.
            Plate(vehicle, group, "socket", new(.716f, .737f, -.274f), new(.093f, .348f, .093f),
                StuartRoofHardware.ArmorThickness);
        });
    }

    private static void RoofGunSocket(Vehicle vehicle, Transform turret, StuartRoofLayout layout)
    {
        Vector3 bearing = layout.Mount + layout.BearingOffset;
        // The socket is moulded into the native turret; it stays fixed when the gun traverses.
        bearing.y = layout.baseIndex == 0 ? .660f : .440f;
        AddGroup(turret, turret, "Stuart M1919 socket", group =>
            Plate(vehicle, group, "socket", bearing, new(.096f, .348f, .096f), StuartRoofHardware.ArmorThickness));
    }

    private static void AddGroup(Transform frame, Transform visual, string name, Action<Transform> build)
    {
        name = GroupPrefix + name;
        if (visual.Find(name) != null) return;
        var group = M4SplitHatch.Child(name, frame);
        group.SetActive(false);
        group.transform.SetParent(visual, true);
        try
        {
            build(group.transform);
            group.SetActive(true);
        }
        catch
        {
            UnityEngine.Object.Destroy(group);
            throw;
        }
    }

    private static void Plate(Vehicle vehicle, Transform group, string name, Vector3 center,
        Vector3 size, float thickness, Quaternion? rotation = null)
    {
        var part = Part(vehicle, group, name, center, thickness);
        if (rotation is { } tilt) part.localRotation = tilt;
        Box(part, Vector3.zero, size);
    }

    private static Transform Part(Vehicle vehicle, Transform group, string name, Vector3 center, float thickness)
    {
        var obj = M4SplitHatch.Child(GroundArmorGeometry.LayerPrefix + name, group);
        obj.transform.localPosition = center;
        RoofGunArmor.Armor(vehicle, obj, thickness, false);
        GroundLayeredArmor.Add(vehicle, obj.GetComponent<VehicleDamagablePart>());
        return obj.transform;
    }

    private static void Box(Transform part, Vector3 center, Vector3 size)
    {
        var box = part.gameObject.AddComponent<BoxCollider>();
        box.center = center;
        box.size = size;
        ArmorCollision.QueryOnly(box);
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class StuartRearStowageSpawn
{
    private static void Postfix(Vehicle __instance)
    {
        try { StuartRearStowage.AddArmor(__instance); }
        catch (Exception e) { Compatibility.Error("StuartRearStowage", "rear stowage", e); }
    }
}
