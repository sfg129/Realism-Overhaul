using UnityEngine;

namespace ERRFO;

// Lightweight 1-to-1 proxy mapping merged non-convex (and end-wheel) track
// query colliders residing on a private kinematic child carrier back to the
// native VehicleDamageableTrackPart owner's meshless logical collider.
//
// Isolation from WheelCollider / vehicle physics:
// - Dedicated unused Unity layer X with all 32 collision matrix pairs disabled
//   (initialized during Plugin.Load before any WheelCollider is created).
// - Per-wheel excludeLayers += (1 << X).
// - ArmorCollision.QueryOnly on all proxy colliders.
// The carrier stays parented under the native track owner so Unity syncs its
// transform natively without any per-frame managed polling.
internal static class TrackQueryProxy
{
    internal readonly record struct Entry(int PhysicalId, IntPtr PhysicalPtr, int LogicalId, IntPtr LogicalPtr, bool VirtualTrigger, int OriginalLayer);

    private static readonly Dictionary<int, Entry> byId = new();
    private static readonly Dictionary<IntPtr, Entry> byPtr = new();
    private static readonly Dictionary<IntPtr, IntPtr> logicalToPhysical = new();
    private static readonly Dictionary<IntPtr, List<Entry>> byVehicle = new();
    private static volatile bool active;
    private static volatile int originalLayerMask;
    private static int queryLayer = -1;
    private static volatile int queryLayerBit;
    private static bool layerSearched;
    private static bool diagLogged;

    internal static bool Active => active;
    internal static int OriginalLayerMask => originalLayerMask;
    internal static int QueryLayer => queryLayer;
    internal static int QueryLayerBit => queryLayerBit;
    internal static int LayerMask => queryLayerBit | originalLayerMask;
    internal static int Count => byId.Count;

    internal static int EnsureQueryLayer()
    {
        if (layerSearched) return queryLayer;
        layerSearched = true;
        for (int i = 31; i >= 8; i--)
        {
            if (i == MachineGunDebrisBudget.Layer) continue;
            if (!string.IsNullOrEmpty(UnityEngine.LayerMask.LayerToName(i))) continue;
            for (int j = 0; j < 32; j++)
                Physics.IgnoreLayerCollision(j, i, true);
            queryLayer = i;
            queryLayerBit = 1 << i;
            Plugin.Logger.LogInfo($"TRACK QUERY PROXY: isolated unused layer={i} (all 32 collision matrix pairs disabled)");
            return i;
        }
        Plugin.Logger.LogWarning("TRACK QUERY PROXY: no unused layer in [8..31]; falling back to original convex track colliders");
        return -1;
    }

    internal static void LogOnceDiag(string vehicleId, int origLayer, int wheelLayer, int wheelCount, int wheelExcludeBefore, int wheelExcludeAfter)
    {
        if (diagLogged) return;
        diagLogged = true;
        Plugin.Logger.LogInfo($"TRACK QUERY DIAG: veh={vehicleId} ownerLayer={origLayer} proxyLayer={queryLayer} wheelLayer={wheelLayer} wheels={wheelCount} wheelExcl=0x{wheelExcludeBefore:X8}->0x{wheelExcludeAfter:X8} queriesHitTriggers={Physics.queriesHitTriggers} bulletMask=0x{(int)ResourcesManager.bulletMask:X8}");
    }

    internal static void Register(IntPtr vehiclePtr, Collider physical, Collider logical, int originalLayer, bool virtualTrigger)
    {
        if (vehiclePtr == IntPtr.Zero || physical == null || logical == null) return;
        var entry = new Entry(physical.GetInstanceID(), physical.Pointer, logical.GetInstanceID(), logical.Pointer, virtualTrigger, originalLayer);
        if (byId.TryGetValue(entry.PhysicalId, out var old))
        {
            byPtr.Remove(old.PhysicalPtr);
            logicalToPhysical.Remove(old.LogicalPtr);
        }
        byId[entry.PhysicalId] = entry;
        byPtr[entry.PhysicalPtr] = entry;
        logicalToPhysical[entry.LogicalPtr] = entry.PhysicalPtr;
        if (!byVehicle.TryGetValue(vehiclePtr, out var list)) byVehicle[vehiclePtr] = list = new(6);
        list.Add(entry);
        if ((uint)originalLayer < 32u) originalLayerMask |= 1 << originalLayer;
        active = true;
    }

    internal static void ForgetVehicle(IntPtr vehiclePtr)
    {
        if (vehiclePtr == IntPtr.Zero || !byVehicle.Remove(vehiclePtr, out var list)) return;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (byId.TryGetValue(e.PhysicalId, out var cur) && cur.PhysicalPtr == e.PhysicalPtr) byId.Remove(e.PhysicalId);
            if (byPtr.TryGetValue(e.PhysicalPtr, out cur) && cur.PhysicalId == e.PhysicalId) byPtr.Remove(e.PhysicalPtr);
            logicalToPhysical.Remove(e.LogicalPtr);
        }
        if (byId.Count == 0)
        {
            active = false;
            originalLayerMask = 0;
        }
    }

    internal static int RewriteMask(int mask, int trigger)
    {
        if (!active) return mask;
        int bit = queryLayerBit;
        if (bit == 0) return mask;
        if ((mask & originalLayerMask) != 0 && !ShouldIgnore(trigger, true))
            return mask | bit;
        return mask & ~bit;
    }

    internal static bool ContainsId(int physicalId) => active && byId.ContainsKey(physicalId);
    internal static bool ContainsPtr(IntPtr physicalPtr) => active && byPtr.ContainsKey(physicalPtr);
    internal static bool TryMapId(int physicalId, out Entry entry) => byId.TryGetValue(physicalId, out entry);
    internal static bool TryMapPtr(IntPtr physicalPtr, out Entry entry) => byPtr.TryGetValue(physicalPtr, out entry);
    internal static bool TryGetPhysical(IntPtr logicalPtr, out IntPtr physicalPtr)
    {
        if (active && logicalToPhysical.TryGetValue(logicalPtr, out physicalPtr)) return true;
        physicalPtr = IntPtr.Zero;
        return false;
    }

    internal static unsafe bool HasAnyPtr(IntPtr* items, int count)
    {
        if (!active) return false;
        for (int i = 0; i < count; i++)
            if (byPtr.ContainsKey(items[i])) return true;
        return false;
    }

    // Unity QueryTriggerInteraction: 0=UseGlobal, 1=Ignore, 2=Collide.
    internal static bool ShouldIgnore(int trigger, bool virtualTrigger)
        => virtualTrigger && (trigger == 1 || (trigger == 0 && !Physics.queriesHitTriggers));
}
