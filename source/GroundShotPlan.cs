namespace ERRFO;
internal static partial class GroundWeaponData
{
    [Flags] private enum ShotWork {Loadouts=1,Type92=2,Smoke75=4,Su122=8,Maxim=16,EarlyJapanese=64,Mg13=128,Besa=256,Mg34=512,Japanese97=1024,Bofors=2048,Ordnance=4096,Hmg=8192,Support=16384}
    private readonly record struct ShotRecipe(IntPtr Owner,IntPtr Data,string Unit,string Name,ShotWork Work);
    private static readonly Dictionary<IntPtr,ShotRecipe> shotPlans=new();
    private static ShotWork ShotPlan(IntPtr weapon,IntPtr owner,IntPtr data,string unit,string name)
    {
        if(shotPlans.TryGetValue(weapon,out var prior)&&prior.Owner==owner&&prior.Data==data&&prior.Unit==unit&&prior.Name==name)
        {return prior.Work;}
        ShotWork work=0;
        if(name is "TWD_45mm_19k" or "TWD_45mm_20k" or "TWD_75mm_m1" or GroundCannonLoadouts.Type38Weapon
            or "TWD_37mm_sa38" or "TWD_37mm_type1"
            || GroundCannonLoadouts.Japanese57(unit,name) != null)work|=ShotWork.Loadouts;
        if(name==Type92PeriodPolicy.Weapon)work|=ShotWork.Type92;
        if(name is "TWD_75mm_m2" or "TWD_75mm_m3")work|=ShotWork.Smoke75;
        if(name=="TWD_122mm_m30")work|=ShotWork.Su122;
        if(name==MaximQuadSupply.Weapon)work|=ShotWork.Maxim;
        if(name is "TWD_type92_belt" or "TWD_cal303_belt")work|=ShotWork.EarlyJapanese;
        if(name=="TWD_type92_belt")work|=ShotWork.Japanese97;
        if(name=="TWD_mg42_mag")work|=ShotWork.Mg13;
        if(name==BesaTracer.WeaponId)work|=ShotWork.Besa;
        if(name is "TWD_mg34_belt" or "TWD_mg34_mag" or "TWD_mg17_multi")work|=ShotWork.Mg34;
        if(name==BoforsSupply.Weapon)work|=ShotWork.Bofors;
        if(name is MixedAAPolicy.Weapon or "TWD_Besa15mm" or "TWD_ammo_20mm_flak" or "TWD_Flak38AA_mag20" or "TWD_ammo_20mm_fc_smod39" or "TWD_20mm_36m_belt")work|=ShotWork.Ordnance;
        if(HmgBeltPolicy.Weapon(name))work|=ShotWork.Hmg;
        if(SupportBeltPolicy.Potential(name))work|=ShotWork.Support;
        // Applied copies may be re-exposed under a new name. Keep already
        // applicable reapply handlers until the weapon/owner lifecycle ends.
        if(prior.Owner==owner)work|=prior.Work;
        shotPlans[weapon]=new(owner,data,unit,name,work);return work;
    }
}
