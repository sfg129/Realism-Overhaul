using System.Globalization;
namespace ERRFO;

internal static class AmmoCompatibility
{
    private static readonly Dictionary<(string,string),string> observed=new();
    internal static void Observe(string feature,string id,BulletData data,string desired)
    {
        // Called during setup only, before writing shared data. Not a trusted
        // baseline: records actual inputs, even when another mod changed them.
        string value=$"caliber={data.caliber.ToString(CultureInfo.InvariantCulture)};type={data.shellType};speed={data.speed};pen={data.mmPenetration};damage={data.penetrationDamage.ToString(CultureInfo.InvariantCulture)};mass={data.mass_grains};blast={data.explosion_radius.ToString(CultureInfo.InvariantCulture)};target={desired}";
        if(observed.TryGetValue((feature,id),out var old)&&old==value)return;
        observed[(feature,id)]=value;Compatibility.Report(feature,id,"OBSERVED",value);
    }
    internal static bool Donor(string feature,string id,out BulletData data)
    {
        if(!OptionalAmmoDefinitions.TryGet(id,feature,out data))return false;
        if(!float.IsFinite(data.caliber)||data.caliber<=0||data.caliber>500||data.mass_grains<=0||data.speed<0||data.firedShells is < 1 or > 1024)
        {Compatibility.Report(feature,id,"CHANGED_BLOCKED","invalid projectile schema; current definition retained");data=null!;return false;}
        return true;
    }
    internal static bool Vacant(string feature,params string[] ids)
    {
        var collision=ids.FirstOrDefault(id=>MappedResources.bullets.ContainsKey(id));
        if(collision==null)return true;
        Compatibility.Report(feature,collision,"DEPENDENCY_BLOCKED","custom ID already exists; existing owner retained; only this dependency group skipped");return false;
    }
}
