using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class ZrinyiTracks
{
    internal static bool Matches(string name) => AircraftAudioPolicy.Normalize(name) is
        "ZRINYII" or "ZRINYIISKIRTS" or "ZRINYIII" or "ZRINYIIISKIRTS";
    private static IntPtr addingTo;
    internal static bool AllowInitialize(VehicleDamageableTrackPart part)
        => addingTo == IntPtr.Zero || part.gameObject.Pointer != addingTo;
    internal static VehicleDamageableTrackPart AddUninitialized(GameObject target)
    {
        addingTo=target.Pointer;
        try{return target.AddComponent<VehicleDamageableTrackPart>();}
        finally{addingTo=IntPtr.Zero;}
    }
    internal static void Prepare(Vehicle vehicle)
    {
        if (!Matches(vehicle.name_id ?? "") && !Matches(vehicle.gameObject.name)) return;
        var nativeTracks=vehicle.GetComponentsInChildren<VehicleDamageableTrackPart>(true).ToArray();
        foreach (var renderer in vehicle.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.name is not ("ER2_ZrinyiTracks_L" or "ER2_ZrinyiTracks_R")) continue;
            if(renderer.GetComponent<VehicleDamageableTrackPart>()!=null||nativeTracks.Any(p=>p.trackMesh?.Pointer==renderer.Pointer))
            {Compatibility.Report("ZrinyiTrack",vehicle.name_id+"/"+renderer.name,"ALREADY_MATCHED","native track component already covers renderer; no duplicate added");continue;}
            if(nativeTracks.Any(p=>p.trackMesh==null))
            {Compatibility.Report("ZrinyiTrack",vehicle.name_id+"/"+renderer.name,"CHANGED_BLOCKED","native track component exists with different association; duplicate repair declined");continue;}
            BoxCollider? collider = null;
            VehicleDamageableTrackPart? part = null;
            Mesh? baked = null;
            try
            {
                // sharedMesh.bounds includes unposed bone geometry; renderer
                // localBounds is in root-bone space. Bake the spawn pose once
                // for a collider in this exact GameObject's local space.
                baked = new Mesh(); renderer.BakeMesh(baked); baked.RecalculateBounds();
                var bounds = baked.bounds;
                if (!ValidBounds(bounds)) throw new InvalidOperationException("Unexpected track model bounds");
                var go = renderer.gameObject;
                collider = go.AddComponent<BoxCollider>();
                collider.enabled = false;
                collider.isTrigger = true; collider.center = bounds.center; collider.size = bounds.size;
                ArmorCollision.QueryOnly(collider);
                // Awake and Initialize share the same native method. Defer its
                // automatic AddComponent call until all serialized-equivalent
                // fields are set, then initialize/register exactly once.
                addingTo = go.Pointer;
                try { part = go.AddComponent<VehicleDamageableTrackPart>(); }
                finally { addingTo = IntPtr.Zero; }
                part.rootVeh = vehicle; part.impactType = (ImpactType)4;
                part.armorThickness = 10f; part.considerAngledArmor = false; part.canRicochet = false;
                part.damagePlayerOnCollision = false; part.damageHullOnGettingRammed = false;
                part.trackMesh = renderer; part.tracks_model_destroyed = false;
                go.layer = vehicle.gameObject.layer;
                part.Initialize(); collider.enabled = true;
                if (!Registered(vehicle, part))
                    vehicle.RegisterDamageablePart(part);
            }
            catch (Exception e)
            {
                addingTo = IntPtr.Zero;
                if (part != null)
                {
                    vehicle.damageableParts?.Remove(part);
                    UnityEngine.Object.Destroy(part);
                }
                if (collider != null) { collider.enabled = false; UnityEngine.Object.Destroy(collider); }
                Plugin.Logger.LogWarning($"Zrinyi track setup deferred: {renderer.name}: {e.Message}");
            }
            finally { if (baked != null) UnityEngine.Object.Destroy(baked); }
        }
    }
    private static bool Registered(Vehicle vehicle, VehicleDamagablePart part)
    {
        for (int i = 0; i < vehicle.damageableParts.Count; i++)
            if (vehicle.damageableParts[i] is { } existing && existing.Pointer == part.Pointer) return true;
        return false;
    }
    internal static bool ValidBounds(Bounds bounds)
    {
        var s = bounds.size;
        return float.IsFinite(bounds.center.x) && float.IsFinite(bounds.center.y) && float.IsFinite(bounds.center.z)
            && float.IsFinite(s.x) && float.IsFinite(s.y) && float.IsFinite(s.z)
            && s.x > .1f && s.x < 1.5f && s.y > 3f && s.y < 7f && s.z > .5f && s.z < 2f;
    }
}
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Awake))]
internal static class ZrinyiAwakePatch { private static void Postfix(Vehicle __instance) => ZrinyiTracks.Prepare(__instance); }
[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.Start))]
internal static class ZrinyiStartPatch { private static void Prefix(Vehicle __instance) => ZrinyiTracks.Prepare(__instance); }
[HarmonyPatch(typeof(VehicleDamageableTrackPart), nameof(VehicleDamageableTrackPart.Initialize))]
internal static class ZrinyiTrackInitializePatch { private static bool Prefix(VehicleDamageableTrackPart __instance) => ZrinyiTracks.AllowInitialize(__instance); }
