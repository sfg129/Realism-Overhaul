using UnityEngine;
namespace ERRFO;

// The viewer supplies the same ordered, de-duplicated entry route used by
// the geometric total. Do not call live damage callbacks or advance a belt.
internal static class ArmorViewerSimulation
{
    private static BulletData? Selected()
    {
        var soldier=PlayerController.currentController?.ControlledCharacter?.TryCast<Soldier>();
        if(soldier==null)return null;
        var gun=soldier.GetCurrentVehicleSeat()?.connectedTurret?.TryCast<TurretGun>();
        if(gun!=null)return gun.selectedWeapon==null?null:gun.NextSelectedAmmo();
        return soldier.GetHeldGun()?.GetBulletData();
    }
    public static float Required(Vector3 origin,Vector3 direction,
        List<(VehicleDamagablePart Part,float Distance,Vector3 Normal,bool Volume,bool Interior)> route)
    {
        var ammo=Selected();
        if(ammo==null||route.Count==0)return float.NaN;
        bool heat=ammo.shellType==ShellType.HEAT;
        bool he=!heat&&ammo.IsHe()&&PenetrationPolicy.ArmorType((int)ammo.shellType)!=(int)ShellType.AP
            &&!(FinalAmmoTables.Find(ammo,out var rule)&&rule.ArmorAp);
        float body=heat?GroundLayeredArmor.HeatBody(FinalAmmoTables.BoundAmmoId(ammo)):0;
        float total=0,threshold=0,previous=0,travel=0;
        bool gap=false;
        foreach(var layer in route)
        {
            var part=layer.Part;
            if(part==null)return float.NaN;
            if(gap&&body<=0)total+=GroundLayeredArmor.HeatAirLoss(layer.Distance-previous,travel);
            previous=layer.Distance;
            gap=heat&&!GroundLayeredArmor.ViewerContact(part);
            float cost;
            if(layer.Volume)
            {
                var hit=T34VolumeArmor.ViewerCost(part,origin+direction*layer.Distance,direction,ammo,heat?body:null);
                if(!hit.Valid||hit.ExitGuard||layer.Interior&&!hit.Damage)return float.NaN;
                cost=hit.Mm+(heat?hit.AirMm*.1f:0);
                travel=hit.End*1000f;
                if(hit.Damage)return MathF.Max(threshold,total+MathF.Max(0,cost-body));
            }
            else
            {
                float mm=part.armorThickness;
                float cos=Math.Clamp(MathF.Abs(Vector3.Dot(direction,layer.Normal)),0,1);
                float angle=MathF.Acos(cos)*(180f/MathF.PI);
                travel=mm/MathF.Max(.0001f,cos);
                if(part.TryCast<VehicleDamageableTrackPart>()!=null)
                {
                    travel=10;
                    threshold=MathF.Max(threshold,total+MathF.Max(0,10-body));
                    cost=GroundTrackImpact.Debit(ArmorTypePatch.SourceType(ammo));
                }
                else if(he)cost=mm;
                else if(ArmorGeometryLimits.Physical(part,ammo,angle,out float limited))
                    cost=AngularArmor.Debit(ammo,part,angle,limited);
                else if(!part.considerAngledArmor&&!FinalAmmoTables.HasAngles(ammo))cost=mm;
                else cost=FinalAmmoTables.Resistance(ammo,mm,angle);
            }
            if(cost>=float.MaxValue)return float.PositiveInfinity;
            float paid=MathF.Min(body,cost);
            body-=paid;total+=cost-paid;
        }
        return MathF.Max(total,threshold);
    }
}
