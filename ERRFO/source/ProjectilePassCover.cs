using UnityEngine;

namespace ERRFO;

internal static class ProjectilePassCover
{
    private static readonly Dictionary<int, PassTarget> scenery = new();
    private static readonly HashSet<string> fences = new(StringComparer.OrdinalIgnoreCase)
    {
        "Wood Fence City Long 01", "Cattle Fence 01", "Cattle Fence 02", "Cattle Fence 02B", "Cattle Fence 02C",
        "Fences", "Fences_PlanksFloor1", "Fences_PlanksOld1", "Fences_PlanksOld2", "Fences_PlanksOld3",
        "Fences_PlanksPainted1", "fence_plank_tall", "fence_bamboo_1", "Wicker_Fence_1", "Wicker_Fence_2",
        "Thatch_Fence_1", "Thatch_Fence_2", "Thatch_Fence_3", "BeachFence01"
    };
    private static readonly HashSet<string> wireWithWoodPosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "CattleWireFence_a1", "CattleWireFence_a2", "CattleWireFence_a3", "CattleWireFence_a4",
        "CattleWireFence_b1", "CattleWireFence_b2", "CattleWireFence_b3", "CattleWireFence_b4"
    };
    private static readonly HashSet<string> roadblocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "RoadBlocker2_LOD", "RoadBlocker4_LOD", "RoadBlocker7_LOD", "RoadBlocker8_LOD"
    };
    private static readonly HashSet<string> trees = new(StringComparer.OrdinalIgnoreCase)
    {
        "AcaciaTree01", "AcaciaTree02", "AppleTree01", "AppleTree02", "AshTree01",
        "BeechTree01", "BeechTree02", "BeechTree03", "BeechTree04", "BeechTree05",
        "BirchTree01", "BirchTree02", "BirchTree03", "BirchTree04", "BirchTree05",
        "BrokenTreeStump01", "BrokenTreeStump02", "BrokenTreeStump03", "BrokenTreeStump04",
        "BrokenTreeStump05", "BrokenTreeStump06", "BrokenTreeStump06_b", "BrokenTreeStump07",
        "BrokenTreeStump07_b", "BrokenTreeStump08", "BrokenTreeStump08_b", "BrokenTreeStump09", "BrokenTreeStump09_b",
        "coconut_palm2", "coconut_palm3", "coconut_palm4", "coconut_palm4b1", "coconut_palm4b2", "coconut_palm4b3",
        "coconut_palm4f1", "coconut_palm4f1b1", "coconut_palm4f2",
        "Cypress02", "DatePalm01", "Eukalyptos01", "FirTree01", "Maple_Dead", "Oaktree01", "Oaktree02", "OliveTree",
        "Palm Tree 2", "Palm Tree Burn", "Palm_Desktop", "Palm_Desktop_2", "PhoenixPalm01",
        "Pine-Nord 1", "Pine-Nord 2", "Pine-Nord 3", "PinePonderosa01", "PineSugar01", "PineSugar02",
        "Plant_Bamboo_2", "Plant_Hickory_1", "Plant_Hickory_2", "Plant_Hornbeam_2", "Plant_Maple_1", "Plant_Maple_2",
        "prefab_Baked_03_Poplar", "prefab_Baked_03_Poplar Fall", "prefab_Baked_03_Poplar Winter",
        "prefab_cypress", "SorbusTree01", "StonePine01", "StonePine02",
        "Tree 1", "Tree Broadleaf XL2", "Tree lp 2", "WeepingWillow"
    };

    internal static PassTarget Identify(Collider collider)
    {
        int id = collider.GetInstanceID();
        if (scenery.TryGetValue(id, out var target)) return target;
        var body = collider.GetComponentInParent<BodyPart>();
        if (body != null) return body.unit?.TryCast<Soldier>() is { } soldier ? new(soldier.Pointer, 1) : default;

        target = IdentifyScenery(collider);
        if (scenery.Count >= 16384) scenery.Clear();
        scenery.Add(id, target);
        return target;
    }

    private static PassTarget IdentifyScenery(Collider collider)
    {
        // A named tree can also own a separate canopy/ground sphere. The
        // actual trunks in the asset inventory use capsules or trunk meshes.
        if (collider.gameObject.layer != 0) return default;
        for (Transform? root = collider.transform; root != null; root = root.parent)
        {
            string name = ArmorThicknessPolicy.Normalize(root.name);
            if (fences.Contains(name)) return new(root.Pointer, 2);
            if (wireWithWoodPosts.Contains(name))
            {
                var impact = collider.GetComponent<BuildingImpact>();
                return impact?.impactType == ImpactType.wood ? new(root.Pointer, 2) : default;
            }
            if (roadblocks.Contains(name)) return new(root.Pointer, 3);
            if (IsTree(name))
                return collider.TryCast<CapsuleCollider>() != null || collider.TryCast<MeshCollider>() != null
                    ? new(root.Pointer, 3) : default;
            if (SandbagPolicy.IsSandbag(name) || name is "Sandbags2" or "sandbags_stock_1")
                return new(root.Pointer, 4);
        }
        return default;
    }

    private static bool IsTree(string name)
    {
        if (trees.Contains(name)) return true;
        if (name is "prefab_Baked_03_Poplar_DST Fall" or "prefab_Baked_03_Poplar_DST Winter") return true;
        foreach (var suffix in treeDamageSuffixes)
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && trees.Contains(name[..^suffix.Length]))
                return true;
        return false;
    }

    private static readonly string[] treeDamageSuffixes = { "_DST", " DST", "_DESTROYED", " DESTROYED", "DESTROYED" };
    internal static void Clear() => scenery.Clear();
}
