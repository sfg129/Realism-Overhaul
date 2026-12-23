using UnityEngine;

namespace ERRFO;

internal sealed partial class VehicleDebrisSurfaces
{
    private void OpenVehicle(Transform root, string id)
    {
        switch (id)
        {
            case "M8SCOTT":
                Scott(root);
                break;
            case "M8GRAYHOUND":
                Greyhound(root);
                break;
            case "M7PRIEST":
                Priest(root);
                break;
            case "M36JACKSON":
                Jackson(root);
                DestroyerRearDeck(root);
                break;
            case "SDKFZ222":
            case "SDKFZ222CHN":
                Sdkfz222(root);
                break;
            case "SDKFZ250":
                Sdkfz250(root);
                break;
            case "DUKWMG":
                Dukw(root);
                break;
            case "GMCCCKWOPENMG":
            case "GMCCCKWCAGEMG":
                Cckw(root);
                break;
            case "JEEPWILLYSMG":
                Willys(root);
                break;
            case "M15A1CGMC":
            case "MK28E1CGMC":
            case "M3HALFTRACKAA":
                AmericanHalftrack(root, true);
                break;
            case "M3HALFTRACKM45QUADMOUNT":
                AmericanHalftrack(root, false);
                Quadmount(root.Find("M45Quadmount"));
                break;
            case "M45QUADMOUNT":
                Quadmount(root);
                break;
            case "LVT2":
            case "LVT2MGS":
            case "LVT2MGSDRIVABLE":
                Lvt2(root);
                break;
            case "LVT4":
            case "LVT4MGS":
            case "LVT4MGSDRIVABLE":
                Lvt4(root);
                break;
            case "LVTA1":
                LvtRearGuns(root);
                break;
            case "LVTA4":
                LvtTurret(root);
                break;
            default:
                if (id.StartsWith("M10WOLVERINE", StringComparison.Ordinal) || id == "M10ACHILLES")
                {
                    AddArmorSupport(GroundArmorGeometry.FindMarker(root,"TurretData/TurretY/m4_erla_tower/" +
                        GroundArmorGeometry.LayerPrefix + "M10 counterweight"));
                    DestroyerRearDeck(root);
                }
                else if (id.StartsWith("M3HALFTRACK", StringComparison.Ordinal) || id is "M4A1HALFTRACK" or "M3A1HALFTRACKM1917")
                    AmericanHalftrack(root, false);
                break;
        }
    }

    private void Quadmount(Transform? mount)
    {
        var yaw = mount?.Find("AxisY");
        var pitch = yaw?.Find("pivotX");
        var baseFrame = mount?.Find("m45_quadmount");
        if (yaw == null || pitch == null || baseFrame == null) return;

        // Outboard-fed guns eject toward the two inner shields. The upper
        // guards follow elevation with the guns, the platform follows yaw.
        foreach (float x in new[] { -.663f, .088f })
            Box(pitch, new(x, -.156f, -.133f), new(.025f, .487f, .55f));
        foreach (float x in new[] { -.61f, .035f })
            Box(pitch, new(x, -.01f, .011f), new(.068f, .60f, .58f));

        Box(yaw, new(0, .455f, 0), new(1.025f, .025f, 1.025f));
        Box(yaw, new(0, 1.230f, .132f), new(.59f, .04f, .326f), Quaternion.Euler(49, 0, 0));
        Box(yaw, new(-.325f, .835f, -.052f), new(.05f, .61f, .77f));
        Box(yaw, new(.325f, .835f, -.052f), new(.05f, .61f, .77f));
        Box(mount!, new(0, .315f, .003f), new(.91f, .18f, .91f));
    }

    private bool ReplaceBox(Transform? parent,Vector3 center)
        =>DebrisContactExclusions.ReplaceBox(parent,center,Replaced);

    // Support a sloped surface with a thick underside. The upper face lies on
    // the two sampled edges of the visible panel.
    private void Deck(Transform frame, float x, float width, float rear, float front,
        float rearY, float frontY, float depth = .10f,bool interior=false)
    {
        float run = front - rear,rise = frontY - rearY;
        var rotation = Quaternion.Euler(-Mathf.Atan2(rise, run) * Mathf.Rad2Deg, 0, 0);
        var top = new Vector3(x, (rearY + frontY) / 2, (rear + front) / 2);
        if(interior)Box(frame, top - rotation * Vector3.up * (depth / 2),new(width,depth,Mathf.Sqrt(run*run+rise*rise)),rotation);
        else ExteriorBox(frame, top - rotation * Vector3.up * (depth / 2),new(width,depth,Mathf.Sqrt(run*run+rise*rise)),rotation);
    }

