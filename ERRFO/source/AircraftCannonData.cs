using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class AircraftCannonData
{
    internal const string Type99FixedWeapon = "ER2_TWD_Type99_fixed";
    internal const string Type99RearWeapon = "ER2_TWD_Type99_rear";
    internal const string Type99Bullet = "er2_mod_20mm_type99";
    internal const string BredaWeapon = "ER2_TWD_BredaSAFAT_multi";
    internal const string MacWeapon = "ER2_TWD_MAC1934_multi";
    internal const string BredaBullet = "er2_air_127x81_SR";
    internal const string MacBullet = "er2_air_750x54_mas";
    internal const string MgffMWeapon = "ER2_TWD_MGFFM_multi";
    internal const string MgffWeapon = "ER2_TWD_MGFF_multi";
    internal const string Mk103Weapon = "ER2_TWD_MK103_multi";
    internal const string MgffBullet = "er2_mod_20mm_mgff";
    internal const string Mk103Bullet = "er2_mod_30mm_mk103_aphe";
    private static readonly List<(BulletData Data, int Speed, int Pen)> originals = new();
    private static readonly List<string> additions = new();
    internal static bool Ready { get; private set; }
    internal static readonly (string Id, int Speed, int? Pen)[] Standard = {
        ("20mm_mg151",700,27), ("30mm_mk108_aphe",500,27),
        ("Hispano20mm",840,null), ("20mm_shvak",750,24), ("23mm_VYa_23",900,33)
    };
    private static readonly HashSet<string> changed=new(StringComparer.Ordinal);
    internal static void Apply()
    {
        if(Ready)return;
        foreach(var row in Standard)
        {
            if(!AmmoCompatibility.Donor("AircraftCannonData",row.Id,out var data))continue;
            int speed=data.speed,pen=data.mmPenetration;
            Compatibility.Ledger.Attempt("AircraftCannonData",row.Id,()=>{
                AmmoCompatibility.Observe("AircraftCannonData",row.Id,data,"speed="+row.Speed+";pen="+row.Pen);
                data.speed=row.Speed;if(row.Pen is int p)data.mmPenetration=p;
                if(data.speed!=row.Speed||(row.Pen is int q&&data.mmPenetration!=q))throw new InvalidOperationException("Cannon field write failed");
                originals.Add((data,speed,pen));changed.Add(row.Id);
            },()=>{data.speed=speed;data.mmPenetration=pen;},true);
        }
        Add(MgffBullet,"20mm_mg151",585,26,110,null);
        Add(Mk103Bullet,"30mm_mk108_aphe",700,34,164,ShellType.APHE);
        Add(Type99Bullet,"20mm_type97",650,19,null,null);
        Add(BredaBullet,"127x81_SR",760,null,null,null);
        Add(MacBullet,"750x54_mas",830,null,null,null);
        Ready=originals.Count!=0||additions.Count!=0;
        Verify();
    }
    private static void Add(string id,string donor,int speed,int? penetration,float? damage,ShellType? type)
    {
        if(!AmmoCompatibility.Donor("AircraftCannonData",donor,out var source)||!AmmoCompatibility.Vacant("AircraftCannonData",id))return;
        Compatibility.Ledger.Attempt("AircraftCannonData",id,()=>{
            AmmoCompatibility.Observe("AircraftCannonData",donor,source,"clone="+id+";speed="+speed);
            var copy=ArmorTypePatch.CopyForArmor(source,type??source.shellType);
            copy.speed=speed;if(penetration is int p)copy.mmPenetration=p;if(damage is float d)copy.penetrationDamage=d;
            MappedResources.bullets.Add(id,copy);additions.Add(id);
        },()=>{if(additions.Remove(id))MappedResources.bullets.Remove(id);},true);
    }
    internal static void Bind(TurretWeapon weapon)
    {
        if (!Ready || weapon.data == null || SupportBelt.Owns(weapon.ammos is { Length: 1 } ? weapon.ammos[0].usedBulletData_cache : null)) return;
        string id = weapon.data.name == BredaWeapon ? BredaBullet : weapon.data.name == MacWeapon ? MacBullet : weapon.data.name is MgffWeapon or MgffMWeapon ? MgffBullet : weapon.data.name == Mk103Weapon ? Mk103Bullet : weapon.data.name is Type99FixedWeapon or Type99RearWeapon ? Type99Bullet : "";
        if (id.Length == 0) return;
        var source = weapon.ammos ?? weapon.data.ammos;
        if (source == null || source.Length==0) source=weapon.data.ammos;
        if (source == null || source.Length != 1) throw new InvalidOperationException("Independent cannon ammo layout changed");
        if(!additions.Contains(id)||!MappedResources.bullets.TryGetValue(id,out var expected))return;
        if (source[0].usedBulletData_cache?.Pointer == expected.Pointer) return;
        var old = source[0];
        weapon.ammos = new Il2CppReferenceArray<TurretWeaponBullet>(new[] { new TurretWeaponBullet {
            // Keep the real supply/item ID: the integral pool needs no new
            // inventory prefab. Native GetBulletData returns the bound cache.
            bullet_id = old.bullet_id, start_ammo_count = old.start_ammo_count,
            totalStoredAmmo = old.totalStoredAmmo, usedBulletData_cache = expected
        }});
    }
    internal static void Verify()
    {
        foreach(var row in Standard.Where(r=>changed.Contains(r.Id)))
        {
            var data=MappedResources.bullets[row.Id];
            if(data.speed!=row.Speed||(row.Pen is int p&&data.mmPenetration!=p))throw new InvalidOperationException("Cannon data mismatch: "+row.Id);
        }
        Compatibility.Report("AircraftCannonData","verification","PASS",$"shared={changed.Count}/{Standard.Length};independent={additions.Count}/5; absent entries not counted as applied");
    }
    internal static void Restore()
    {
        foreach (var row in originals) { row.Data.speed = row.Speed; row.Data.mmPenetration = row.Pen; }
        originals.Clear();
        foreach (var id in additions) MappedResources.bullets.Remove(id);
        additions.Clear(); changed.Clear(); Ready = false;
    }
}
