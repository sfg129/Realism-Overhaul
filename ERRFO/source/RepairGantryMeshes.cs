using UnityEngine;

namespace ERRFO;

internal static class RepairGantryMeshes
{
    private sealed record Fragment(string Name, int Vertices, int IndexCount, string Hash, (int Start, int Length)[] Triangles);
    // These faces occupy the same detached, millimetre-scale island in all
    // three LODs. The supports, chain and other hardware remain intact.
    private static readonly Fragment[] fragments =
    {
        new("Gantry_Crane", 4947, 10884, "2C2FBEBBBA4BB0E5A6949AE384D57AC16A94237BC72DEE58EBB54D289F2CE614",
            new[] { (768, 3), (5331, 246), (8223, 117) }),
        new("Gantry_Crane_lod1", 2053, 4908, "6447DF01DF8AEF3B2625AA888EDF2F550EB502F70EA6B79033D5E8FDFC3779AD",
            new[] { (336, 3), (2775, 246), (3567, 117) }),
        new("Gantry_Crane_lod2", 379, 549, "EFF4B9BD8CB3977EE6B65EC37CFAAC12B0714AFC0802E661328FC599C809B286",
            new[] { (84, 3) })
    };
    private static bool checkedStockGantry;

    internal static void Apply(RepairStation station)
    {
        if (checkedStockGantry) return;
        Transform? gantry;
        try { gantry = station.transform.Find("Gantry_Crane"); }
        catch (Exception e)
        {
            checkedStockGantry = true;
            Compatibility.Error("Repair gantry mesh", "station lookup", e);
            return;
        }
        if (gantry == null) return;
        checkedStockGantry = true;
        foreach (var fragment in fragments)
        {
            try
            {
                var mesh = gantry.Find(fragment.Name)?.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || mesh.name != fragment.Name || mesh.vertexCount != fragment.Vertices) continue;
                NativeMeshTriangles.Suppress(mesh, fragment.IndexCount, fragment.Hash, fragment.Triangles);
            }
            catch (Exception e) { Compatibility.Error("Repair gantry mesh", fragment.Name, e); }
        }
    }

    internal static void Reset() => checkedStockGantry = false;
}