    private void DestroyerRearDeck(Transform root)
    {
        if (root.Find("Hull")?.GetComponent<MeshCollider>()?.sharedMesh?.name != "M10_Wolverine_armor") return;
        Deck(root, 0, 1.88f, -2.48f, -.76f, 1.72f, 1.72f);
        Deck(root, 0, 1.88f, -2.68f, -2.48f, 1.46f, 1.72f);
        for (int side = -1; side <= 1; side += 2)
        {
            var angle = Quaternion.Euler(0, 0, side * -31f);
            Box(root, new(side * 1.108f, 1.572f, -1.59f), new(.40f, .105f, 1.83f), angle);
        }
    }

    private bool ReplaceMesh(Transform? parent,string name)
        =>DebrisContactExclusions.ReplaceMesh(parent,name,Replaced);

    // Floor at the specified height, with a slim wall at each edge of the
    // opening. The corresponding solid stock block remains for gameplay.
    private void Compartment(Transform frame, Vector3 floor, float width, float length, float wallHeight)
    {
        Box(frame, floor - Vector3.up * .06f, new(width, .12f, length));
        for (int side = -1; side <= 1; side += 2)
        {
            Box(frame, floor + new Vector3(side * (width * .5f - .035f), wallHeight * .5f, 0),
                new(.07f, wallHeight, length));
            Box(frame, floor + new Vector3(0, wallHeight * .5f, side * (length * .5f - .035f)),
                new(width, wallHeight, .07f));
        }
    }

    private void Scott(Transform root)
    {
        var tower = root.Find("TurretPivot/Turret1");
        if (tower == null) return;
        if (ReplaceMesh(tower.Find("turret"), "turret_lod"))
            OpenHowitzerTurret(tower, -1.07f);
        if (!ReplaceMesh(root.Find("hull m8"), "hull m5_COLL")) return;
        ReplaceBox(root, new(0, 1.333f, .616f));
        Box(root, new(0, .32f, .07f), new(1.61f, .12f, 1.74f));
        ExteriorBox(root, new(0, 1.65f, -1.56f), new(2.19f, .10f, 1.26f));
        ExteriorBox(root, new(0, 1.53f, 1.18f), new(1.89f, .12f, .40f));
        ExteriorBox(root, new(0, 1.23f, 1.55f), new(1.89f, .11f, .48f), Quaternion.Euler(36, 0, 0));
        for (int side = -1; side <= 1; side += 2)
            Box(root, new(side * .954f, 1.51f, .10f), new(.35f, .16f, 2.18f));
    }

    private void OpenHowitzerTurret(Transform tower, float floor)
    {
        Box(tower, new(0, floor - .05f, .08f), new(1.34f, .10f, 1.44f));
        Wall(tower, new(-.42f, floor, -.78f), new(.42f, floor, -.78f), 1.76f);
        Wall(tower, new(-.42f, floor, -.78f), new(-.70f, floor, -.39f), 1.71f);
        Wall(tower, new(.42f, floor, -.78f), new(.70f, floor, -.39f), 1.71f);
        Wall(tower, new(-.70f, floor, -.39f), new(-.71f, floor, .71f), 1.66f);
        Wall(tower, new(.70f, floor, -.39f), new(.71f, floor, .71f), 1.66f);
        Box(tower, new(0, floor + 1.437f, .90f), new(1.32f, .65f, .26f));
    }

