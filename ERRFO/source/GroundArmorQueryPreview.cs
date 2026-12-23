#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal readonly struct ArmorPreviewRay
{
	private readonly Vector3 origin;

	private readonly Vector3 direction;

	private readonly float length;

	internal bool Valid { get; }

	internal ArmorPreviewRay(Vector3 origin, Vector3 direction, float length)
	{
		this.origin = origin;
		float num = MathF.Sqrt(direction.x * direction.x + direction.y * direction.y + direction.z * direction.z);
		this.direction = ((num > 0f && float.IsFinite(num)) ? new Vector3(direction.x / num, direction.y / num, direction.z / num) : default(Vector3));
		this.length = length;
		Valid = Finite(origin) && Finite(direction) && float.IsFinite(num) && num > 0f && length >= 0f;
	}

	private static bool Finite(Vector3 value)
	{
		if (float.IsFinite(value.x) && float.IsFinite(value.y))
		{
			return float.IsFinite(value.z);
		}
		return false;
	}

	internal bool Intersects(Bounds local, Matrix4x4 pose)
	{
		Vector3 center = local.center;
		Vector3 extents = local.extents;
		Vector3 value = new Vector3(pose.m00 * center.x + pose.m01 * center.y + pose.m02 * center.z + pose.m03, pose.m10 * center.x + pose.m11 * center.y + pose.m12 * center.z + pose.m13, pose.m20 * center.x + pose.m21 * center.y + pose.m22 * center.z + pose.m23);
		Vector3 value2 = new Vector3(Extent(pose.m00, pose.m01, pose.m02, extents), Extent(pose.m10, pose.m11, pose.m12, extents), Extent(pose.m20, pose.m21, pose.m22, extents));
		if (!Valid || !Finite(value) || !Finite(value2))
		{
			return true;
		}
		float near = 0f;
		float far = length;
		if (Clip(origin.x, direction.x, value.x, value2.x, ref near, ref far) && Clip(origin.y, direction.y, value.y, value2.y, ref near, ref far))
		{
			return Clip(origin.z, direction.z, value.z, value2.z, ref near, ref far);
		}
		return false;
	}

	private static float Extent(float x, float y, float z, Vector3 extent)
	{
		return MathF.Abs(x) * extent.x + MathF.Abs(y) * extent.y + MathF.Abs(z) * extent.z;
	}

	private static bool Clip(float origin, float direction, float center, float extent, ref float near, ref float far)
	{
		float num = 0.005f + MathF.Abs(center) * 1E-06f;
		float num2 = center - extent - num - origin;
		float num3 = center + extent + num - origin;
		if (direction == 0f)
		{
			if (num2 <= 0f)
			{
				return num3 >= 0f;
			}
			return false;
		}
		float x = num2 / direction;
		float y = num3 / direction;
		near = MathF.Max(near, MathF.Min(x, y));
		far = MathF.Min(far, MathF.Max(x, y));
		return near <= far;
	}
}
[HarmonyPatch(typeof(HitmarkerGUI), "LateUpdate")]
internal static class GroundArmorQueryBatchPreview
{
    internal readonly record struct ScopeCookie(bool Entered,int Depth);
	[ThreadStatic]
	private static int depth;

	[ThreadStatic]
	private static bool busy;

	[ThreadStatic]
	private static List<Vehicle>? candidates;

	[ThreadStatic]
	private static HashSet<IntPtr>? selected;

	[ThreadStatic]
	private static Il2CppStructArray<RaycastHit>? previousHits;

	private static bool usePreviewGate;
	private static bool queryObserved;
	[ThreadStatic]private static int queryDepth;
    internal static bool NeedsRay=>depth>0&&!busy&&usePreviewGate;

	internal static void Initialize()
	{
		queryObserved=false;
		usePreviewGate=Compatibility.HasHook(nameof(GroundArmorPreviewGateHook))
            &&Compatibility.HasHook(nameof(GroundArmorPreviewVectorRay))&&Compatibility.HasHook(nameof(GroundArmorPreviewRay));
		Compatibility.Report("GroundArmorPreview","typed armor query",usePreviewGate?"READY":"NATIVE_RETAINED",
            "actual query arguments; no camera offsets, native addresses or code hashes; eager fallback until an in-scope ray is observed");
	}

	[HarmonyPriority(900)]
    private static void Prefix(out ScopeCookie __state)
	{
		__state = new(true,depth++);
		if (__state.Depth == 0)
		{
			if(!usePreviewGate)FullSync();
		}
	}

    private static Exception? Finalizer(Exception? __exception, ScopeCookie __state)
	{
		if(__state.Entered)depth = __state.Depth;
		return __exception;
	}

	internal static void BeforePreview(bool guiOpen)
	{
        // The stable GUI accessor is only a conservative handshake fallback.
        // After observing the actual ray, UI-only updates do no armor work.
		if(depth>0&&!busy&&!guiOpen&&usePreviewGate&&!queryObserved)FullSync();
	}
    internal static int BeforeRay(Vector3 origin,Vector3 direction,float distance)
    {
        if(!NeedsRay)return -1;
        int previous=queryDepth++;
        if(previous!=0)return previous;
        queryObserved=true;busy=true;
        try
        {
            SyncRay(origin,direction,distance);
        }
        catch(Exception error)
        {
            usePreviewGate=false;
            Compatibility.Error("GroundArmorPreview","query selection; conservative synchronization restored",error);
            FullSync();
        }
        finally{candidates?.Clear();selected?.Clear();busy=false;}
        return previous;
    }
    internal static void EndRay(int previous){if(previous>=0)queryDepth=previous;}
    internal static void BeforeRayQuery(Vector3 origin,Vector3 direction,float distance,out ScopeCookie state)
    {state=new(NeedsRay,queryDepth);BeforeRay(origin,direction,distance);}
    internal static void EndRayQuery(ScopeCookie state){if(state.Entered)queryDepth=state.Depth;}

