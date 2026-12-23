using UnityEngine;

namespace ERRFO;

// Typed work boundaries replace fixed build addresses and code-byte hashes.
// Deferral starts only after the bullet callback has actually been observed
// inside the manager in this process. Missing/inlined paths stay conservative.
internal static class ArmorSyncQueries
{
    internal static bool ProjectileGate {get;private set;}
    internal static bool ProjectileGateObserved {get;private set;}
    internal static bool BlastGate {get;private set;}
    internal static void Initialize()
    {
        ProjectileGate=Compatibility.HasHook(nameof(GroundArmorQueryBatchRay))&&Compatibility.HasHook(nameof(FlightPatch));
        BlastGate=Compatibility.HasHook(nameof(GroundVehicleBlastScope))&&Compatibility.HasHook(nameof(GroundVehicleBlastArmor));
        ProjectileGateObserved=false;
        Compatibility.Report("ArmorSyncQueries","typed work boundaries","READY",
            $"projectile={ProjectileGate};blast={BlastGate};no fixed addresses or code hashes; projectile callback handshake precedes deferral; blast sync at context entry");
    }
    internal static void BeginProjectileStep(out ProjectileSyncScope.State previous)
    {
        bool deferred=ProjectileGate&&ProjectileGateObserved;
        previous=ProjectileSyncScope.Begin(deferred);
        if(!deferred)SyncProjectiles();
    }
    internal static void BeforeProjectileFrame()
    {
        if(!ProjectileGate||!ProjectileSyncScope.Inside)return;
        ProjectileGateObserved=true;
        if(ProjectileSyncScope.BeforeWork())SyncProjectiles();
    }
    internal static void EndProjectileStep(ProjectileSyncScope.State previous)
    {
        ProjectileSyncScope.End(previous);
    }
    private static void SyncProjectiles()
    {
        GroundArmorQueryBatch.SyncAll();
    }

    internal static void FullBlastSync()
    {

        GroundArmorQueryBatch.SyncAll();
    }
}


internal static class ProjectileSyncScope
{
    internal readonly record struct State(int Depth,bool Pending,bool Worked,bool Entered);
    [ThreadStatic]private static int depth;
    [ThreadStatic]private static bool pending,worked;
    internal static bool Inside=>depth>0;
    internal static bool EmptyDeferred=>depth>0&&pending&&!worked;
    internal static State Begin(bool defer)
    {var previous=new State(depth,pending,worked,true);depth++;pending=defer;worked=false;return previous;}
    internal static bool BeforeWork()
    {if(depth==0)return false;worked=true;if(!pending)return false;pending=false;return true;}
    internal static bool End(State previous)
    {if(!previous.Entered)return false;bool empty=!worked;depth=previous.Depth;pending=previous.Pending;worked=previous.Worked;return empty;}
}
