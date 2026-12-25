using ROInput;

using BepInEx;

using BepInEx.Logging;

using BepInEx.Unity.IL2CPP;

using Corvostudio.Weapons;

using HarmonyLib;

using Il2CppInterop.Runtime;

using Il2CppInterop.Runtime.InteropTypes.Arrays;

using UnityEngine;



namespace ERRFO;



    [BepInPlugin(Id, "RO", "1.34.0")]

    [BepInDependency("local.er2.rocktraversal", BepInDependency.DependencyFlags.SoftDependency)]

    [BepInDependency("rockfix", BepInDependency.DependencyFlags.SoftDependency)]

public sealed class Plugin : BasePlugin

{

    public const string Id = ModConfiguration.Id;

    internal static ManualLogSource Logger = null!;

    private Harmony? mainHarmony;

    public override void Load()

    {

        Logger = Log;

        var settings = ModConfiguration.Load(Paths.ConfigPath, message => Log.LogWarning(message));

        var harmony = mainHarmony = new Harmony(Id);

        try

        {

            Compatibility.Begin();
            SoundOverride.Enabled=settings.SoundOverride;
            if(settings.SoundOverride)Compatibility.Run("SoundOverride",()=>{},SoundOverride.Clear);
            Log.LogInfo("RO SoundOverride = "+settings.SoundOverride);

            WorkshopAiIsolation.Configure(settings.IsolateWorkshopAI);

            Compatibility.Run("NativeNameReads",NativeNameReads.Initialize,NativeNameReads.Clear);
            NativeVehicleViews.Initialize();

            Compatibility.Run("GroundHandling", GroundHandling.Initialize, GroundHandling.Clear);

            CoverOrderSettings.Initialize();
            HullMgRangeSettings.Initialize();
            DebrisSettings.Initialize();

            Compatibility.Run("RockContactCompatibility",RockContactCompatibility.Initialize,RockContactCompatibility.Shutdown);

            Compatibility.Run("HotNativeHooks",HotNativeHooks.Initialize,HotNativeHooks.Shutdown);

            Compatibility.Install(harmony,typeof(Plugin).Assembly);

            Compatibility.Run("LocalizationIndex",()=>LocalizationIndex.Initialize(harmony),LocalizationIndex.Shutdown);

            Compatibility.Run("GroundMuzzleCalibration", GroundMuzzleCalibration.Initialize, GroundMuzzleCalibration.Clear);

            Compatibility.Run("StuartBowLimits", StuartBowLimits.Initialize, StuartBowLimits.Clear);

            Compatibility.Run("GroundRideBalance", GroundRideBalance.Initialize, GroundRideBalance.Clear);

            Compatibility.Run("GroundAaRecoil", GroundAaRecoil.Initialize, GroundAaRecoil.Clear);

            Compatibility.Run("MixedAaSight", MixedAaSight.Initialize, MixedAaSight.Clear);

            Compatibility.Run("GroundArmorQueryBatch",GroundArmorQueryBatch.Initialize);

            Compatibility.Run("ArmorMotionBatch",ArmorMotionBatch.Initialize,ArmorMotionBatch.Shutdown);
            TrackQueryProxy.EnsureQueryLayer();

            Compatibility.Run("GroundArmorIndicator",GroundArmorIndicator.Initialize,GroundArmorIndicator.Clear);

            Log.LogInfo("GROUND PHYSICS: native distant simplified driving restored for all vehicles, including skirted Panzer IV; no full-wheel-physics distance override.");

            Log.LogInfo("TRACK IMPACT: reduced fitted belt/wheel/suspension queries retained; pure AP downstream cost=5mm; end-wheel direct damage=x2; one damage event per side; independent wheel layers and added half-track damage owners remain excluded.");

            var damageHooks=new[]{typeof(CalculatePatch),typeof(FlightPatch),typeof(HitPatch),typeof(DirectDamagePatch)};

            if(damageHooks.Any(t=>!Compatibility.HasHook(t.Name)))

            {

                foreach(var type in damageHooks)Compatibility.Cleanup("core-damage",()=>Compatibility.RollbackClass(harmony,type));

                Compatibility.Report("CoreDamage","hooks","DEPENDENCY_BLOCKED","required damage hook missing; native damage retained");

            }

            Compatibility.Run("UsVehicleCrew",UsVehicleCrew.Initialize,UsVehicleCrew.Clear);

            Compatibility.Run("InfantryAmmo",InfantryAmmo.Initialize,InfantryAmmo.Clear);

            Compatibility.Run("ThrowableData",ThrowableData.Initialize,ThrowableData.Shutdown);

            Compatibility.Run("PlaneBombData",PlaneBombData.Initialize,PlaneBombData.Shutdown);

            Compatibility.Run("InfantryMachineGunners",()=>{},InfantryMachineGunners.Clear);

            Compatibility.Run("LightMachineGunAmmoShare",LightMachineGunAmmoShare.Initialize,LightMachineGunAmmoShare.Clear);

            Compatibility.Run("Type97Isolation",Type97Isolation.Initialize,Type97Isolation.Clear);
            Compatibility.Run("RearSupplyItems",()=>{RearSupplyItems.Patch(harmony);},RearSupplyItems.Clear);

            Compatibility.Run("HowitzerChargeNative",HowitzerCharges.CaptureNative,HowitzerCharges.Shutdown);

            Compatibility.Run("SmallArmsPenetration",()=>{SmallArmsPenetration.Apply();},SmallArmsPenetration.Restore);

            Compatibility.Run("HeavyMachineGunBalance",()=>{HeavyMachineGunBalance.Apply();},HeavyMachineGunBalance.Restore);

            Compatibility.Run("GroundCannonData",()=>{GroundCannonData.Apply();},GroundCannonData.Restore);

            Compatibility.Run("AircraftCannonData",()=>{AircraftCannonData.Apply();},AircraftCannonData.Restore);

            Compatibility.Run("AircraftMuzzleVelocity",()=>{AircraftMuzzleVelocity.Apply();},AircraftMuzzleVelocity.Restore);

            Compatibility.Run("AircraftRocketData",()=>{AircraftRocketData.Apply();},AircraftRocketData.Restore);

            Compatibility.Run("ProjectileRicochetFuse",ProjectileRicochetFuse.Initialize,ProjectileRicochetFuse.Shutdown);

            Compatibility.Run("BesaTracer",()=>{BesaTracer.Initialize();});

            Compatibility.Run("IncendiaryImpactFx",()=>{IncendiaryImpactFx.Initialize();},IncendiaryImpactFx.Shutdown);

            Compatibility.Run("TableFeedPreparation",FinalAmmoTables.PreparePolicies);

            Compatibility.Run("MixedCannonBelt",()=>{MixedCannonBelt.Apply();},MixedCannonBelt.Restore);

            Compatibility.Run("HmgBelt",()=>{HmgBelt.Apply();},HmgBelt.Restore);

            Compatibility.Run("AircraftAmmoBelt",()=>{AircraftAmmoBelt.Apply();},AircraftAmmoBelt.Restore);

            Compatibility.Run("SupportBelt",()=>{SupportBelt.Apply();},SupportBelt.Restore);

            Compatibility.Run("MixedBeltArmorHint",()=>{MixedBeltArmorHint.Initialize();},MixedBeltArmorHint.Shutdown);

            Compatibility.Run("AircraftSourceContracts",AircraftSourceContracts.Initialize,AircraftSourceContracts.Clear);

            Compatibility.Run("AircraftProtection",()=>{AircraftProtection.Initialize();},AircraftExternalArmor.Shutdown);

            Compatibility.Run("AmmoDetailNames",()=>{AmmoDetailNames.Initialize();},AmmoDetailNames.Shutdown);

            Compatibility.Run("ShotgunChanges",()=>{ShotgunChanges.Initialize();},ShotgunChanges.Restore);

            Compatibility.Run("GroundRoofGunnerIK",GroundRoofGunnerPose.Register);

            Compatibility.Run("M4CommanderIK",M4CommanderPose.RegisterIK);

            Compatibility.Run("RearDeckM2",RearDeckGun.RegisterTypes);

            Compatibility.Run("M4RoofGun",()=>AddComponent<M4RoofControls>());

            Compatibility.Run("RoofGunnerAI",RoofGunnerAI.Initialize,RoofGunnerAI.Clear);

            Compatibility.Run("DebrisContactBatch",DebrisContactBatch.Initialize,DebrisContactBatch.Shutdown);

            Compatibility.Run("Mounted machine gun cases",()=>{

                AddComponent<MountedMachineGunCases>();

            },NativeMeshTriangles.Restore);


            if(settings.SoundOverride)Compatibility.Run("DestroyerCrewVoice",()=>{},DestroyerCrewVoice.Clear);

            Compatibility.Run("GroundTurretTraverse", GroundTurretTraverse.Initialize, GroundTurretTraverse.Shutdown);
            Compatibility.Run("ShermanStabilizer",()=>{ShermanStabilizer.Initialize(); AddComponent<ShermanStabilizerRunner>();},ShermanStabilizer.Shutdown);

            Compatibility.Run("MobilityDamage",MobilityDamage.Initialize);

            Compatibility.Run("GroundCookoff",GroundCookoff.Initialize,GroundCookoff.Clear);

            Compatibility.Run("GroundMotion",()=>{GroundMotion.Initialize(); AddComponent<GroundEngineControls>();},GroundMotion.Shutdown);

            Compatibility.Run("GroundEngineStartup",GroundEngineStartup.Initialize,GroundEngineStartup.Clear);

            Compatibility.Run("GroundRepairAI",GroundRepairAI.Initialize,GroundRepairAI.Shutdown);

            Compatibility.Run("GroundDamageHud",GroundDamageHud.Initialize,GroundDamageHud.Shutdown);

            Compatibility.Run("GroundMobilityTrial",GroundMobilityTrial.Initialize,GroundMobilityTrial.Clear);

            Compatibility.Run("GroundAcceleration",GroundAccelerationTrial.Initialize,GroundAccelerationTrial.Clear);

            Compatibility.Run("GroundCombatAI",()=>GroundCombatAI.Initialize(settings.TimedMovementEnabled),GroundCombatAI.Shutdown);

            Compatibility.Run("GroundCombatAccuracy",GroundCombatAccuracy.Initialize,GroundCombatAccuracy.Shutdown);

            Compatibility.Run("GroundCrewBlast",GroundCrewBlast.Initialize);

            Compatibility.Run("GroundVehicleBlast", GroundVehicleBlast.Initialize, GroundVehicleBlast.Shutdown);

            Compatibility.Run("RoofFireControl",RoofFireControl.Initialize,RoofFireControl.Shutdown);

            Compatibility.Run("MachineGunAirAccuracy",MachineGunAirAccuracy.Initialize,MachineGunAirAccuracy.Clear);

            Compatibility.Run("OpenMountTraverse",OpenMountTraverse.Initialize,OpenMountTraverse.Clear);

            Compatibility.Run("NestedTurretTraverse",NestedTurretTraverse.Initialize,NestedTurretTraverse.Clear);

            Compatibility.Run("CommanderControlHint",()=>{CommanderControlHint.Initialize();AddComponent<CommanderControlHintRunner>();},CommanderControlHint.Shutdown);

            Compatibility.Run("ArtilleryDamage",()=>{ArtilleryDamage.Initialize();});

            if(settings.SoundOverride)
            {
                Compatibility.Run("VehicleRicochetAudio",VehicleRicochetAudio.Initialize,VehicleRicochetAudio.Shutdown);
                Compatibility.Run("VehiclePenetrationAudio",VehiclePenetrationAudio.Initialize,VehiclePenetrationAudio.Shutdown);
                Compatibility.Run("SightAdjustmentAudio",SightAdjustmentAudio.Initialize,SightAdjustmentAudio.Shutdown);
                Compatibility.Run("StuartSideAudio",()=>{StuartSideAudio.Initialize();AddComponent<StuartSideAudioRunner>();},StuartSideAudio.Clear);
            }



















            Compatibility.Run("ArtilleryProtection",ArtilleryProtection.Initialize,ArtilleryProtection.Clear);



            Compatibility.Run("DamageDisplay",()=>AddComponent<DamageDisplay>());

            Compatibility.Run("P51Volley",()=>{P51Volley.Initialize(); AddComponent<P51VolleyRunner>();},P51Volley.Shutdown);

            if(settings.SoundOverride)Compatibility.Run("AircraftAudio",()=>{AircraftAudio.Initialize(); AddComponent<AircraftAudioRunner>();},AircraftAudio.Shutdown);

            Compatibility.Run("GroundCampaignPreload",()=>{GroundCampaignPreload.Initialize();GroundCampaignPreload.Attach(AddComponent<PreloadRelease>());},GroundCampaignPreload.Clear);

            Compatibility.Run("AircraftCampaignPreload",()=>{AircraftCampaignPreload.Initialize();});

            Compatibility.Run("AircraftGroundAttack",()=>{AircraftGroundAttack.Initialize();});

            Compatibility.Run("MapGridOverlay",MapGridOverlay.Initialize,MapGridOverlay.Shutdown);

            Compatibility.Run("AmmoTable",AmmoTableEdits.Apply,AmmoTableEdits.Restore);

            Compatibility.Run("GroundCannonLoadouts",GroundCannonLoadouts.Initialize,GroundCannonLoadouts.Clear);

            Compatibility.Run("FinalAmmoTables",FinalAmmoTables.Apply,FinalAmmoTables.Clear);

            Compatibility.Run("ProjectilePassThrough",ProjectilePassThrough.Initialize,ProjectilePassThrough.Shutdown);

            Compatibility.Run("RebuiltBallistics",RebuiltBallistics.Initialize,RebuiltBallistics.Shutdown);

            Compatibility.Run("HowitzerCharges",HowitzerCharges.Initialize,HowitzerCharges.Shutdown);

            Compatibility.Run("AircraftManagedPrewarm",AircraftManagedPrewarm.Initialize);

            Compatibility.Run("WorkshopAiIsolation",WorkshopAiHooks.Install,WorkshopAiHooks.Shutdown);

            Compatibility.Run("ArmorViewer",()=>ERRFOArmorViewer.Plugin.Schedule(this),ERRFOArmorViewer.Plugin.Stop);
            Compatibility.Summary();

        }

        catch (Exception e)

        {

            Compatibility.Cleanup("main-hooks",harmony.UnpatchSelf);

            Compatibility.Shutdown();

            Log.LogError("Unexpected loader failure; independent cleanup attempted: " + e);

        }

    }