	private static void SyncRay(Vector3 origin, Vector3 direction, float distance)
	{
		ArmorPreviewRay ray = new ArmorPreviewRay(origin, direction, distance);
		if (!ray.Valid)
		{
			FullSync();
			return;
		}
		List<Vehicle> list = candidates ?? (candidates = new List<Vehicle>());
		HashSet<IntPtr> hashSet = selected ?? (selected = new HashSet<IntPtr>());

		int num2 = VehicleMotionFrames.SelectPreviewOwners(ray, list);
		if (num2 == 0)
		{
			return;
		}
		foreach (Vehicle item in list)
		{
			hashSet.Add(item.Pointer);
		}

		Il2CppStructArray<RaycastHit> il2CppStructArray = previousHits ?? (previousHits = new Il2CppStructArray<RaycastHit>(96));
		int num3 = Physics.RaycastNonAlloc(new Ray(origin, direction), il2CppStructArray, distance, -1, QueryTriggerInteraction.Collide);
		if (num3 < il2CppStructArray.Length)
		{
			for (int i = 0; i < num3; i++)
			{
				Collider collider = il2CppStructArray[i].collider;
				if (collider == null || !GroundArmorQueryBatch.BoundsFor(collider, out var entry))
				{
					continue;
				}
				Vehicle vehicle = entry.Vehicle;
				if (!(vehicle == null) && hashSet.Add(vehicle.Pointer))
				{
					list.Add(vehicle);
				}
			}
		}
		if (num3 >= il2CppStructArray.Length)
		{
			FullSync();
			return;
		}
		foreach (Vehicle item2 in list)
		{
			SyncOwner(item2);
		}
	}

	private static void SyncOwner(Vehicle owner)
	{


		GroundArmorQueryBatch.SyncPreview(owner);
	}

	private static void FullSync()
	{


		GroundArmorQueryBatch.SyncAll();
	}
}
[HarmonyPatch(typeof(ResourcesManager), "UsingGUIExceptEndBattle")]
internal static class GroundArmorPreviewGateHook
{
	[HarmonyPriority(0)]
	private static void Postfix(bool __result)
	{
		GroundArmorQueryBatchPreview.BeforePreview(__result);
	}
}

// Only static, blittable public query signatures are patched. The global fast
// path outside HitmarkerGUI reads plain CLR scope flags and touches no Unity
// objects. Nested overloads and our prior-pose probe do not select twice.
[HarmonyPatch]
internal static class GroundArmorPreviewVectorRay
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        foreach(var args in new[]{
            new[]{typeof(Vector3),typeof(Vector3),typeof(RaycastHit).MakeByRefType(),typeof(float),typeof(int)},
            new[]{typeof(Vector3),typeof(Vector3),typeof(RaycastHit).MakeByRefType(),typeof(float),typeof(int),typeof(QueryTriggerInteraction)}})
            yield return AccessTools.DeclaredMethod(typeof(Physics),nameof(Physics.Raycast),args)
                ??throw new MissingMethodException("Physics.Raycast vector signature changed");
    }
    [HarmonyPriority(Priority.First+200)]
    private static void Prefix(Vector3 __0,Vector3 __1,float __3,out GroundArmorQueryBatchPreview.ScopeCookie __state)
        =>GroundArmorQueryBatchPreview.BeforeRayQuery(__0,__1,__3,out __state);
    private static Exception? Finalizer(Exception? __exception,GroundArmorQueryBatchPreview.ScopeCookie __state)
    {GroundArmorQueryBatchPreview.EndRayQuery(__state);return __exception;}
}
[HarmonyPatch]
internal static class GroundArmorPreviewRay
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        foreach(var args in new[]{
            new[]{typeof(Ray),typeof(RaycastHit).MakeByRefType(),typeof(float),typeof(int)},
            new[]{typeof(Ray),typeof(RaycastHit).MakeByRefType(),typeof(float),typeof(int),typeof(QueryTriggerInteraction)}})
            yield return AccessTools.DeclaredMethod(typeof(Physics),nameof(Physics.Raycast),args)
                ??throw new MissingMethodException("Physics.Raycast ray signature changed");
    }
    [HarmonyPriority(Priority.First+200)]
    private static void Prefix(Ray __0,float __2,out GroundArmorQueryBatchPreview.ScopeCookie __state)
    {
        __state=default;if(!GroundArmorQueryBatchPreview.NeedsRay)return;
        GroundArmorQueryBatchPreview.BeforeRayQuery(__0.origin,__0.direction,__2,out __state);
    }
    private static Exception? Finalizer(Exception? __exception,GroundArmorQueryBatchPreview.ScopeCookie __state)
    {GroundArmorQueryBatchPreview.EndRayQuery(__state);return __exception;}
}
