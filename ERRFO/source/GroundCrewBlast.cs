using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Explosion=Corvostudio.Weapons.Explosion;

namespace ERRFO;

// Native overlap, distance falloff and damage delivery remain in charge.
// Exposed ground crew use our cover sampling instead of the native binary ray.
internal static class GroundCrewBlast
{
    internal sealed class Context
    {
        internal Context? Previous;
        internal Vector3 Origin;
        internal float Penetration;
        internal float Radius;
        internal float OuterRadius;
        internal bool CanDamage;
        internal readonly Dictionary<IntPtr,float> Crew=new();
        internal readonly Dictionary<IntPtr,Barrier> Barriers=new();
        internal readonly Vector3[] Points=new Vector3[7];
        internal Il2CppStructArray<RaycastHit>? Hits;
        internal void Reset(){Previous=null;Crew.Clear();Barriers.Clear();}
    }
    internal readonly record struct Barrier(bool Ignore,float Thickness);
    [ThreadStatic] private static Context? current;
    [ThreadStatic] private static Stack<Context>? pool;
    private static bool enabled,failed,overflowReported;

    internal static void Initialize()
    {
        foreach (string hook in new[] { nameof(GroundCrewBlastEvent), nameof(GroundCrewBlastVisibility), nameof(GroundCrewBlastDamage) })
            if (!Compatibility.HasHook(hook)) throw new MissingMethodException(hook);
        enabled = true;
        Compatibility.Report("GroundCrewBlast","startup","APPLIED","exposed ground crew; seven cover paths; partial/full cover vs maximum absolute armor; half, full and table radii; native distance falloff");
    }

    internal static Context? Begin(Vector3 origin,float penetration,bool canDamage,float radius)
    {
        // Reuse context dictionaries and buffers after the first explosion at
        // each nesting depth; ordinary explosions perform no added raycasts.
        if(!enabled || failed)return null;
        pool??=new();
        var ctx=pool.Count>0?pool.Pop():new Context();
        ctx.Previous=current;ctx.Origin=origin;ctx.Penetration=penetration;
        ctx.Radius=GroundVehicleBlast.EffectiveRadius(radius);
        ctx.OuterRadius=ThrowableData.BlastOuterRadius(ctx.Radius);
        ctx.CanDamage=canDamage&&ctx.Radius>0&&float.IsFinite(ctx.OuterRadius)&&float.IsFinite(penetration)&&float.IsFinite(origin.x)&&float.IsFinite(origin.y)&&float.IsFinite(origin.z);
        current=ctx;return ctx;
    }
    internal static void End(Context? ctx)
    {
        if(ctx==null)return;
        current=ctx.Previous;ctx.Reset();(pool??=new()).Push(ctx);
    }
    internal static void Fail(Exception error)
    {
        if(failed)return;failed=true;
        Compatibility.Error("GroundCrewBlast","Ground crew protection disabled; native blast retained",error);
    }
    internal static bool IsGroundVehicle(Vehicle vehicle)
        => !vehicle.IsAirVehicle() && !NativeVehicleViews.Is<VehiclePlane>(vehicle)
            && (vehicle.TryCast<AutoTransportVehicle>()==null || GroundCrewBlastPolicy.AmphibiousGround(vehicle.name_id));

    private static Soldier? ExposedGroundCrew(BodyPart body)
    {
        var unit = body.unit?.TryCast<Soldier>();
        if (unit == null || !unit.IsAlive) return null;
        var seat = unit.currentVehicleSeat;
        // Live seat exposure changes with hatches and crew swaps.
        if (seat == null || !seat.showUnitSet || seat.unitSet?.Pointer != unit.Pointer) return null;
        var vehicle = seat.GetSeatVehicle();
        return vehicle != null && IsGroundVehicle(vehicle) ? unit : null;
    }

    internal static bool? CoverVisibility(ImpactSpecifier impact)
    {
        var ctx = current;
        if (failed || ctx == null || !ctx.CanDamage || impact?.TryCast<BodyPart>() is not {} body) return null;
        var unit = ExposedGroundCrew(body);
        if (unit == null || GetFactor(ctx, unit) is not float factor) return null;
        return factor > 0;
    }

    internal static bool Apply(BodyPart body,ref float damage)
    {
        var ctx=current;
        if(failed||ctx==null||!ctx.CanDamage||damage<=0)return true;
        var unit = ExposedGroundCrew(body);
        if (unit != null && GetFactor(ctx, unit) is float factor)
        {
            damage *= factor;
            if (factor == 0) return false;
        }
        return true;
    }

    private static float? GetFactor(Context ctx, Soldier unit)
    {
        if (!ctx.Crew.TryGetValue(unit.Pointer, out float factor))
        {
            factor = Calculate(ctx, unit) ?? -1f;
            ctx.Crew.Add(unit.Pointer, factor);
        }
        return factor >= 0 ? factor : null;
    }

