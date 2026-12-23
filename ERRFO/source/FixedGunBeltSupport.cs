using UnityEngine;

namespace ERRFO;

// Visual contact only. The original tripod colliders still serve the weapon
// and cases. These surfaces follow the fixed base and moving cradle separately.
internal sealed class FixedGunBeltSupport
{
    private static readonly string[] Names = { "lafette_stand", "lafette_high", "lafette_low", "lafette_bunker" };
    private static Surface[]? library;
    private readonly Transform cradle,tripod;
    private readonly Surface cradleSurface,tripodSurface;
    private Matrix4x4 cradleInverse,tripodInverse;

    private FixedGunBeltSupport(Transform cradle, Transform tripod, Surface cradleSurface, Surface tripodSurface)
    {
        this.cradle = cradle;
        this.tripod = tripod;
        this.cradleSurface = cradleSurface;
        this.tripodSurface = tripodSurface;
    }

    internal static FixedGunBeltSupport? Find(TurretGun gun)
    {
        if (!gun.name.StartsWith("MG34 Stationary", StringComparison.OrdinalIgnoreCase)
            && !gun.name.StartsWith("MG42 Stationary", StringComparison.OrdinalIgnoreCase)) return null;
        var tripod = gun.transform.Find("lafette_high");
        var cradle = gun.transform.Find("yAxis/xAxis/lafette_stand");
        var cradleMesh = cradle?.GetComponent<MeshFilter>()?.sharedMesh;
        var tripodMesh = tripod?.GetComponent<MeshFilter>()?.sharedMesh;
        if (cradle == null || tripod == null || cradleMesh == null || tripodMesh == null || cradleMesh.name != Names[0])
            return null;
        int variant = Array.IndexOf(Names, tripodMesh.name);
        if (variant < 1) return null;
        var surfaces = library ??= ReadSurfaces();
        if (cradleMesh.vertexCount != surfaces[0].VertexCount || tripodMesh.vertexCount != surfaces[variant].VertexCount)
            return null;
        return new FixedGunBeltSupport(cradle, tripod, surfaces[0], surfaces[variant]);
    }

    internal bool Prepare()
    {
        if (cradle == null || tripod == null) return false;
        cradleInverse = cradle.worldToLocalMatrix;
        tripodInverse = tripod.worldToLocalMatrix;
        return true;
    }

    internal float Below(Vector3 origin, float distance)
    {
        float t = cradleSurface.Raycast(cradleInverse.MultiplyPoint3x4(origin),
            cradleInverse.MultiplyVector(Vector3.down), distance);
        float t2 = tripodSurface.Raycast(tripodInverse.MultiplyPoint3x4(origin),
            tripodInverse.MultiplyVector(Vector3.down), Mathf.Min(distance, t));
        float nearest = Mathf.Min(t, t2);
        return float.IsPositiveInfinity(nearest) ? float.NegativeInfinity : origin.y - nearest;
    }

    internal static void Warm(){library??=ReadSurfaces();}

    private static Surface[] ReadSurfaces()
    {
        using var reader = RoofMeshCache.Open("ERRFO.FixedGunBeltSurfaces");
        var surfaces = new Surface[Names.Length];
        Vector3 ReadVector() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (int i = 0; i < surfaces.Length; i++)
        {
            int vertices = reader.ReadInt32();
            var nodes = new Node[reader.ReadInt32()];
            for (int j = 0; j < nodes.Length; j++)
            {
                var lo = ReadVector();
                var hi = ReadVector();
                int left = reader.ReadInt32(),right = reader.ReadInt32();
                Triangle[]? triangles = null;
                if (left < 0)
                {
                    triangles = new Triangle[right];
                    for (int k = 0; k < triangles.Length; k++)
                    {
                        var point = ReadVector();
                        triangles[k] = new(point, ReadVector() - point, ReadVector() - point);
                    }
                }
                nodes[j] = new(lo, hi, left, right, triangles);
            }
            surfaces[i] = new(vertices, nodes);
        }
        return surfaces;
    }

    private readonly record struct Triangle(Vector3 Point, Vector3 EdgeA, Vector3 EdgeB);
    private readonly record struct Node(Vector3 Min, Vector3 Max, int Left, int Right, Triangle[]? Triangles);

    private sealed class Surface
    {
        internal readonly int VertexCount;
        private readonly Node[] nodes;
        internal Surface(int vertexCount, Node[] nodes) { VertexCount = vertexCount; this.nodes = nodes; }

        internal float Raycast(Vector3 origin, Vector3 direction, float limit)
        {
            float nearest = float.PositiveInfinity;
            Visit(0);
            return nearest;

            void Visit(int id)
            {
                var node = nodes[id];
                float enter = 0,exit = Mathf.Min(limit, nearest);
                for (int axis = 0; axis < 3; axis++)
                {
                    float value = origin[axis],delta = direction[axis];
                    float lo = node.Min[axis] - .0001f,hi = node.Max[axis] + .0001f;
                    if (Mathf.Abs(delta) < 1e-7f)
                    {
                        if (value < lo || value > hi) return;
                        continue;
                    }
                    float a = (lo - value) / delta,b = (hi - value) / delta;
                    enter = Mathf.Max(enter, Mathf.Min(a, b));
                    exit = Mathf.Min(exit, Mathf.Max(a, b));
                    if (exit < enter) return;
                }
                if (node.Triangles == null)
                {
                    Visit(node.Left);
                    Visit(node.Right);
                    return;
                }
                foreach (var triangle in node.Triangles)
                {
                    var cross = Vector3.Cross(direction, triangle.EdgeB);
                    float determinant = Vector3.Dot(triangle.EdgeA, cross);
                    // Contact only the outside/top of the original steel mesh.
                    if (determinant <= 1e-8f) continue;
                    var from = origin - triangle.Point;
                    float u = Vector3.Dot(from, cross);
                    if (u < 0 || u > determinant) continue;
                    var q = Vector3.Cross(from, triangle.EdgeA);
                    float v = Vector3.Dot(direction, q);
                    if (v < 0 || u + v > determinant) continue;
                    float distance = Vector3.Dot(triangle.EdgeB, q) / determinant;
                    if (distance >= 0 && distance <= limit && distance < nearest) nearest = distance;
                }
            }
        }
    }
}
