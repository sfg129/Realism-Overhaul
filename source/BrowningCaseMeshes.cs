using System.Security.Cryptography;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace ERRFO;

[HarmonyPatch(typeof(TurretAmmoBeltAnimation), nameof(TurretAmmoBeltAnimation.OnFire))]
internal static class BrowningCaseMeshes
{
    private sealed record Layout(int VertexCount, int IndexCount, string Hash, (int Start, int Length)[] Cases);
    // The ranges come from the casing vertices in the native SlidingBelt frame.
    // Match the entire index buffer before touching any range.
    private static readonly Dictionary<string, Layout> layouts = new(StringComparer.Ordinal)
    {
        ["M2_Browning_Body"] = new(5416, 14076, "33F2F2422B192838F80D87D1F4DED93C28DE44CBF844C9CB5AF7B529FCA38673", new[] { (10644, 54) }),
        ["m2hb m15a1"] = new(4489, 9588, "AEBC1EC70BFF7165BBC4FA34D8276264DF3EB9DAF8287C49FA11647472E9D97A", new[] { (4491, 36), (8316, 54), (8820, 18) }),
        ["m2hb top"] = new(5925, 12480, "8E4B49037BE16C799FED9A99ABA8E2B217B09939A43320D0134B9675806AC92D", new[] { (5919, 36), (11076, 54), (11598, 18) }),
        ["m1921"] = new(6211, 13272, "1F00E6794296AA37EDA181E8BECB27DFB5BE277B25A29A00C595127CAFD1E42E", new[] { (8058, 36), (12816, 54), (12942, 18) })
    };
    private static readonly Dictionary<IntPtr, Mesh> checkedMeshes = new();

    private static void Prefix(TurretAmmoBeltAnimation __instance)
    {
        var belts = __instance.ammo_belts;
        if (belts == null) return;
        foreach (var renderer in belts)
        {
            var mesh = renderer?.sharedMesh;
            if (mesh == null) continue;
            try
            {
                if (checkedMeshes.TryGetValue(mesh.Pointer, out var seen) && seen != null) continue;
                if (!layouts.TryGetValue(mesh.name, out var layout)) continue;
                checkedMeshes[mesh.Pointer] = mesh;
                if (mesh.vertexCount != layout.VertexCount || mesh.indexFormat != IndexFormat.UInt16
                    || mesh.blendShapeCount != 2 || mesh.GetBlendShapeName(0) != "SlidingBelt"
                    || mesh.GetBlendShapeName(1) != "BeltEmpty")
                    throw new InvalidDataException("The stock Browning mesh layout changed.");
                NativeMeshTriangles.Suppress(mesh, layout.IndexCount, layout.Hash, layout.Cases);
            }
            catch (Exception e) { Compatibility.Error("Browning case animation", mesh.name, e); }
        }
    }

    internal static void Restore() => checkedMeshes.Clear();
}

internal static class NativeMeshTriangles
{
    private sealed record Edit(Mesh Mesh, Il2CppStructArray<ushort> Original);
    private static readonly List<Edit> edits = new();

    internal static void Suppress(Mesh mesh, int indexCount, string hash, (int Start, int Length)[] triangles)
    {
        var buffer = mesh.GetIndexBuffer();
        if (buffer == null) throw new InvalidDataException("The stock mesh index buffer is unavailable.");
        try
        {
            if (!buffer.IsValid() || buffer.count != indexCount || buffer.stride != sizeof(ushort))
                throw new InvalidDataException("The stock mesh index buffer changed.");
            var native = new Il2CppStructArray<ushort>(indexCount);
            // The generated GetData(Array)/SetData(Array) wrappers require
            // Il2CppSystem.Object.GetType, which is missing in this build.
            var values = native.Cast<Il2CppSystem.Array>();
            buffer.InternalGetData(values, 0, 0, native.Length, sizeof(ushort));
            var original = native.ToArray();
            var bytes = new byte[original.Length * sizeof(ushort)];
            Buffer.BlockCopy(original, 0, bytes, 0, bytes.Length);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != hash)
                throw new InvalidDataException("The stock mesh index buffer hash changed.");

            // Degenerate just these triangles in place. Keep the native
            // submesh layout, vertex buffers, and any skinning.
            foreach (var (start, length) in triangles)
                for (int i = start; i < start + length; i += 3)
                    native[i + 1] = native[i + 2] = original[i];
            var saved = new Il2CppStructArray<ushort>(original);
            try
            {
                buffer.InternalSetData(values, 0, 0, native.Length, sizeof(ushort));
            }
            catch
            {
                buffer.InternalSetData(saved.Cast<Il2CppSystem.Array>(), 0, 0, saved.Length, sizeof(ushort));
                throw;
            }
            edits.Add(new(mesh, saved));
            RoofMeshCache.Keep(mesh);
        }
        finally { buffer.Dispose(); }
    }

    internal static void Restore()
    {
        foreach (var edit in edits)
        {
            if (edit.Mesh == null) continue;
            try
            {
                var buffer = edit.Mesh.GetIndexBuffer();
                if (buffer == null) continue;
                try
                {
                    if (buffer.IsValid() && buffer.count == edit.Original.Length && buffer.stride == sizeof(ushort))
                        buffer.InternalSetData(edit.Original.Cast<Il2CppSystem.Array>(), 0, 0, edit.Original.Length, sizeof(ushort));
                }
                finally { buffer.Dispose(); }
            }
            catch (Exception e) { Compatibility.Error("Native mesh triangle restore", edit.Mesh.name, e); }
        }
        edits.Clear();
        BrowningCaseMeshes.Restore();
        RepairGantryMeshes.Reset();
    }
}