    private void Greyhound(Transform root)
    {
        var tower = root.Find("Turret");
        if (tower == null) return;
        bool replaced = ReplaceBox(tower.Find("backArmor"), new(0, .484f, .075f));
        replaced |= ReplaceBox(tower.Find("backArmor"), new(0, .497f, .075f));
        if (!replaced) return;
        Box(tower, new(0, .18f, .02f), new(1.18f, .12f, 1.36f));
        Wall(tower, new(-.36f, .20f, -.73f), new(.36f, .20f, -.73f), .78f);
        Wall(tower, new(-.36f, .20f, -.73f), new(-.72f, .20f, -.33f), .65f);
        Wall(tower, new(.36f, .20f, -.73f), new(.72f, .20f, -.33f), .65f);
        Wall(tower, new(-.72f, .20f, -.33f), new(-.71f, .20f, .48f), .36f);
        Wall(tower, new(.72f, .20f, -.33f), new(.71f, .20f, .48f), .36f);
        Box(tower, new(0, .63f, .66f), new(1.32f, .77f, .27f));
    }

    private void Priest(Transform root)
    {
        if (!ReplaceBox(root, new(-.007f, 1.472f, -.264f))) return;
        Box(root, new(0, 1.01f, .24f), new(2.51f, .12f, 2.57f));
        ExteriorBox(root, new(0, 1.71f, -1.60f), new(2.53f, .12f, 1.74f), Quaternion.Euler(-4, 0, 0));
        Box(root, new(.97f, 1.159f, .88f), new(.49f, .12f, 1.42f));
        Box(root, new(.94f, 1.78f, .30f), new(.50f, 1.20f, .09f));
        Box(root, new(1.221f, 1.79f, .57f), new(.09f, 1.22f, .62f));
    }

    private void Jackson(Transform root)
    {
        var tower = root.Find("TurretData/TurretY");
        if (tower == null || !ReplaceMesh(tower, "turret m36_COLL")) return;
        Box(tower, new(0, .07f, -.19f), new(1.39f, .13f, 1.74f));
        if (!AddArmorSupport(GroundArmorGeometry.Marker(tower,GroundArmorGeometry.Prefix + "M36 turret bustle")))
        {
            Box(tower, new(0, .78f, -1.43f), new(1.25f, .13f, .62f));
            Box(tower, new(0, .57f, -1.77f), new(.96f, .13f, .45f), Quaternion.Euler(-23, 0, 0));
        }
        Box(tower, new(0, .49f, .66f), new(1.22f, .78f, .32f));
        for (int side = -1; side <= 1; side += 2)
        {
            Wall(tower, new(side * .67f, .13f, -.91f), new(side * .81f, .13f, .32f), .70f);
            Wall(tower, new(side * .69f, .13f, -1.33f), new(side * .67f, .13f, -.91f), .70f);
        }
    }

    private void AmericanHalftrack(Transform root, bool antiair)
    {
        var armor = root.Find("aroundArmor");
        if (armor == null) return;
        if (antiair)
        {
            Box(root,new(0,1.005f,-1.14f),new(1.94f,.13f,3.67f));
            if (ReplaceBox(armor, new(.001f, .998f, 1.177f)))
                Box(root, new(0, .92f, .75f), new(1.86f, .12f, .85f));
        }
        else if (ReplaceBox(armor, new(.014f, 1.074f, -.314f)))
        {
            // Behind the windscreen the stock block sits above the actual
            // seats and stops cases before they can reach the open cab.
            Box(root, new(0, 1.005f, -1.14f), new(1.94f, .13f, 3.67f));
            Box(root, new(0, .891f, 1.11f), new(1.92f, .14f, 1.11f));
            ExteriorBox(root, new(0, 1.42f, 1.83f), new(1.83f, .12f, 1.22f), Quaternion.Euler(12, 0, 0));
        }
        for (int side = -1; side <= 1; side += 2)
            Box(root, new(side * .89f, 1.16f, 1.06f), new(.10f, .50f, .89f));
    }

