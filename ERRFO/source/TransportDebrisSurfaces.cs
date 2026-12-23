using UnityEngine;

namespace ERRFO;

internal sealed partial class VehicleDebrisSurfaces
{
    private void Cckw(Transform root)
    {
        var armor = root.Find("aroundArmor");
        if (root.Find("CCKW/main") == null ||
            !ReplaceBox(armor, new(-.012f, 1.161f, -1.454f))) return;
        ReplaceBox(armor, new(-.006f, 1.204f, 1.063f));
        ReplaceBox(armor, new(.011f, 1.154f, 2.241f));

        Compartment(root, new(0, 1.06f, -1.46f), 2.20f, 3.78f, .43f);
        Deck(root, 0, 1.68f, .43f, 1.55f, .95f, .95f);
        Deck(root, 0, 1.35f, 1.52f, 1.69f, 1.69f, 1.70f);
        Deck(root, 0, 1.33f, 1.69f, 2.75f, 1.71f, 1.55f);
        for (int side = -1; side <= 1; side += 2)
        {
            Box(root, new(side * .91f, 1.365f, -1.46f), new(.38f, .14f, 3.63f));
            Box(root, new(side * .42f, 1.226f, .848f), new(.43f, .085f, .44f));
            Box(root, new(side * .42f, 1.29f, .569f), new(.43f, .60f, .12f));
            Deck(root, side * .825f, .25f, 1.72f, 2.70f, 1.18f, 1.21f);
        }

        // Cab roof around the gun ring. Leave the ring aperture open.
        if (root.Find("CCKW/mg hole") != null)
        {
            Deck(root, -.59f, .43f, .45f, .88f, 2.45f, 2.43f, .055f);
            Deck(root, .865f, .21f, .45f, .94f, 2.45f, 2.43f, .055f);
            Box(root, new(.218f, 2.429f, .397f), new(1.90f, .065f, .065f));
        }

        // The open model keeps this object disabled. Collisions are mounted
        // on the actual rack so visibility follows the native model switch.
        var cage = root.Find("CCKW/cage");
        if (cage == null || !cage.gameObject.activeSelf) return;
        foreach (float z in new[] { -.428f, -1.516f, -2.588f })
            DebrisOnModel(root, cage, new(0, 3.155f, z), new(1.25f, .05f, .066f));
    }

    private void Dukw(Transform root)
    {
        var armor = root.Find("aroundArmor");
        if (root.Find("DUKW/DUKW_US_HULL") == null ||
            !ReplaceBox(armor, new(.011f, 1.505f, -2.037f))) return;
        ReplaceBox(armor, new(-.034f, 1.466f, 1.142f));
        ReplaceBox(armor, new(.018f, 1.489f, 2.919f));

        Deck(root, 0, 2.28f, -3.56f, 1.53f, 1.12f, 1.12f,interior:true);
        Deck(root, 0, 2.24f, -4.68f, -3.55f, 1.74f, 1.74f);
        Deck(root, 0, 1.86f, 1.53f, 1.75f, 2.19f, 1.95f);
        Deck(root, 0, 1.45f, 1.75f, 4.19f, 1.95f, 1.65f);
        for (int side = -1; side <= 1; side += 2)
        {
            Box(root, new(side * 1.17f, 1.396f, -1.19f), new(.12f, .576f, 4.75f));
            Box(root, new(side * .49f, 1.52f, .91f), new(.41f, .082f, .33f));
            Box(root, new(side * .49f, 1.736f, 1.277f), new(.41f, .65f, .11f));
        }
        // Gun pedestal and the horizontal plate behind it.
        Box(root, new(.384f, 2.74f, .624f), new(.34f, .50f, .22f));
        Box(root, new(0, 2.59f, .30f), new(1.02f, .07f, .18f));
    }

    private void Willys(Transform root)
    {
        var armor = root.Find("aroundArmor");
        if (root.Find("willys_jeep_setup/willys_jeep") == null ||
            !ReplaceBox(armor, new(-.003f, .743f, -1f))) return;
        ReplaceBox(armor, new(-.006f, .533f, -.050f));
        ReplaceBox(armor, new(-.003f, .724f, .882f));

        Deck(root, 0, 1.42f, -1.57f, -.46f, .700f, .662f,interior:true);
        Deck(root, 0, 1.36f, -.49f, .45f, .597f, .597f,interior:true);
        Deck(root, 0, 1.23f, .43f, 1.53f, 1.141f, 1.136f);
        Box(root, new(0, 1.090f, .317f), new(1.36f, .258f, .074f));
        Box(root, new(0, 1.438f, .139f), new(1.36f, .47f, .040f));
        Box(root, new(0, .839f, -1.26f), new(.94f, .08f, .31f));
        Box(root, new(0, .951f, -1.51f), new(1.36f, .352f, .08f));
        for (int side = -1; side <= 1; side += 2)
        {
            Box(root, new(side * .611f, .857f, -1.066f), new(.28f, .32f, 1.02f));
            Box(root, new(side * .425f, .819f, -.235f), new(.39f, .085f, .29f));
            Box(root, new(side * .425f, .759f, -.497f), new(.39f, .35f, .09f));
            Deck(root, side * .663f, .265f, .49f, 1.54f, .963f, .965f);
        }
    }

    private void DebrisOnModel(Transform root, Transform model, Vector3 center, Vector3 size)
    {
        var box = AddBox(root, center, size, Quaternion.identity);
        VehicleMotionFrames.ReparentSupport(box,model);
        Supports.Add(box);optionalObjects.Add(box.Pointer);
    }
}
