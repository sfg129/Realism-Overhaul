#nullable disable warnings
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace ERRFO;

internal static class RoofMeshCache
{
	internal const MeshColliderCookingOptions Cooking = (MeshColliderCookingOptions)30;

	private static readonly Dictionary<IntPtr, (UnityEngine.Object Asset, HideFlags Flags)> held = new Dictionary<IntPtr, (UnityEngine.Object, HideFlags)>();

	private static readonly Dictionary<IntPtr, Mesh> baked = new Dictionary<IntPtr, Mesh>();

	private static readonly Dictionary<IntPtr, Mesh> triangles = new Dictionary<IntPtr, Mesh>();

	internal static bool IsTriangleMesh(Mesh? mesh)
	{
		if (mesh != null && triangles.TryGetValue(mesh.Pointer, out Mesh value))
		{
			return value != null;
		}
		return false;
	}

	internal static void TriangleMesh(Mesh mesh)
	{
		triangles[mesh.Pointer] = mesh;
		Bake(mesh);
	}

	internal static BinaryReader Open(string resource)
	{
		using Stream stream = typeof(Plugin).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidDataException("Missing roof geometry: " + resource);
		using GZipStream gZipStream = new GZipStream(stream, CompressionMode.Decompress);
		MemoryStream memoryStream = new MemoryStream();
		try
		{
			gZipStream.CopyTo(memoryStream);
			memoryStream.Position = 0L;
			return new BinaryReader(memoryStream);
		}
		catch
		{
			memoryStream.Dispose();
			throw;
		}
	}

	internal static void Keep(UnityEngine.Object asset)
	{
		if (!(asset == null) && (!held.TryGetValue(asset.Pointer, out (UnityEngine.Object, HideFlags) value) || !(value.Item1 != null)))
		{
			held[asset.Pointer] = (asset, asset.hideFlags);
			asset.hideFlags |= HideFlags.DontUnloadUnusedAsset;
		}
	}

	internal static void Bake(Mesh mesh)
	{
		Keep(mesh);
		if (baked.TryGetValue(mesh.Pointer, out Mesh value) && value != null)
		{
			return;
		}
		baked[mesh.Pointer] = mesh;
		try
		{
			Physics.BakeMesh(mesh.GetInstanceID(), !IsTriangleMesh(mesh), (MeshColliderCookingOptions)30);
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning("Roof collision pre-bake deferred: " + mesh.name + "; " + ex.Message);
		}
	}

	internal static void Bind(MeshCollider collider, Mesh mesh)
	{
		Bake(mesh);
		BindBaked(collider, mesh);
	}

	internal static MeshCollider AddCollision(GameObject target, Mesh mesh, PhysicMaterial? material = null)
	{
		return AddCollisionWithFilter(target, mesh, material, target.GetComponent<MeshFilter>());
	}

	private static void BindBaked(MeshCollider collider, Mesh mesh)
	{
		collider.sharedMesh = null;
		collider.cookingOptions = (MeshColliderCookingOptions)30;
		collider.convex = !IsTriangleMesh(mesh);
		collider.sharedMesh = mesh;
	}

	internal static MeshCollider AddCollisionWithFilter(GameObject target, Mesh mesh, PhysicMaterial? material, MeshFilter? filter,MeshCollider? prepared=null)
	{
		Bake(mesh);
		Mesh sharedMesh = filter?.sharedMesh;
		MeshCollider meshCollider = null;
		try
		{
			if (filter != null)
			{
				filter.sharedMesh = null;
			}
			meshCollider = prepared ?? target.AddComponent<MeshCollider>();
			meshCollider.enabled = false;
			meshCollider.sharedMaterial = material;
			BindBaked(meshCollider, mesh);
			ArmorCollision.QueryOnly(meshCollider);
			meshCollider.enabled = true;
			return meshCollider;
		}
		catch
		{
			if (meshCollider != null)
			{
				meshCollider.enabled = false;
				UnityEngine.Object.Destroy(meshCollider);
			}
			throw;
		}
		finally
		{
			if (filter != null)
			{
				filter.sharedMesh = sharedMesh;
			}
		}
	}

	internal static void Clear()
	{
		foreach (var value in held.Values)
		{
			if (value.Asset != null)
			{
				value.Asset.hideFlags = value.Flags;
			}
		}
		VehicleDebrisSurfaces.ClearLandingCache();
		held.Clear();
		baked.Clear();
		triangles.Clear();
	}
}