    public override bool Unload()

    {

        Compatibility.Cleanup("main-hooks",()=>mainHarmony?.UnpatchSelf());

        Compatibility.Cleanup("AircraftMgGroundImpact", AircraftMgGroundImpact.Clear);

        State.Shots.Reset();
        Compatibility.Shutdown();return base.Unload();

    }



    

    

}



internal sealed class ImpactContext

{

    public ImpactContext? Previous;

    public IntPtr Data,Shooter;

    public int Damage;

    public bool Replace;
    internal AirImpactSource Air;
    internal bool ExplosiveAircraftHit;
    internal IntPtr Bullet;

    // Synchronous OnHit stack only. Never recycle an active parent.
    [ThreadStatic] private static ImpactContext? spare;
    internal static ImpactContext Rent(ImpactContext? previous)
    {
        var item=spare??new ImpactContext();
        spare=null;
        item.Previous=previous;
        return item;
    }
    internal void Return()
    {
        Previous=null;
        Data=Shooter=IntPtr.Zero;
        Damage=0;
        Replace=false;
        Air=default;Bullet=IntPtr.Zero;ExplosiveAircraftHit=false;
        spare=this;
    }

}



internal static class State

{

    [ThreadStatic] internal static ImpactContext? Impact;

    internal static int? LastDamage;

