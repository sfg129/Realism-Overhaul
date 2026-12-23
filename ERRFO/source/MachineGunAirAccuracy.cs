using HarmonyLib;

namespace ERRFO;

// AI accuracy only. Pilot lead is handled by AircraftGroundAttack.
internal static class MachineGunAirAccuracy
{
    private static bool failed,enabled;
    private static readonly HashSet<IntPtr> antiTank=new();
    internal static void Initialize()
    {
        foreach(string hook in new[]{nameof(GroundCombatShotPatch),nameof(GroundCombatAccuracyPatch)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("MG aircraft accuracy dependency: "+hook);
        foreach(string id in new[]{"12mm","792x107mm","145x114mm_rus","cal55_boys"})
            if(OptionalAmmoDefinitions.TryGet(id,"MG aircraft accuracy exclusions",out var round))antiTank.Add(round.Pointer);
        enabled=true;
        Compatibility.Report("AircraftRearAccuracy","startup","APPLIED","pilot AI base error reduction air 100%, ground 55.56%; defensive MG unchanged; G3M retains 0.60 of 1.35 at default setting; additive error retained");
        Compatibility.Report("MachineGunAirAccuracy","startup","APPLIED","native aircraft lead;AI base error x0.5 except mounts already using the heavy roof MG accuracy factor;native suppression/movement/weapon spread retained");
    }
    private static readonly Dictionary<IntPtr,bool> ammunition=new();
    internal static void Accuracy(Soldier user,SoldierAI.AiAccuracyMode mode,ref float result)
    {
        if(!enabled||failed||user==null||user.IsPlayer()||!float.IsFinite(result))return;
        try
        {
            var difficulty=MatchData.Difficulty;if(difficulty==null)return;
            var gun=GroundCombatAccuracy.Current.Gun;
            float basis;
            if(gun!=null)
            {
                if(AircraftRearAccuracy.Apply(gun,mode,difficulty.aiAccuracyMultiplierStatic,ref result))return;
                var target=gun.autoPilot?.CurrentVisibleTarget??user.CurrentVisibleTarget;
                if(mode!=SoldierAI.AiAccuracyMode.mg||target?.TryCast<VehiclePlane>()==null)return;
                // Combined stations can fire a cannon and MG through the same mount.
                // Classify the actual shot, not the UI's selected weapon.
                var weapon=GroundCombatAccuracy.Current.Weapon??gun.selectedWeapon;
                if(!Round(weapon?.BulletData))return;
                // Exclude only shots receiving the heavy roof MG accuracy factor.
                // Small-caliber roof MGs retain the general anti-air rule.
                if(RoofFireControl.UsesModifiedAccuracy(gun,weapon))return;
                basis=RoofFirePolicy.NativeBase(difficulty.aiAccuracyMultiplierStatic);
            }
            else
            {
                if(mode!=SoldierAI.AiAccuracyMode.infantry||!user.hasMg
                    ||user.CurrentVisibleTarget?.TryCast<VehiclePlane>()==null||!Round(user.GetHeldGun(0)?.GetBulletData()))return;
                basis=RoofFirePolicy.NativeBase(difficulty.aiAccuracyMultiplier)*(user.isMarksMan?.65f:1f);
            }
            // Reduce only base AI error. Suppression, motion, unaimed fire,
            // the weapon's own dispersion remain separate.
            if(float.IsFinite(basis))result=Math.Max(0,result-basis*.5f);
        }
        catch(Exception e){failed=true;Compatibility.Error("MachineGunAirAccuracy","AI air accuracy;native retained",e);}
    }
    private static bool Round(BulletData? data)
    {
        if(data==null)return false;
        if(ammunition.TryGetValue(data.Pointer,out bool value))return value;
        return ammunition[data.Pointer]=data.caliber>0&&data.caliber<20&&!antiTank.Contains(AircraftMuzzleVelocity.SourcePointer(data.Pointer));
    }
    internal static void Clear(){enabled=false;antiTank.Clear();ammunition.Clear();failed=false;}
}