    private static float? Calculate(Context ctx,Soldier unit)
    {
        float distanceSquared = (unit.transform.position - ctx.Origin).sqrMagnitude;
        if (!GroundCrewBlastPolicy.InRange(distanceSquared, ctx.Radius, ctx.OuterRadius)) return 0;

        var animator=unit.m_Animator;
        // Do not substitute an upright box for a kneeling/exposed gunner.
        if(animator==null||!animator.isInitialized||!animator.isHuman)return null;
        var head=animator.GetBoneTransform(HumanBodyBones.Head);
        var chest=animator.GetBoneTransform(HumanBodyBones.Chest);
        var hips=animator.GetBoneTransform(HumanBodyBones.Hips);
        if(head==null||chest==null||hips==null)return null;
        ctx.Points[0]=head.position;
        ctx.Points[1]=chest.position;
        ctx.Points[2]=hips.position;
        var left=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        var right=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        var leftLeg=animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        var rightLeg=animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        ctx.Points[3]=left!=null?left.position:chest.position-chest.right*.15f;
        ctx.Points[4]=right!=null?right.position:chest.position+chest.right*.15f;
        ctx.Points[5]=leftLeg!=null?leftLeg.position:hips.position;
        ctx.Points[6]=rightLeg!=null?rightLeg.position:hips.position;
        bool covered = false, gap = false;
        float maxThickness = 0;
        foreach(var target in ctx.Points)
        {
            var delta=target-ctx.Origin;float length=delta.magnitude;
            if(!float.IsFinite(length))continue;
            if(length<.002f){gap=true;continue;}
            bool blocked=false;
            var direction=delta/length;
            // Reverse cast also finds the exit when the explosion origin lies
            // inside a collider, and catches single-sided vehicle mesh backs.
            if(!Trace(ctx,ctx.Origin,direction,length,ref blocked,ref maxThickness) ||
               !Trace(ctx,target,-direction,length,ref blocked,ref maxThickness))return null;
            // Both directions describe one path. A clear reverse cast alone
            // does not open a gap in a single-sided sheet.
            covered |= blocked;
            gap |= !blocked;
        }
        if (!covered) return null;
        return GroundCrewBlastPolicy.Factor(covered, gap, ctx.Penetration, maxThickness,
            distanceSquared, ctx.Radius, ctx.OuterRadius);
    }
    private static bool Trace(Context ctx,Vector3 origin,Vector3 direction,float length,ref bool covered,ref float maxThickness)
    {
        var hits=ctx.Hits??=new Il2CppStructArray<RaycastHit>(64);
        int mask=Physics.DefaultRaycastLayers | (int)ResourcesManager.bulletMask;
        var ray=new Ray(origin,direction);
        int count=Physics.RaycastNonAlloc(ray,hits,length,mask,QueryTriggerInteraction.Ignore);
        while(count>=hits.Length && hits.Length<1024)
        {
            ctx.Hits=hits=new Il2CppStructArray<RaycastHit>(hits.Length*2);
            count=Physics.RaycastNonAlloc(ray,hits,length,mask,QueryTriggerInteraction.Ignore);
        }
        if(count>=hits.Length)
        {
            if(!overflowReported)
            {
                overflowReported=true;
                Compatibility.Report("GroundCrewBlast","Ground crew ray buffer","INCOMPLETE","1024 hits; native damage retained for affected occupant; further warnings suppressed");
            }
            return false;
        }
        for(int i=0;i<count;i++)
        {
            var collider=hits[i].collider;if(collider==null)continue;
            if(!ctx.Barriers.TryGetValue(collider.Pointer,out var barrier))
            {
                bool ignore=collider.GetComponentInParent<Soldier>()!=null;
                var armor=ignore?null:collider.GetComponentInParent<VehicleDamagablePart>();
                barrier=new(ignore||armor==null,armor!=null?Mathf.Max(0,armor.armorThickness):0);
                ctx.Barriers.Add(collider.Pointer,barrier);
            }
            if(barrier.Ignore)continue;
            covered=true;
            maxThickness=Mathf.Max(maxThickness,barrier.Thickness);
        }
        return true;
    }
}

[HarmonyPatch(typeof(Explosion),nameof(Explosion.CreateExplosion))]
internal static class GroundCrewBlastEvent
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(Vector3 __0,float __2,float __3,bool __7,out GroundCrewBlast.Context? __state)
    {
        __state=null;
        try{__state=GroundCrewBlast.Begin(__0,__2,__7,__3);}catch(Exception e){GroundCrewBlast.Fail(e);}
    }
    private static Exception? Finalizer(Exception? __exception,GroundCrewBlast.Context? __state)
    {GroundCrewBlast.End(__state);return __exception;}
}

[HarmonyPatch(typeof(Explosion), "HitSoldierPart")]
internal static class GroundCrewBlastVisibility
{
    private static bool Prefix(ImpactSpecifier __3, ref bool __result)
    {
        try
        {
            if (GroundCrewBlast.CoverVisibility(__3) is not bool visible) return true;
            __result = visible;
            return false;
        }
        catch (Exception e) { GroundCrewBlast.Fail(e); return true; }
    }
}

[HarmonyPatch(typeof(BodyPart),nameof(BodyPart.TryDamageWithExplosion))]
internal static class GroundCrewBlastDamage
{
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(BodyPart __instance,ref float __1)
    {
        try{return GroundCrewBlast.Apply(__instance,ref __1);}
        catch(Exception e){GroundCrewBlast.Fail(e);return true;}
    }
}
