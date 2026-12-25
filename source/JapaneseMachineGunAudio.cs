namespace ERRFO;

// Reuse the infantry Type11's complete native near/far family, without
// modifying its prefab or any shared turret definition.
internal static class JapaneseMachineGunAudio
{
    internal const int Rpm = 500;
    private static GenericGun? donor;
    private static SoundOverride.Sounds? bank;
    private static SoundOverride.Sounds Bank()
    {
        if(bank.HasValue)return bank.Value;
        var g=Donor();
        var raw=new SoundOverride.Sounds(null,SoundOverride.Original("Type11_Fire_Start",g.fireSound_start),
            SoundOverride.Original("Type11_Fire_Loop",g.fireSound_loop),SoundOverride.Original("Type11_Fire_End",g.fireSound_tail),
            null,SoundOverride.Original("Dist_SMG_450RPM_Loop",g.fireSound_distance_loop),
            SoundOverride.Original("Dist_SMG_450RPM_End",g.fireSound_distance_tail));
        bank=raw.Protected();
        SoundOverride.NativeReport(bank.Value.Loop);
        return bank.Value;
    }
    private static GenericGun Donor()
    {
        if (donor != null) return donor;
        var gun = ItemsDatabase.GetPropPrefabCached("type11_lmg")?.GetComponent<GenericGun>();
        if (gun == null || gun.roundPerMinute != Rpm)
            throw new InvalidOperationException("Infantry Type11 audio/500rpm donor unavailable");
        donor = gun; return gun;
    }
    internal static void Apply(TurretWeaponData data)
    {
        if(!SoundOverride.Enabled)return;
        try{Bank().Write(data);}
        catch(Exception e){Compatibility.Error("JapaneseMachineGunAudio","data fallback",e);}
    }
    internal static void Apply(TurretWeapon weapon)
    {
        if(!SoundOverride.Enabled)return;
        try{Bank().Write(weapon);}
        catch(Exception e){Compatibility.Error("JapaneseMachineGunAudio","instance fallback",e);}
    }
    internal static void Clear() { donor = null;bank=null; }
}