    internal static bool DebugEnabled;

    internal static readonly ShotTracker Shots = new();

    internal static void Observe(BulletInstance b)

    {

        var pointer=ProjectileFrameRead.Id(b);

        float shotTime=ProjectileFrameRead.TimeOf(b);

        if (Shots.Contains(pointer, shotTime)) return;

        var shooter=b.shooter;

        bool player = shooter != null && PlayerController.CharacterIsPlayer(shooter);

        Shots.Observe(pointer, shotTime, player, Impact != null, Time.realtimeSinceStartup, AircraftMgGroundImpact.Source(b,shooter,player),b);

    }

    internal static void Prune() => Shots.Prune(Time.realtimeSinceStartup);

    internal static int CalculateNonFire(BulletInstance b,BulletData data)

    {
        // For a rebuilt MG flight curVelocity already includes drag. Check the
        // live projectile, so shared infantry ammo and native fallbacks keep
        // their original range term.
        float distance = RebuiltBallistics.Motion(b) is { Profile.DragMachineGun: true }
            ? 0f : Vector3.Distance(b.startPosition,b.curPos);
        return DamageFormula.Calculate(data.mass_grains,b.curVelocity.magnitude,distance);
    }

    internal static void Error(Exception e) => Compatibility.Error("Damage/HUD","projectile",e);

}



