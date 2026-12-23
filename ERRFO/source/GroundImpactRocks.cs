using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime;
using System.Reflection;
using UnityEngine;

namespace ERRFO;

// Stock ground impacts stay in their original pool. Only the private copy
// has its two rock emitters and vertical dust emitter deactivated.
internal static class AircraftMgGroundImpact
{
    internal const string Stock = "ImpactFX",Id = "errfo_air_mg_ground_impact";
    [ThreadStatic] internal static TurretGun? MountedGun;
    [ThreadStatic] internal static (BulletInstance? Bullet,AirImpactSource Source) Delayed;
    [ThreadStatic] internal static bool Replay;
    private static GameObject? holder,template;
    private static bool loading,ready,failed;
    private static int generation;

    private static readonly DistantImpactWindow distant=new();
    private static bool retainAll;
    private static void KeepEffects(Exception e)
    {
        if(retainAll)return;
        retainAll=true;
        Plugin.Logger.LogWarning("Aircraft effects retained: "+e.Message);
    }

    internal static AirImpactSource Source(BulletInstance bullet,Soldier? shooter,bool manual=false)
    {
        AirImpactSource origin=default;
        try
        {
            var parent=State.Impact;
            var dispatch=P51Volley.CurrentDispatch;
            var gun=MountedGun??dispatch?.Gun;
            if(parent!=null && parent.Air.LaunchPlane!=IntPtr.Zero && parent.Shooter==(shooter?.Pointer??IntPtr.Zero)
                && parent.Data==bullet.bulletData?.Pointer)return parent.Air;
            // A manually operated seat may not have a volley registration.
            // Resolve once at launch, never from a later occupant of that seat.
            Vehicle? plane=null;
            if(gun is not null)
            {
                if(dispatch!=null && dispatch.Gun.Pointer==gun.Pointer && dispatch.Vehicle!=null)
                {
                    if(!dispatch.OnPlane)return default;
                    plane=dispatch.Vehicle;
                }
                else
                {
                    var root=gun.rootVehicle??gun.GetRootVehicle();
                    if(root!=null)
                    {
                        plane=NativeVehicleViews.As<VehiclePlane>(root);
                        if(plane==null)return default;
                    }
                }
            }
            if(plane==null && (manual || gun is not null) && AircraftSelfDamage.Occupied(shooter) is {} seat)
                plane=NativeVehicleViews.As<VehiclePlane>(seat);
            if(plane==null)return default;
            origin=new AirImpactSource{LaunchPlane=plane.Pointer};
            if(retainAll || bullet.bulletData is not {} data)return origin;
            var caliber=data.caliber;
            if(!(caliber>0 && caliber<=23))return origin;
            // Check the aircraft's driver, including shots from AI-operated seats.
            var player=PlayerController.currentController?.ControlledCharacter;
            bool own=player!=null && player.GetCurrentVehicle()?.Pointer==plane.Pointer && plane.GetDriver()?.Pointer==player.Pointer;
            return AirImpactSource.For(caliber,own) with { LaunchPlane=origin.LaunchPlane };
        }
        catch(Exception e){KeepEffects(e);return origin;}
    }

    internal static AirImpactSource CurrentSource()
    {
        // Native fuse/explosion visuals may be dispatched after OnHit returns.
        var impact=State.Impact;
        var bullet=AircraftSelfDamage.Projectile;
        if(bullet is null)return impact?.Air??default;
        if(ReferenceEquals(Delayed.Bullet,bullet))return Delayed.Source;
        var id=ProjectileFrameRead.Id(bullet);
        if(impact!=null && impact.Bullet==id)return impact.Air;
        return State.Shots.Source(id,ProjectileFrameRead.TimeOf(bullet));
    }

    internal static bool ShouldPlay(Vector3 point,ref string effect,bool water,bool explosion,string bundle)
    {
        if(Replay){Replay=false;return true;}
        if(retainAll)return true;
        try
        {
            var source=CurrentSource();
            if(!source.Limit)return true;
            if(source.Light && !water && !explosion && bundle=="er2fxs" &&
               string.Equals(effect,Stock,StringComparison.OrdinalIgnoreCase))
            {
                if(!ready)Warm();
                if(ready)effect=Id;
            }
            var player=PlayerController.currentController?.ControlledCharacter;
            if(player==null)return true;
            var eye=player.transform.position;
            float x=eye.x-point.x,y=eye.y-point.y,z=eye.z-point.z;
            if(!DistantImpactWindow.Distant(x*x+y*y+z*z))return true;
            return distant.Admit(bundle,effect,water,explosion,point.x,point.y,point.z,Time.unscaledTimeAsDouble);
        }
        catch(Exception e){KeepEffects(e);return true;}
    }

