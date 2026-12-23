using System.Runtime.CompilerServices;
using UnityEngine;
using AiAccuracyMode=SoldierAI.AiAccuracyMode;

namespace ERRFO;

internal static class GroundCombatAccuracy
{
    internal sealed class GunState
    {
        internal int Shots,TargetSeed;
        internal IntPtr Target,Gunner;
        internal Vehicle? TargetView;
        internal readonly TurretGun Mount;
        internal GunState(TurretGun mount){Mount=mount;}
    }
    internal sealed class VehicleState
    {
        internal readonly Vehicle Vehicle;
        internal readonly int Seed;
        internal readonly IntPtr Pointer;
        internal readonly Dictionary<IntPtr,GunState> Guns=new();
        internal bool HasBonus;
        internal Vector3 Anchor;
        internal VehicleState(Vehicle v){Vehicle=v;Seed=v.randomSeed;Pointer=v.Pointer;Anchor=v.transform.position;}
    }
    internal struct ShotScope
    {
        internal TurretGun? Gun;
        internal TurretWeapon? Weapon;
        internal VehicleState? Vehicle;
        internal GunState? Pending;
        internal IntPtr Target;
        internal int TargetSeed;
    }
    [ThreadStatic] internal static ShotScope Current;
    private static readonly Dictionary<IntPtr,VehicleState> states=new();
    internal static bool Ready {get;private set;}
    internal static void Initialize()
    {
        foreach(var hook in new[]{nameof(GroundCombatShotPatch),nameof(GroundCombatAccuracyPatch),nameof(GroundCombatVehicleDestroyPatch),nameof(GroundCombatMotionPatch)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException(hook);
        GroundCombatAI.LoadLayouts();Ready=true;
        Compatibility.Report("GroundCombatAccuracy","startup","APPLIED","stationary mounted and fixed ground guns against the same visible armored target: AI base spread x0.96 per autocannon shot or x0.85 per cannon shot; movement or target change/loss resets; stabilizer movement increment x0.7");
    }
    internal static void Shutdown(){Ready=false;states.Clear();Current=default;}
    internal static void Forget(IntPtr pointer)=>states.Remove(pointer);
    private static void Fail(Exception error)
    {Shutdown();Compatibility.Error("GroundCombatAccuracy","runtime;native accuracy restored",error);}
    private static bool Stopped(Vehicle vehicle, float speed)
    {
        if (!float.IsFinite(speed) || Math.Abs(speed) > .05f) return false;
        var body = (vehicle as MovableVehicle ?? GroundMotion.FindVehicle(vehicle)?.Vehicle ?? vehicle.TryCast<MovableVehicle>())?.rb;
        return body == null || (body.velocity.sqrMagnitude <= .0025f && body.angularVelocity.sqrMagnitude <= .0001f);
    }
    private static void Reset(VehicleState s)
    {foreach(var gun in s.Guns.Values)gun.Shots=0;s.HasBonus=false;s.Anchor=s.Vehicle.transform.position;}
    internal static void Observe(Vehicle vehicle)
    {
        if(!Ready||!states.TryGetValue(vehicle.Pointer,out var s))return;
        try{ObserveCore(s);}catch(Exception e){Fail(e);}
    }
    internal static void ObserveById(IntPtr id)
    {
        if(!Ready||!states.TryGetValue(id,out var s))return;
        try{ObserveCore(s);}catch(Exception e){Fail(e);}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ObserveCore(VehicleState s)
    {
        if(s.Vehicle==null||s.Seed!=s.Vehicle.randomSeed){states.Remove(s.Pointer);return;}
        if(s.HasBonus&&(!Stopped(s.Vehicle,s.Vehicle.GetCurrentSpeed())
            ||(s.Vehicle.transform.position-s.Anchor).sqrMagnitude>.0004f))Reset(s);
        if(s.HasBonus)
        {
            bool any=false;
            foreach(var gun in s.Guns.Values){RefreshTarget(gun);any|=gun.Shots>0;}
            s.HasBonus=any;
        }
    }
    private static bool RefreshTarget(GunState gun)
    {
        // Reuse native hostile/visible selection; no scans or new visibility rays.
        var target=NativeVehicleViews.Current(gun.Mount?.autoPilot,gun.TargetView);
        bool valid=target!=null&&target.Pointer!=gun.Mount?.rootVehicle?.Pointer&&target.life>0&&!target.IsDisabled()
            &&GroundCombatAI.Kind(target) is "tracked" or "halftrack" or "armoured_wheeled";
        gun.TargetView=valid?target:null;
        IntPtr pointer=valid?target!.Pointer:IntPtr.Zero;
        int seed=valid?target!.randomSeed:0;
        if(pointer!=gun.Target||seed!=gun.TargetSeed){gun.Shots=0;gun.Target=pointer;gun.TargetSeed=seed;}
        return valid;
    }
    internal static float MountedBase(AiAccuracyMode mode,float setting) => mode switch
    {
        AiAccuracyMode.mg => RoofFirePolicy.NativeBase(setting),
        AiAccuracyMode.spa => GroundCombatPolicy.InterpolateAccuracy(setting, 1.2f, .3f, .15f),
        AiAccuracyMode.cannon => GroundCombatPolicy.InterpolateAccuracy(setting, 2f, .4f, .2f),
        _ => 0f
    };
    internal static void Apply(Soldier soldier,AiAccuracyMode mode,ref float result)
    {
        if(!Ready)return;
        try{ApplyCore(soldier,mode,ref result);}catch(Exception e){Fail(e);}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ApplyCore(Soldier soldier,AiAccuracyMode mode,ref float result)
    {
        var gun=Current.Gun;
        if(gun==null||soldier==null||soldier.IsPlayer()||!float.IsFinite(result))return;
        bool rapid=mode==AiAccuracyMode.mg;
        if(!rapid&&mode!=AiAccuracyMode.cannon&&mode!=AiAccuracyMode.spa)return;
        var v = gun.rootVehicle ?? gun.GetRootVehicle();
        if (v == null || soldier.GetCurrentVehicle()?.Pointer != v.Pointer) return;
        var wheeled = GroundMotion.Wheels(v);
        if (wheeled == null && !v.IsStatic()) return;
        float ms=v.GetCurrentSpeed();if(!float.IsFinite(ms))return;
        Observe(v);if(!Ready)return;
        float reduction=0;
        // A TurretGun is a physical elevation mount. Its weapon choices include
        // the main gun and its coax; independent hull/roof mounts do not match.
        if(wheeled != null && GroundCombatAI.Kind(v) == "tracked" && ShermanStabilizer.Find(gun) is {Enabled:true})
        {
            float suppression=soldier.GetSuppressionMultiplier();
            if (float.IsFinite(suppression)) reduction=GroundCombatPolicy.MovementReduction(ms,suppression,rapid);
        }

        var weapon = Current.Weapon ?? gun.selectedWeapon;
        var round = weapon?.BulletData;
        if (weapon != null && round != null && round.caliber >= 20
            && round.shellType != ShellType.Rocket && round.shellType != ShellType.Fire
            && !(weapon.data?.name.Contains("rocket", StringComparison.OrdinalIgnoreCase) ?? false)
            && Stopped(v, ms) && MatchData.Difficulty is {} difficulty)
        {
            float setting = difficulty.aiAccuracyMultiplierStatic;
            if (!float.IsFinite(setting)) return;
            if(!states.TryGetValue(v.Pointer,out var s)||s.Seed!=v.randomSeed)states[v.Pointer]=s=new(v);
            if(!s.Guns.TryGetValue(weapon.Pointer,out var g))s.Guns[weapon.Pointer]=g=new(gun);
            if (g.Gunner != soldier.Pointer)
            {
                g.Shots = 0;
                g.Gunner = soldier.Pointer;
            }
            if(RefreshTarget(g))
            {
                Current.Vehicle=s;Current.Pending=g;
                Current.Target=g.Target;Current.TargetSeed=g.TargetSeed;
                float basis = MountedBase(mode,setting);
                reduction += GroundCombatPolicy.RepeatShotReduction(basis, g.Shots, rapid);
            }
        }
        result=Math.Max(0,result-reduction);
    }
    internal static void EndShot()
    {
        if(!Ready||Current.Pending is not {} gun||Current.Vehicle is not {} s)return;
        try{EndShotCore(s,gun);}catch(Exception e){Fail(e);}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void EndShotCore(VehicleState s,GunState gun)
    {
        if(!states.TryGetValue(s.Vehicle.Pointer,out var registered)||!ReferenceEquals(registered,s))return;
        ObserveCore(s);
        if(s.Seed!=s.Vehicle.randomSeed||!Stopped(s.Vehicle,s.Vehicle.GetCurrentSpeed()))return;
        if(!RefreshTarget(gun)||gun.Target!=Current.Target||gun.TargetSeed!=Current.TargetSeed)return;
        if(!s.HasBonus)s.Anchor=s.Vehicle.transform.position;
        if(gun.Shots<int.MaxValue)gun.Shots++;
        s.HasBonus=true;
    }
}