[HarmonyPatch(typeof(BulletInstance), nameof(BulletInstance.CalculateDamage))]

internal static class CalculatePatch

{

    private static bool Prefix(BulletInstance __instance, ref int __result)

    {

        try

        {

            var ammo=__instance.bulletData;

            if (ammo.IsFire()) return true;

            __result = State.CalculateNonFire(__instance,ammo);

            return false;

        }

        catch (Exception e) { State.Error(e); return true; }

    }

}



[HarmonyPatch(typeof(BulletInstance), nameof(BulletInstance.ProcessFrame))]

internal static class FlightPatch

{

    [HarmonyPriority(Priority.First+200)]

    private static void Prefix(BulletInstance __instance, out ProjectileFrameRead.Scope __state)
    {
        ProjectileFrameRead.Push(out __state);
        ArmorSyncQueries.BeforeProjectileFrame();

        // The native constructor calls ProcessFrame BEFORE appending to activeBullets.

        // Observe here to cover immediate/close-range impacts as well as all launch paths.

        try { ProjectileFrameRead.Read(__instance); State.Observe(__instance); }

        catch (Exception e) { State.Error(e); }

    }

    private static void Postfix(BulletInstance __instance, bool __result)

    {

        if (__result) State.Shots.Forget(ProjectileFrameRead.Id(__instance));
    }