    internal static void Warm()
    {
        if (ready || loading || failed || ResourcesManager.instance == null) return;
        loading = true;
        int ticket = generation;
        try
        {
            if (PrefabPool.HasPrefabPool(Stock))
            {
                var existing = PrefabPool.GetPrefabPool(Stock);
                if (existing.HasReference) { Loaded(ticket, existing.prefab_reference); return; }
            }
            var callback = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<GameObject>>(
                (Action<GameObject>)(donor => Loaded(ticket, donor)));
            ResourcesManager.instance.StartCoroutine(PrefabPool.GetPrefabReferenceAsync(Stock, callback, "er2fxs", null!));
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Loaded(int ticket, GameObject donor)
    {
        if (ticket != generation) return;
        try
        {
            if (donor == null || PrefabPool.HasPrefabPool(Id)) throw new InvalidOperationException("Missing donor or occupied private pool ID");
            holder = new GameObject(Id + "_holder");
            holder.SetActive(false);
            holder.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(holder);
            template = UnityEngine.Object.Instantiate(donor, holder.transform, false);
            template.name = Id;
            Configure(template.transform);
            template.SetActive(true);
            PrefabPool.AddPrefabReferenceToPool(Id, template);
            var pool = PrefabPool.GetPrefabPool(Id);
            if (pool.prefab_reference?.Pointer != template.Pointer) throw new InvalidOperationException("Private pool reference mismatch");
            pool.IsPinned = true;
            ready = true;
            loading = false;
        }
        catch (Exception e) { Fail(e); }
    }

    internal static void Configure(Transform root)
    {
        var rocks = root.Find("rocks (1)");
        var nested = rocks?.Find("rocks (1)");
        var vertical = root.Find("DustVertical");
        var puff = vertical?.Find("Dust");
        if (rocks == null || nested == null || rocks.childCount != 1 || nested.childCount != 0
            || vertical == null || puff == null || vertical.childCount != 1 || puff.childCount != 0
            || rocks.GetComponent<ParticleSystem>() == null || nested.GetComponent<ParticleSystem>() == null
            || vertical.GetComponent<ParticleSystem>() == null || puff.GetComponent<ParticleSystem>() == null)
            throw new InvalidOperationException("Stock ground impact hierarchy changed");
        // The holder remains inactive throughout construction. No OnEnable,
        // first-frame emission or transform reparent during pool activation.
        puff.SetParent(root, true);
        puff.localScale *= .8f;
        vertical.gameObject.SetActive(false);
        rocks.gameObject.SetActive(false);
    }

    private static void Fail(Exception e)
    {
        Clear();
        failed = true;
        Plugin.Logger.LogWarning("Aircraft MG ground effect unavailable; using stock ImpactFX: " + e.Message);
    }

    internal static void Clear()
    {
        generation++;
        distant.Clear();retainAll=false;
        ready = loading = failed = false;
        if (template != null && PrefabPool.HasPrefabPool(Id))
        {
            var pool = PrefabPool.GetPrefabPool(Id);
            if (pool.prefab_reference?.Pointer == template.Pointer)
            { pool.CleanupAllNow(); PrefabPool.prop_prefab_cache.Remove(Id); }
        }
        if (holder != null) UnityEngine.Object.Destroy(holder);
        holder = template = null;
    }
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Shoot))]
internal static class MountedShotOrigin
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(TurretGun __instance, out TurretGun? __state)
    {
        __state = AircraftMgGroundImpact.MountedGun;
        AircraftMgGroundImpact.MountedGun = __instance;
    }
    private static void Finalizer(TurretGun? __state) => AircraftMgGroundImpact.MountedGun = __state;
}

[HarmonyPatch(typeof(PrefabPool), nameof(PrefabPool.Clear))]
internal static class AircraftMgImpactPoolClear
{
    private static void Prefix() => AircraftMgGroundImpact.Clear();
}

// Stock cyclic bursts resume outside TurretGun.Shoot. Bind only during each
// MoveNext; retaining the last gun between yields would tag unrelated shots.
[HarmonyPatch]
internal static class CyclicShotOrigin
{
    private static PropertyInfo owner=null!;
    private static bool failed;
    private static MethodBase TargetMethod()
    {
        var t=typeof(TurretGun).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
            .Single(t=>t.Name.StartsWith("_ShootCycled_d__",StringComparison.Ordinal));
        owner=AccessTools.Property(t,"__4__this")??throw new MissingMemberException(t.Name,"__4__this");
        if(owner.PropertyType!=typeof(TurretGun)||!owner.CanRead)throw new InvalidDataException(t.Name);
        return AccessTools.Method(t,"MoveNext",Type.EmptyTypes)??throw new MissingMethodException(t.Name,"MoveNext");
    }
    private static void Prefix(Il2CppSystem.Object __instance,out TurretGun? __state)
    {
        __state=AircraftMgGroundImpact.MountedGun;
        if(failed)return;
        try{AircraftMgGroundImpact.MountedGun=(TurretGun?)owner.GetValue(__instance);}
        catch(Exception e)
        {
            failed=true;
            Compatibility.Error(nameof(CyclicShotOrigin),"cyclic FX origin",e);
        }
    }
    private static void Finalizer(TurretGun? __state)=>AircraftMgGroundImpact.MountedGun=__state;
}