    private void Sdkfz222(Transform root)
    {
        var tower = root.Find("Turret");
        if (tower == null) return;
        if (ReplaceMesh(tower.Find("turret german"), "turret german.001"))
        {
            // Open polygonal turret. The lower frame turns with its walls.
            const float baseY = -.524f;
            Box(tower, new(0, baseY, -.07f), new(1.10f, .14f, 1.46f));
            Wall(tower, new(-.40f, baseY, -.87f), new(.45f, baseY, -.87f), .91f);
            Wall(tower, new(-.40f, baseY, -.87f), new(-.66f, baseY, -.43f), .96f);
            Wall(tower, new(.45f, baseY, -.87f), new(.70f, baseY, -.43f), .96f);
            Wall(tower, new(-.66f, baseY, -.43f), new(-.61f, baseY, .30f), 1.01f);
            Wall(tower, new(.70f, baseY, -.43f), new(.66f, baseY, .30f), 1.01f);
            Box(tower, new(0, -.16f, .57f), new(1.11f, .83f, .13f));
        }
        bool replaced = ReplaceBox(root, new(.042f, 1.534f, -.078f));
        replaced |= ReplaceBox(root, new(.046f, 1.285f, -.251f));
        if (!replaced) return;
        ReplaceBox(root, new(.023f, .820f, -.234f));
        Compartment(root, new(.03f, .60f, -.14f), 1.44f, 1.69f, .95f);
        ExteriorBox(root, new(.03f, 1.53f, -.99f), new(1.60f, .15f, .47f), Quaternion.Euler(-12, 0, 0));
        ExteriorBox(root, new(.03f, 1.47f, 1.21f), new(1.55f, .10f, .74f), Quaternion.Euler(15, 0, 0));
    }

    private void Sdkfz250(Transform root)
    {
        var tower = root.Find("TurretScript/YAxis");
        if (tower != null && ReplaceBox(tower.Find("Turret"), new(-.009f, -.007f, -.074f)))
        {
            Wall(tower, new(-.40f, -.14f, -.73f), new(.40f, -.14f, -.73f), .26f);
            Wall(tower, new(-.63f, -.14f, -.30f), new(-.40f, -.14f, -.73f), .26f);
            Wall(tower, new(.63f, -.14f, -.30f), new(.40f, -.14f, -.73f), .26f);
            Wall(tower, new(-.63f, -.14f, -.30f), new(-.53f, -.14f, .41f), .26f);
            Wall(tower, new(.63f, -.14f, -.30f), new(.53f, -.14f, .41f), .26f);
            Box(tower, new(0, -.075f, .57f), new(1.04f, .13f, .16f));
        }
        var armor = root.Find("aroundArmor");
        bool replaced = ReplaceBox(armor, new(-.019f, 1.440f, -.722f));
        replaced |= ReplaceBox(armor, new(-.015f, .912f, .121f));
        if (!replaced) return;
        Compartment(root, new(0, .47f, -.73f), 1.39f, 2.18f, 1.16f);
        Box(root, new(0, 1.25f, .99f), new(1.47f, .10f, 1.27f), Quaternion.Euler(8, 0, 0));
    }

    private void Lvt2(Transform root)
    {
        var boat = root.Find("AnimatedBoad/LVT2");
        if (boat == null || !ReplaceMesh(boat, "hull_coll_convex_1")) return;
        ReplaceMesh(boat.Find("LVT2_coll2"), "hull_coll_convex_2");
        var deck = boat.parent;
        Compartment(deck, new(0, .077f, -.328f), 2.40f, 2.93f, 1.22f);
        Box(deck, new(0, .60f, -.33f), new(.068f, .04f, 2.975f));
        Deck(deck, 0, 2.68f, .284f, .742f, .418f, .426f);
        Deck(deck, 0, 3.24f, -4.36f, -1.79f, 1.305f, 1.305f);
        Deck(deck, 0, 1.42f, 1.06f, 2.188f, 1.579f, 1.449f);
        Deck(deck, 0, 3.24f, 2.188f, 3.622f, 1.147f, .959f);
        for (int side = -1; side <= 1; side += 2)
        {
            Deck(deck, side * 1.41f, .42f, -1.79f, 1.205f, 1.278f, 1.278f);
            Deck(deck, side * 1.41f, .42f, 1.205f, 2.188f, 1.275f, 1.147f);
            Box(deck, new(side * .957f, 1.357f, 1.624f), new(.56f, .065f, 1.14f),
                Quaternion.Euler(6.5f, 0, side * -27f));
        }
    }

