using UnityEngine;

namespace ERRFO;

internal enum MachineGunLinkKind { Browning30, Browning50, German }

internal static class MachineGunLinkMeshes
{
    internal const int SegmentLinks = 50;
    internal const int ReceiverLinks = 5;
    internal const float GermanPitch = .014f;
    private static readonly Mesh?[] loose = new Mesh[2];
    private static Mesh? germanStrip;

    internal static Mesh Loose(MachineGunLinkKind kind)
    {
        ref var mesh = ref loose[(int)kind];
        if (mesh == null) mesh = Build(kind, 1);
        return mesh;
    }

    internal static Mesh Strip()
        => germanStrip != null ? germanStrip : germanStrip = Build(MachineGunLinkKind.German, SegmentLinks + ReceiverLinks);

    private static Mesh Build(MachineGunLinkKind kind, int count)
    {
        var points = new List<Vector3>();
        var indices = new List<int>();
        // X follows the feed. Z points towards the bullet. The bridge and the
        // curls overlap through the steel, forming one stamped link silhouette.
        if (kind == MachineGunLinkKind.German)
        {
            Sleeve(0, 0, .0061f, .0008f, .012f, .83f);
            Sleeve(0, .022f, .0041f, .0007f, .007f, .82f);
            Bridge(new(-.0027f, .0038f, -.005f), new(.0027f, .0053f, .0255f));
            Sleeve(GermanPitch * .5f, -.003f, .0023f, .00065f, .007f, .4f);
            Sleeve(GermanPitch * .5f, .017f, .0023f, .00065f, .006f, .4f);
            Bridge(new(.0035f, .0008f, -.005f), new(.0073f, .003f, .020f));
        }
        else
        {
            bool heavy = kind == MachineGunLinkKind.Browning50;
            float radius = heavy ? .0103f : .0062f;
            float pitch = heavy ? .022f : .014f;
            float steel = heavy ? .00125f : .0008f;
            float width = heavy ? .011f : .006f;
            float offset = heavy ? .014f : .008f;
            float center = pitch * .5f;
            Sleeve(-center, -offset, radius, steel, width, .37f);
            Sleeve(-center, offset, radius, steel, width, .37f);
            Sleeve(center, 0, radius, steel, width * 1.45f, .37f);
            float half = pitch * .5f + radius * .38f;
            Bridge(new(-half, radius - steel * 2, -offset - width * .48f),
                new(half, radius - steel * .42f, offset + width * .48f));
        }

        var vertices = new Vector3[points.Count * count];
        var triangles = new int[indices.Count * count];
        var weights = count == 1 ? null : new BoneWeight[vertices.Length];
        var bind = count == 1 ? null : new Matrix4x4[count];
        for (int copy = 0; copy < count; copy++)
        {
            int start = copy * points.Count;
            points.CopyTo(vertices, start);
            for (int i = 0; i < indices.Count; i++) triangles[copy * indices.Count + i] = indices[i] + start;
            if (weights == null) continue;
            for (int i = 0; i < points.Count; i++) weights[start + i] = new BoneWeight { boneIndex0 = copy, weight0 = 1 };
            bind![copy] = Matrix4x4.identity;
        }
        var mesh = new Mesh { name = "ERRFO empty " + kind + " link", vertices = vertices, triangles = triangles };
        if (weights != null)
        {
            mesh.bindposes = bind;
            mesh.boneWeights = weights;
        }
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        RoofMeshCache.Keep(mesh);
        return mesh;

        void Bridge(Vector3 lo, Vector3 hi)
        {
            int i = points.Count;
            points.Add(new(lo.x, lo.y, lo.z)); points.Add(new(hi.x, lo.y, lo.z));
            points.Add(new(hi.x, hi.y, lo.z)); points.Add(new(lo.x, hi.y, lo.z));
            points.Add(new(lo.x, lo.y, hi.z)); points.Add(new(hi.x, lo.y, hi.z));
            points.Add(new(hi.x, hi.y, hi.z)); points.Add(new(lo.x, hi.y, hi.z));
            Quad(i + 3, i + 2, i + 1, i);
            Quad(i + 4, i + 5, i + 6, i + 7);
            Quad(i, i + 1, i + 5, i + 4);
            Quad(i + 3, i + 7, i + 6, i + 2);
            Quad(i, i + 4, i + 7, i + 3);
            Quad(i + 1, i + 2, i + 6, i + 5);
        }

        void Sleeve(float x, float z, float radius, float thickness, float width, float gap)
        {
            const int sides = 10;
            int first = points.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = -Mathf.PI * .5f + gap + ((2 * Mathf.PI - 2 * gap) * i / sides);
                float c = Mathf.Cos(angle),s = Mathf.Sin(angle);
                points.Add(new(x + c * radius, s * radius, z - width * .5f));
                points.Add(new(x + c * radius, s * radius, z + width * .5f));
                points.Add(new(x + c * (radius - thickness), s * (radius - thickness), z - width * .5f));
                points.Add(new(x + c * (radius - thickness), s * (radius - thickness), z + width * .5f));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = first + 4 * i,b = a + 4;
                Quad(a, b, b + 1, a + 1);
                Quad(a + 2, a + 3, b + 3, b + 2);
                Quad(a, a + 2, b + 2, b);
                Quad(a + 1, b + 1, b + 3, a + 3);
            }
            Quad(first, first + 1, first + 3, first + 2);
            int last = first + sides * 4;
            Quad(last, last + 2, last + 3, last + 1);
        }

        void Quad(int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }
    }
}
