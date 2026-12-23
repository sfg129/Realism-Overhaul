using HarmonyLib;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Corvostudio.Weapons;

namespace ERRFO;

// Native turrets and managed aircraft share one owner model. Private anchors
// preserve the firing barrel through native delayed ShootCycled callbacks.
internal static class SupportBelt
{
    internal static bool IsM1A2Apc(BulletData? data)=>Ready&&data!=null&&definitions.TryGetValue(data.Pointer,out var d)
        &&d.Family.Id=="m1a2"&&d.Round.Name=="APC";
    private sealed record Definition(SupportFamily Family, SupportRound Round, BulletData Data, IntPtr Source, bool ArmorView=false);
    private sealed record Owner(Vehicle Vehicle, TurretWeapon Weapon, BulletData Original, BulletData Anchor,
        Il2CppReferenceArray<Transform> Positions, SupportFeed Feed);
    private static readonly Dictionary<IntPtr, Definition> definitions=new();
    private static readonly Dictionary<(string,int),BulletData> rounds=new();
    private static readonly Dictionary<IntPtr,Owner> owners=new(),anchors=new();
    private static readonly Dictionary<IntPtr,BulletData> armor=new();
    private static readonly List<string> added=new();
    private static Harmony? harmony;
    internal static bool Ready {get;private set;}
    internal static bool Owns(BulletData? data)=>data!=null&&definitions.ContainsKey(data.Pointer);
    internal static IntPtr SourcePointer(IntPtr pointer)=>definitions.TryGetValue(pointer,out var d)?d.Source:pointer;
    internal static string? Name(BulletData data)=>definitions.TryGetValue(data.Pointer,out var d)&&!d.Family.PreserveNativeName?d.Family.Name:null;
    internal static string? AmmoName(BulletData data)=>definitions.TryGetValue(data.Pointer,out var d)?d.Family.Caliber+" "+d.Round.Name:null;
    internal static bool TryArmor(BulletData data,out BulletData copy)=>armor.TryGetValue(data.Pointer,out copy!);
    internal static bool TryPenetration(BulletData data,float distance,out float value)
    {value=0;if(!definitions.TryGetValue(data.Pointer,out var d))return false;value=Penetration(d,distance);return true;}
    private static float Penetration(Definition d,float distance) => d.Round.Penetration(distance);
    internal static bool HasFamily(string id)=>Ready&&rounds.ContainsKey((id,0));
    private static string Effect(SupportFamily family, SupportRound round, float caliber)
        => round.Effect == IncendiaryImpactFx.Id ? IncendiaryImpactFx.Resolve(IncendiaryImpactFx.Donor, 1) : round.FullVisual ? round.Effect : IncendiaryImpactFx.Resolve(family.Id == "bofors" ? "explosion_medium" : round.Effect, caliber);
    internal static void Apply()
    {
        if(Ready)return;
        try {
            harmony=new Harmony(Plugin.Id+".supportbelts");
            harmony.Patch(AccessTools.Method(typeof(BulletData),nameof(BulletData.CalculateMmPenetrationWithFallof)),prefix:new HarmonyMethod(typeof(SupportBeltHooks),nameof(SupportBeltHooks.Curve)));
            harmony.Patch(AccessTools.Method(typeof(BulletData),nameof(BulletData.ToString)),postfix:new HarmonyMethod(typeof(SupportBeltHooks),nameof(SupportBeltHooks.Name)));
            foreach(var target in MixedCannonLaunchPatch.TargetMethods())harmony.Patch(target,prefix:new HarmonyMethod(typeof(SupportBeltHooks),nameof(SupportBeltHooks.BeforeShot)),postfix:new HarmonyMethod(typeof(SupportBeltHooks),nameof(SupportBeltHooks.AfterShot)));
            Ready=true;
            foreach(var family in SupportBeltPolicy.Families)
            {
                if(!AmmoCompatibility.Donor("SupportBelt",family.Donor,out var donor)||!AmmoCompatibility.Vacant("SupportBelt",Enumerable.Range(0,family.Rounds.Length).Select(i=>"errfo_support_"+family.Id+"_"+i).ToArray()))continue;
                var beforeIds=added.ToHashSet();var beforeDefs=definitions.Keys.ToHashSet();var beforeRounds=rounds.Keys.ToHashSet();var beforeArmor=armor.Keys.ToHashSet();
                Compatibility.Ledger.Attempt("SupportBelt",family.Id,()=>{


                for(int i=0;i<family.Rounds.Length;i++) {
                    var spec=family.Rounds[i];string id="errfo_support_"+family.Id+"_"+i;
                    if(Type3Supply.IsFamily(family.Id))
                        spec=spec with { Damage=donor.penetrationDamage };
                    if(MappedResources.bullets.ContainsKey(id))throw new InvalidOperationException("Support projectile collision:"+id);
                    var b=ArmorTypePatch.CopyForArmor(donor,spec.Type);
                    b.speed=family.Speed > 0 ? family.Speed : donor.speed;b.mmPenetration=(int)spec.Penetration(0);b.penetrationDamage=spec.Damage;
                    b.always_tracer=spec.Tracer;b.explosionDamage=spec.BlastDamage;b.explosion_radius=spec.Radius;b.explosion_penetration=spec.BlastPen;
                    b.behaviour=IncendiaryImpactFx.Behaviour(spec.Visual,Effect(family,spec,b.caliber),spec.Radius,spec.BlastDamage);
                    b.explosion_particle_prefab=spec.Visual?Effect(family,spec,b.caliber):"";
                    MappedResources.bullets.Add(id,b);
                    // Separate display identity, same live ammunition table as the vehicle Bren.
                    FinalAmmoTables.Register(family.Id == "ground_lewis" ? "errfo_support_ground_bren_"+i : id,b);
                    added.Add(id);rounds.Add((family.Id,i),b);
                    definitions.Add(b.Pointer,new(family,spec,b,donor.Pointer));
                    if(spec.ArmorAp) {
                        var view=ArmorTypePatch.CopyForArmor(b,ShellType.AP);armor.Add(b.Pointer,view);
                        definitions.Add(view.Pointer,new(family,spec,view,donor.Pointer,true));
                    }
                }
            
                Verify(beforeDefs);
                },()=>{
                    foreach(var id in added.Where(id=>!beforeIds.Contains(id)).ToArray()){MappedResources.bullets.Remove(id);added.Remove(id);}
                    foreach(var key in definitions.Keys.Where(k=>!beforeDefs.Contains(k)).ToArray()){definitions.Remove(key);FinalAmmoTables.Forget(key);}
                    foreach(var key in rounds.Keys.Where(k=>!beforeRounds.Contains(k)).ToArray())rounds.Remove(key);
                    foreach(var key in armor.Keys.Where(k=>!beforeArmor.Contains(k)).ToArray())armor.Remove(key);
                },true);
            }
            Ready=true;Verify();
        }catch{Restore();throw;}
    }
    internal static void Prepare(P51VolleyState state)
    { if(state.Vehicle!=null)Prepare(state.Weapon,state.Vehicle); }
    internal static void Prepare(TurretWeapon weapon,Vehicle vehicle)
    {
        if(!Ready||weapon.data==null||!SupportBeltPolicy.Potential(NativeNameReads.Name(weapon.data)))return;
        // Registered hot paths need no normalized strings, family scan or new arrays.
        if(owners.TryGetValue(weapon.Pointer,out var known)) {
            var current=weapon.ammos;
            if(current==null||current.Length!=1||current[0].usedBulletData_cache?.Pointer==known.Anchor.Pointer)return;
            var entry=current[0];weapon.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(new[]{new TurretWeaponBullet{
                bullet_id=entry.bullet_id,start_ammo_count=entry.start_ammo_count,totalStoredAmmo=entry.totalStoredAmmo,usedBulletData_cache=known.Anchor }});
            return;
        }
        var family=SupportBeltPolicy.Find(NativeNameReads.VehicleId(vehicle)??"",NativeNameReads.Name(weapon.data),vehicle.TryCast<VehiclePlane>()!=null,weapon.firePosMulti?.Length ?? 0)
            ??SupportBeltPolicy.Find(NativeNameReads.Name(vehicle.gameObject),NativeNameReads.Name(weapon.data),vehicle.TryCast<VehiclePlane>()!=null,weapon.firePosMulti?.Length ?? 0);
        if(family==null||!rounds.TryGetValue((family.Id,family.Pattern[0]),out var first))return;
        var source=weapon.ammos;var positions=weapon.firePosMulti;
        if(source==null||source.Length!=1||positions==null||positions.Length is <1 or >16)return;
        var old=source[0];
        if(Type3Supply.IsFamily(family.Id) && old.bullet_id is not (Type3Supply.Strip or JapaneseGroundPolicy.Loose65))return;
        if(!owners.TryGetValue(weapon.Pointer,out var owner)) {
            var original=old.GetBulletData();if(original==null)return;
            var anchor=ArmorTypePatch.CopyForArmor(first,first.shellType);
            owner=new(vehicle,weapon,original,anchor,positions,new SupportFeed(family,positions.Length));
            owners.Add(weapon.Pointer,owner);anchors.Add(anchor.Pointer,owner);
            var d=definitions[first.Pointer];definitions.Add(anchor.Pointer,d with { Data=anchor });
        }
        if(old.usedBulletData_cache?.Pointer==owner.Anchor.Pointer)return;
        weapon.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(new[]{new TurretWeaponBullet{
            bullet_id=old.bullet_id,start_ammo_count=old.start_ammo_count,totalStoredAmmo=old.totalStoredAmmo,usedBulletData_cache=owner.Anchor }});
    }
    internal static void Rebind(TurretWeapon weapon)
    {if(owners.TryGetValue(weapon.Pointer,out var owner))Prepare(weapon,owner.Vehicle);}
    internal readonly record struct Shot(SupportFeed? Feed,int Barrel,bool Fake,int Index);
    internal static Shot Select(P51VolleyState? state,Vector3 origin,bool fake,ref BulletData data,ref float speed,ref bool tracer)
    {

        Owner? owner=null;int barrel=-1;
        if(state!=null&&owners.TryGetValue(state.Weapon.Pointer,out owner))barrel=state.CurrentBarrel;
        else if(data!=null&&anchors.TryGetValue(data.Pointer,out owner)) {
            float nearest=float.PositiveInfinity;
            for(int i=0;i<owner.Positions.Length;i++) {
                if(owner.Positions[i]==null)continue;float distance=(owner.Positions[i].position-origin).sqrMagnitude;
                if(distance<nearest){nearest=distance;barrel=i;}
            }
        }
        if(owner==null||barrel<0||barrel>=owner.Positions.Length)return default;
        int index=owner.Feed.Index(barrel,fake);data=rounds[(owner.Feed.Family.Id,owner.Feed.Family.Pattern[index])];
        speed=data.speed;tracer=data.always_tracer;return new(owner.Feed,barrel,fake,index);
    }
    internal static void Verify(HashSet<IntPtr>? alreadyVerified = null)
    {
        foreach(var d in definitions.Values) {
            if(alreadyVerified?.Contains(d.Data.Pointer)==true)continue;
            var b=d.Data;var r=d.Round;
            if(b.shellType!=(d.ArmorView?ShellType.AP:r.Type)||b.speed!=(d.Family.Speed > 0 ? d.Family.Speed : MappedResources.bullets[d.Family.Donor].speed)||b.penetrationDamage!=r.Damage
                ||b.always_tracer!=r.Tracer||b.explosionDamage!=r.BlastDamage||b.explosion_radius!=r.Radius||b.explosion_penetration!=r.BlastPen
                ||b.behaviour!=IncendiaryImpactFx.Behaviour(r.Visual,Effect(d.Family,r,b.caliber),r.Radius,r.BlastDamage)||b.firedShells!=1
                ||b.explosion_particle_prefab!=(r.Visual?Effect(d.Family,r,b.caliber):"")
                ||SourcePointer(b.Pointer)!=d.Source)
                throw new InvalidOperationException("Support round mismatch:"+d.Family.Id+r.Name);
            foreach(float distance in new[]{0f,250,500,750,1000,1500,2000,3000})
                if(Math.Abs(b.CalculateMmPenetrationWithFallof(distance)-Penetration(d,distance))>.0001f)throw new InvalidOperationException("Support curve hook failed");
            string expectedName=d.Family.PreserveNativeName?MappedResources.bullets[d.Family.Donor].ToString():d.Family.Name;
            if(b.ToString()!=expectedName)throw new InvalidOperationException("Support label hook failed");
        }
    }
    internal static void Forget(IntPtr vehicle)
    {
        foreach(var owner in owners.Values.Where(o=>o.Vehicle.Pointer==vehicle).ToArray()) {
            owners.Remove(owner.Weapon.Pointer);anchors.Remove(owner.Anchor.Pointer);definitions.Remove(owner.Anchor.Pointer);FinalAmmoTables.Forget(owner.Anchor.Pointer);
        }
    }
    internal static void Restore()
    {
        Ready=false;
        foreach(var owner in owners.Values)if(owner.Weapon!=null&&owner.Weapon.ammos?.Length==1) {
            var a=owner.Weapon.ammos[0];if(a.usedBulletData_cache?.Pointer==owner.Anchor.Pointer)
                owner.Weapon.ammos=new Il2CppReferenceArray<TurretWeaponBullet>(new[]{new TurretWeaponBullet{bullet_id=a.bullet_id,start_ammo_count=a.start_ammo_count,totalStoredAmmo=a.totalStoredAmmo,usedBulletData_cache=owner.Original}});
        }
        owners.Clear();anchors.Clear();armor.Clear();definitions.Clear();rounds.Clear();
        foreach(var id in added)MappedResources.bullets.Remove(id);added.Clear();harmony?.UnpatchSelf();harmony=null;
    }
}
internal static class SupportBeltHooks
{
    internal static bool Curve(BulletData __instance,float __0,ref float __result)
    {if(!SupportBelt.TryPenetration(__instance,__0,out var p))return true;__result=p;return false;}
    internal static void Name(BulletData __instance,ref string __result)
    {var name=SupportBelt.Name(__instance);if(name!=null)__result=name;}
    internal static void BeforeShot(Vector3 __0,ref float __2,ref BulletData __4,ref bool __5,System.Reflection.MethodBase __originalMethod,out SupportBelt.Shot __state)
        =>__state=SupportBelt.Select(P51Volley.CurrentDispatch,__0,__originalMethod.Name==nameof(Projectile.FakeShoot),ref __4,ref __2,ref __5);
    internal static void AfterShot(bool __runOriginal,SupportBelt.Shot __state)
    {if(__runOriginal)__state.Feed?.Commit(__state.Barrel,__state.Fake,__state.Index);}
}

// Ki-30 now uses the regular scoped aircraft preparation path.
[HarmonyPatch(typeof(TurretWeapon), nameof(TurretWeapon.ApplyData))]
internal static class SupportFeedAfterApply
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretWeapon __instance) => SupportBelt.Rebind(__instance);
}