    private static Exception? Finalizer(Exception? __exception, ProjectileFrameRead.Scope __state)
    {
        if(__state.Entered&&__exception!=null&&ProjectileFrameRead.Active is {} active)
            State.Shots.ReleaseView(ProjectileFrameRead.Id(active),ProjectileFrameRead.TimeOf(active));
        ProjectileFrameRead.Pop(__state);
        return __exception;

    }

}



[HarmonyPatch(typeof(BulletInstance), nameof(BulletInstance.OnHit))]

internal static class HitPatch

{

    private static void Prefix(BulletInstance __instance, RaycastHit __3, out ImpactContext __state)

    {

        __state = ImpactContext.Rent(State.Impact);

        State.Impact = __state;

        try

        {

            var pointer=ProjectileFrameRead.Id(__instance);

            float shotTime=ProjectileFrameRead.TimeOf(__instance);

            __state.Bullet=pointer;
            __state.Air=State.Shots.Source(pointer,shotTime);

            var ammo=__instance.bulletData;
            __state.ExplosiveAircraftHit=__state.Air.LaunchPlane!=IntPtr.Zero
                && ammo.behaviour==BulletBehaviour.ExplodeOnImpact;

            bool fire=ammo.IsFire();

            __state.Damage=fire?__instance.CalculateDamage():State.CalculateNonFire(__instance,ammo);

            __state.Data=(fire?__instance.bulletData:ammo).Pointer;

            __state.Shooter=__instance.shooter?.Pointer??IntPtr.Zero;

            __state.Replace=fire?!__instance.bulletData.IsFire():true;

            // OnHit is entered for terrain, vehicles, props and bodies, before target-specific branches.

            if (State.Shots.TakeFirstHit(pointer,fire?__instance.shootTime:shotTime)) State.LastDamage = __state.Damage;

        }

        catch (Exception e) { State.Error(e); }

    }