    private void LvtTurret(Transform root)
    {
        var tower = root.Find("MainTurret/Turret_Y");
        if (tower == null || !ReplaceMesh(tower.Find("turret/turret_LOD"), "turret_lod")) return;
        // The visible basket floor is 1.03 m above the hull origin. Two
        // stock hull boxes overlap the opening at 2.25 m and 2.01 m.
        Box(tower, new(0, -.06f, -.05f), new(1.29f, .12f, 1.36f));
        Box(tower, new(0, 1.44f, -.94f), new(1.16f, .09f, .44f));
        Box(tower, new(0, 1.46f, -.71f), new(1.16f, .11f, .07f));
        Box(tower, new(0, 1.44f, .79f), new(1.24f, 1.02f, .28f));
        for (int side = -1; side <= 1; side += 2)
        {
            Wall(tower, new(side * .56f, 0, -.97f), new(side * .67f, 0, -.56f), 1.94f);
            Wall(tower, new(side * .67f, 0, -.56f), new(side * .69f, 0, .53f), 1.92f);
            Wall(tower, new(side * .69f, 0, .53f), new(side * .53f, 0, .81f), 1.88f);
        }
        var armor = root.Find("Armor_Around");
        if (ReplaceBox(armor, new(.006f, 1.385f, .542f)))
            ExteriorBox(root, new(0, 2.23f, 1.06f), new(1.58f, .12f, 1.39f));
        if (ReplaceBox(armor, new(-.013f, 1.265f, -.124f)))
        {
            Box(root, new(0, .36f, -.14f), new(3.11f, .12f, 5.63f));
            ExteriorBox(root, new(0, 1.97f, -2.23f), new(3.08f, .12f, 1.49f));
            Box(root, new(0, 2.10f, -1.33f), new(2.08f, .12f, .29f));
            for (int side = -1; side <= 1; side += 2)
                Box(root, new(side * 1.16f, 2.08f, -.02f), new(.77f, .12f, 2.91f),
                    Quaternion.Euler(0, 0, side * -15f));
        }
    }

    private void Lvt4(Transform root)
    {
        var boat = root.Find("AnimatedBoad");
        var hull = boat?.Find("LVT4");
        if (hull?.Find("Hull") == null) return;
        // All five stock hull boxes include broad invisible interior walls.
        // Ignore them only for debris; the hinged rear ramp stays physical.
        var contacts=DebrisContactExclusions.Shapes<BoxCollider>(hull).ToArray();
        if(contacts.Length!=5)return;
        Replaced.AddRange(contacts);
        Deck(boat!, -.014f, 2.38f, -3.107f, -2.089f, .118f, .069f,interior:true);
        Deck(boat!, -.014f, 2.38f, -2.089f, .246f, .069f, .058f,interior:true);
        Deck(boat!, 0, 2.68f, -.610f, -.153f, .418f, .426f);
        Deck(boat!, -.014f, 2.38f, .246f, 1.415f, 1.611f, 1.611f);
        Box(boat!, new(-.014f, .835f, .246f), new(2.38f, 1.55f, .07f));
        Deck(boat!, -.014f, 3.24f, 1.415f, 2.509f, 1.608f, 1.466f);
        Deck(boat!, -.014f, 3.24f, 2.509f, 3.914f, 1.173f, .992f);
        Box(boat!, new(-.014f, 1.30f, 2.51f), new(3.24f, .33f, .055f));
        for (int side = -1; side <= 1; side += 2)
        {
            Box(boat!, new(side * 1.19f - .014f, .71f, -.67f), new(.07f, 1.28f, 1.83f));
            Box(boat!, new(side * 1.19f - .014f, .83f, -2.37f), new(.07f, 1.48f, 1.57f));
            Deck(boat!, side * 1.41f - .014f, .46f, -1.621f, 1.415f, 1.35f, 1.35f);
            Deck(boat!, side * 1.41f - .014f, .46f, -3.50f, -1.621f, 1.60f, 1.60f);
        }
    }

    private void LvtRearGuns(Transform root)
    {
        if (!ReplaceBox(root.Find("Armor_Around"), new(-.013f, 1.265f, -.124f))) return;
        Box(root, new(0, .41f, -.86f), new(3.05f, .12f, 2.05f));
        ExteriorBox(root, new(0, 1.97f, -2.36f), new(3.18f, .12f, 1.51f));
        Box(root, new(0, 1.97f, -.27f), new(.74f, .12f, 2.68f));
        for (int side = -1; side <= 1; side += 2)
            Box(root, new(side * 1.32f, 1.97f, -.58f), new(.50f, .12f, 2.10f));
    }
}
