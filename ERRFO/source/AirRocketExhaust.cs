using Corvostudio.Weapons;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static partial class RebuiltBallistics
{
    private static bool exhaustWarned;
    private static void ExhaustError(Exception e)
    {
        if(exhaustWarned)return;
        exhaustWarned=true;
        Compatibility.Error("AirRocketExhaust","tracer update failed; flight retained",e);
    }

    internal sealed partial class Flight
    {
        private bool? exhaustLit;

        internal void SyncExhaust(BulletInstance bullet,bool acquired=false)
        {
            try
            {
                // AlignBulletEffect draws at the current time, one step behind the sweep endpoint.
                if(rocketPath==null)return;
                bool lit=!Finished && rocketPath.Powered(Time.time-ShotTime);
                if(!acquired && exhaustLit==lit)return;
                var tracer=bullet.tracerInstance;
                if(tracer==null)return;
                var root=tracer.transform;
                if(root.Find("Fire Burst")==null)return;
                // rocket_1 has a looping plume and a child flame. Light is a glow mesh.
                // Preserve the projectile LODs, the prefab and the game's pooling lifecycle.
                var plume=tracer.GetComponent<ParticleSystem>();
                if(plume!=null)
                {
                    if(!lit)plume.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                    else if(!plume.isPlaying)plume.Play(true);
                }
                bool rendered=tracer.rendering;
                if(!lit || rendered)
                {
                    var light=root.Find("Light");
                    var glow=light!=null?light.GetComponent<MeshRenderer>():null;
                    if(glow!=null)glow.enabled=lit;
                }
                // RenderMeshes enables all meshes on first alignment after acquisition.
                exhaustLit=lit || rendered ? lit : null;
            }
            catch(Exception e){ExhaustError(e);}
        }
    }

    // A pooled tracer may arrive asynchronously, even after motor burnout.
    [HarmonyPatch(typeof(BulletInstance),"_AlignBulletEffect_b__40_0")]
    internal static class AirRocketTracerReady
    {
        private static void Postfix(BulletInstance __instance)
        {
            try
            {
                if(flights.TryGetValue(ProjectileFrameRead.Id(__instance),out var f) &&
                   f.Rocket!=null && f.ShotTime==ProjectileFrameRead.TimeOf(__instance))
                    f.SyncExhaust(__instance,true);
            }
            catch(Exception e){ExhaustError(e);}
        }
    }
}
