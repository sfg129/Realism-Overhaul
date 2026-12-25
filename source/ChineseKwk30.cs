using UnityEngine;
namespace ERRFO;

internal static class ChineseKwk30
{
    internal const string Weapon="TWD_ammo_20mm_flak";
    private static bool attempted;
    private static AudioClip? near,far;
    internal static void Apply(TurretWeapon weapon,TurretWeaponData copy)
    {
        // Native KwK30 differs from Flak38 in supply, cadence, spread, reload
        // and single-shot audio. The supply conversion is owned by OrdnanceSupply.
        copy.name=Weapon;copy.roundPerMinute=280;copy.dispersionAngle=.08f;copy.reloadTime=3;
        weapon.roundPerMinute=280;weapon.dispersionAngle=.08f;weapon.reloadTime=3;
        if(!SoundOverride.Enabled)return;
        if(!attempted)
        {
            attempted=true;
            try
            {
                const string donor="assets/er2 assets/prefabs/vehicles/tanks/panzer ii c.prefab";
                near=SoundOverride.Voice(AircraftAudioAssets.FindLoaded("antiair_fire-01",donor));
                far=SoundOverride.Voice(AircraftAudioAssets.FindLoaded("distantfire_flak_aa",donor));
                Compatibility.Report("ChineseKwK30","native single-shot audio","APPLIED");
            }
            catch(Exception e){Compatibility.Report("ChineseKwK30","audio","DEPENDENCY_BLOCKED",e.Message+"; numeric changes retained; no repeated load attempts");}
        }
        if(near==null||far==null)return;
        SoundOverride.NativeReport(near);
        copy.fireSound=weapon.fireSound=near;copy.fireSound_distance=weapon.fireSound_distance=far;
        copy.fireSound_start=weapon.fireSound_start=null;copy.fireSound_loop=weapon.fireSound_loop=null;
        copy.fireSound_tail=weapon.fireSound_tail=null;
        copy.fireSound_distance_loop=weapon.fireSound_distance_loop=null;
        copy.fireSound_distance_tail=weapon.fireSound_distance_tail=null;
    }
}
