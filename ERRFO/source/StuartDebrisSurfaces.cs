using UnityEngine;

namespace ERRFO;

internal sealed partial class VehicleDebrisSurfaces
{
    private void StuartRearDebris(Transform root)
    {
        // The decks below the fittings also became query-only after splitting.
        foreach (var marker in root.GetComponentsInChildren<Transform>(true))
            if (marker.name.StartsWith(GroundArmorGeometry.Prefix + "Hull roof", StringComparison.Ordinal))
                AddArmorSupport(marker);
        foreach (var plate in StuartRearStowage.DebrisPlates(root))
            AddArmorSupport(plate);

        if(FittedDetails(root))
        {
            if(StuartRearStowage.Layout(root)==StuartRearStowage.Hull.CastM3)
            {
                StowageRoll(root,"stowage v3",new(-.005f,1.625f,-2.115f),new(.94f,.24f,.58f));
                StowageRoll(root,"stowage v3",new(0,1.25f,-2.565f),new(.93f,.31f,.218f));
            }
            return;
        }

        switch (StuartRearStowage.Layout(root))
        {
            case StuartRearStowage.Hull.EarlyM3:
                AddArmorSupport(root.Find(GroundArmorGeometry.HollowPrefix + "Stuart centre rear tool chest"));
                AddArmorSupport(root.Find("british stowage/" + GroundArmorGeometry.HollowPrefix +
                    "Stuart centre rear chest"));
                // Raised deck fittings and the two outboard stowage boxes.
                OptionalBox(root, new(0, 1.61f, -1.536f), new(1.20f, .16f, .27f));
                OptionalBox(root, new(.380f, 1.645f, -1.172f), new(.22f, .143f, .35f));
                foreach (int side in new[] { -1, 1 })
                {
                    OptionalBox(root, new(side * .608f, 1.618f, -.884f), new(.22f, .072f, .293f));
                    OptionalBox(root, new(side * .959f, 1.518f, -1.257f), new(.22f, .38f, .22f));
                }
                StowageRoll(root, "stowage v2", new(-.15f, 1.722f, -1.313f), new(.93f, .34f, .56f));
                break;
            case StuartRearStowage.Hull.CastM3:
                // Centre grilles and the paired fuel caps outside them.
                OptionalBox(root, new(0, 1.614f, -1.337f), new(.86f, .085f, .45f));
                OptionalBox(root, new(0, 1.632f, -1.679f), new(.136f, .12f, .032f));
                foreach (int side in new[] { -1, 1 })
                {
                    OptionalBox(root, new(side * .659f, 1.618f, -.957f), new(.50f, .072f, .29f));
                    OptionalBox(root, new(side * .795f, 1.55f, -1.905f), new(.034f, .15f, .147f));
                }
                StowageRoll(root, "stowage v3", new(-.005f, 1.625f, -2.115f), new(.94f, .24f, .58f));
                StowageRoll(root, "stowage v3", new(0, 1.25f, -2.565f), new(.93f, .31f, .218f));
                break;
            case StuartRearStowage.Hull.M5:
                OptionalBox(root, new(0, 1.731f, -.980f), new(1.40f, .086f, .020f));
                foreach (int side in new[] { -1, 1 })
                {
                    OptionalBox(root, new(side * .921f, 1.728f, -1.566f), new(.30f, .074f, .229f));
                    OptionalBox(root, new(side * .828f, 1.733f, -1.227f), new(.14f, .089f, .18f));
                    OptionalBox(root, new(side * .354f, 1.715f, -1.403f), new(.20f, .033f, .16f));
                    OptionalBox(root, new(side * .912f, 1.652f, -1.905f), new(.035f, .16f, .147f));
                }
                StowageRoll(root, "stowage v2", new(-.005f, 1.788f, -1.266f), new(.94f, .24f, .58f));
                break;
        }
    }

    private void StowageRoll(Transform root, string path, Vector3 center, Vector3 size)
    {
        var visual = root.Find(path);
        if (visual?.GetComponent<MeshFilter>()?.sharedMesh == null) return;
        var box = AddBox(root, center, size, Quaternion.identity);
        // Inherit the stock detail/camo switch even if it fires after the
        // first shot or the model belongs to a freshly loaded camouflage.
        VehicleMotionFrames.ReparentSupport(box,visual);
        Supports.Add(box);optionalObjects.Add(box.Pointer);
    }
}