    private static Exception? Finalizer(Exception? __exception, ImpactContext __state)

    {

        if (__state is not null && ReferenceEquals(State.Impact,__state))
        {
            State.Impact = __state.Previous;
            __state.Return();
        }

        return __exception;

    }

}







[HarmonyPatch(typeof(Bullet), nameof(Bullet.BulletDamage))]

internal static class DirectDamagePatch

{

    private static void Prefix(BulletData bulletData, Soldier shooter, ref int damage)

    {

        var context = State.Impact;

        if (context?.Replace == true && bulletData != null && context.Data == bulletData.Pointer

            && context.Shooter == (shooter?.Pointer ?? IntPtr.Zero)) damage = context.Damage;

    }

}



public sealed class DamageDisplay : MonoBehaviour

{

    public DamageDisplay(IntPtr pointer) : base(pointer) { }


    private bool f1Down;

    private float nextPrune;

    private GUIStyle? style;

    private bool uiFailed;

    private readonly Il2CppStructArray<Vector3> corners = new(4);



    private void Update()

    {

        bool pressed = ShortcutKeys.Held(0x70);

        if (Application.isFocused && pressed && !f1Down && ShortcutKeys.DamageModifiers)

        {

            State.DebugEnabled = !State.DebugEnabled;

        }

        f1Down = pressed;

        if (Time.realtimeSinceStartup > nextPrune) { nextPrune = Time.realtimeSinceStartup + 5; State.Prune(); }

    }



    private void OnGUI()

    {

        if (!State.DebugEnabled || uiFailed) return;

        try { DrawDamage(); }

        catch (Exception e)

        {

            uiFailed = true;

            Compatibility.Report("DamageDisplay", "OnGUI", "ERROR_DISABLED", CompatibilityLedger.Describe(e) + "; HUD only; no frame retries; damage rules continue");

        }

    }



    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]

    private void DrawDamage()

    {

        float x = Screen.width * 0.025f,y = Screen.height * 0.50f;

        var panel = PlayerGUI.instance?.squadGUI_Panel;

        if (panel != null && panel.gameObject.activeInHierarchy)

        {

            var rect = panel.TryCast<RectTransform>();

            var canvas = panel.GetComponentInParent<Canvas>();

            if (rect != null)

            {

                rect.GetWorldCorners(corners);

                var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

                var topLeft = RectTransformUtility.WorldToScreenPoint(camera, corners[1]);

                x = topLeft.x;

                y = Screen.height - topLeft.y - 36 * Math.Max(0.75f, Screen.height / 1080f);

            }

        }

        float scale = Math.Max(0.75f, Screen.height / 1080f);

        style ??= OverlayGui.LabelStyle();

        style.fontSize = (int)(24 * scale);

        style.fontStyle = FontStyle.Bold;

        string text = State.LastDamage?.ToString() ?? "--";

        var box = new Rect(Math.Clamp(x, 4, Screen.width - 100 * scale), Math.Clamp(y, 4, Screen.height - 40 * scale), 100 * scale, 34 * scale);

        style.normal.textColor = Color.black;

        GUI.Label(new Rect(box.x + 2, box.y + 2, box.width, box.height), text, style);

        style.normal.textColor = Color.yellow;

        GUI.Label(box, text, style);

    }

}





















