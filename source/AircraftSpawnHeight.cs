using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class AircraftSpawnHeight
{
    internal const float Minimum = 250f;
    private const float GroundTolerance = 3f;

    // Only powered combat aircraft. Do not match transports, gliders or the
    // ground AA vehicles that also have volley profiles.
    internal static bool CombatAircraft(string id) => AircraftVolleyPolicy.CanonicalPlane(id) is
        "BF-109" or "BF-109E1" or "BF-109E3" or "BF-109E4" or "BF-109F4" or "BF-109G2" or "BF-109G2-R2"
        or "BF-109G6-R6" or "BF-109G14" or "BF-109G14-R6" or "BF-109G14-U4"
        or "FW190A5" or "FW190A8" or "FW190A8-R6" or "FW190F3" or "FW190F8" or "FW190F8-R3"
        or "ME110" or "Stuka" or "StukaG2" or "Macchi_MC200" or "Macchi_MC202" or "MB-152"
        or "P51" or "P51D20" or "F4F Wildcat" or "F6F-3 Hellcat" or "F6F-5 Hellcat" or "P38 Lightning"
        or "F4U-1 Corsair" or "F4U-1A Corsair" or "F4U-1C Corsair" or "F4U-1D Corsair"
        or "P40" or "P40C" or "Hawk3" or "Douglas SBD Dauntless"
        or "Spitfire MK1 1939" or "Spitfire MK1 1940" or "Spitfire" or "Spitfire Mk2b" or "Spitfire MK9C"
        or "Spitfire MK9e" or "Spitfire MK16e" or "Bristol Beufighter"
        or "I15" or "I15 RBS-82" or "I153" or "I153 RBS-82" or "I16" or "I16 1937" or "I16 1939" or "I16 1942"
        or "IL-2" or "IL-2 1942" or "IL-2 1942 Converted" or "IL-2 1943" or "IL-2 1943 NS37"
        or "YAK-3" or "YAK-9" or "YAK-9T" or "YAK-9K"
        or "A4N" or "A5M_2" or "Ki27" or "Ki30" or "Ki43" or "ZeroDrivable" or "ZeroDrivableCannons"
        or "ZeroDrivableOriginal" or "A6M2" or "G3M";

    internal static bool NeedsLift(float y, float terrain, out float target)
    {
        // Don't measure from the seabed on amphibious maps.
        float surface = Math.Max(0f, terrain);
        target = surface + Minimum;
        return float.IsFinite(terrain) && y > surface + GroundTolerance && y < target;
    }

    private static float SurfaceAt(Vector3 pos)
    {
        // SampleHeight clamps out-of-bounds points to a tile edge. Some
        // missions start over water outside all of the terrain tiles.
        var tiles = Terrain.activeTerrains;
        if (tiles == null || tiles.Length == 0) return ResourcesManager.GetTerrainHeght(pos);
        for (int i = 0; i < tiles.Length; i++)
        {
            var tile = tiles[i];
            if (tile == null) continue;
            var origin = tile.GetPosition();
            var size = tile.terrainData.size;
            if (pos.x >= origin.x && pos.x <= origin.x + size.x &&
                pos.z >= origin.z && pos.z <= origin.z + size.z)
                return origin.y + tile.SampleHeight(pos);
        }
        return 0f;
    }

    internal static bool CarrierStart(string? battle, float terrain, float y) =>
        terrain <= 0f && y is >= 9.6f and <= 10.1f &&
        battle is "makin01" or "makin_yellow" or "roi_landing" or "roi_inf_namur";

    private static bool OnDeckOrRunway(Vector3 pos, float terrain, MatchData? match)
    {
        // A deck may be well above terrain. Check under the wheels before
        // instantiation, ignoring trigger volumes and near-vertical surfaces.
        if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit,
                1.5f + GroundTolerance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && hit.normal.y >= 0.7f)
            return true;

        // Initial carrier spawns can precede activation of the deck collider.
        // These missions place aircraft at 9.73-9.96 m over the sea.
        if (terrain > 0f || pos.y < 9.6f || pos.y > 10.1f) return false;
        var battle = LateSovietMounts.Unpacking ?? match?.loadedBattle?.GetBattleData();
        return CarrierStart(battle?.battle_id, terrain, pos.y);
    }

    private static bool warned;
    internal static bool Adjust(string id, ref Vector3 pos)
    {
        try
        {
            if (!CombatAircraft(id) || !float.IsFinite(pos.x) || !float.IsFinite(pos.y) || !float.IsFinite(pos.z))
                return false;
            var match = MatchData.data;
            if (match?.editorAction is MatchData.EditorAction.EditingMission or MatchData.EditorAction.EditingTerrain)
                return false;
            float terrain = SurfaceAt(pos);
            if (!NeedsLift(pos.y, terrain, out float target) || OnDeckOrRunway(pos, terrain, match))
                return false;
            pos.y = target;
            return true;
        }
        catch (Exception e)
        {
            if (!warned)
            {
                warned = true;
                Compatibility.Report("AircraftSpawnHeight",id,"FALLBACK",e.Message);
            }
            return false;
        }
    }
}

// The three- and four-argument sync overloads forward to this one.
[HarmonyPatch(typeof(VehicleSpawner), nameof(VehicleSpawner.SpawnVehicleGlobal),
    typeof(string), typeof(Vector3), typeof(Vector3), typeof(int), typeof(Il2CppSystem.Nullable<Vector3>))]
internal static class CombatAircraftSpawn
{
    private static void Prefix(string __0, ref Vector3 __1) => AircraftSpawnHeight.Adjust(__0, ref __1);
}

[HarmonyPatch(typeof(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18), "MoveNext")]
internal static class CombatAircraftAsyncSpawn
{
    private static void Prefix(VehicleSpawner._SpawnVehicleAsyncGlobal_d__18 __instance)
    {
        // Change the stored position once, before the coroutine copies it into
        // the prefab callback. Never move an already instantiated aircraft.
        if (__instance.__1__state != 0) return;
        Vector3 pos = __instance.pos;
        if (AircraftSpawnHeight.Adjust(__instance.vehicle_id, ref pos)) __instance.pos = pos;
    }
}
