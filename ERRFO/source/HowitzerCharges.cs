using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Corvostudio.Weapons;

namespace ERRFO;

// Explicit registered artillery carriers only. One
// private ammunition array per real mount, no inventory rewrite or slot IDs.
internal static class HowitzerCharges
{
    internal sealed class Mount
    {
        internal readonly TurretGun Gun;
        internal readonly Vehicle Vehicle;
        internal readonly TurretWeapon Weapon;
        internal readonly Il2CppReferenceArray<TurretWeaponBullet> Ammos;
        internal readonly BulletData[] High,Low;
        internal readonly IntPtr Data;
        internal readonly string Name;
        internal bool PlayerHigh=true,IsHigh=true;
        internal bool? LastFireHigh;
        internal int LastFireAmmo=-1;
        internal Mount(TurretGun gun,Vehicle vehicle,TurretWeapon weapon,Il2CppReferenceArray<TurretWeaponBullet> ammos,BulletData[] high,BulletData[] low,string name)
        {Gun=gun;Vehicle=vehicle;Weapon=weapon;Ammos=ammos;High=high;Low=low;Data=weapon.data.Pointer;Name=name;}
    }
    private static readonly Dictionary<string,int> nativeSpeeds=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,BulletData> lowVariants=new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,(string Id,int Speed)> lowData=new();
    private static readonly Dictionary<IntPtr,Mount> mounts=new(64);
    private static Harmony? harmony;
    private static bool captured,ready,hudFailed;
    [ThreadStatic]private static bool consumeScroll;
    [ThreadStatic]private static Mount? searching;
    [ThreadStatic]private static bool searchHigh;
    [ThreadStatic]private static bool supportStrike;
    internal readonly record struct InputScope(bool Previous,bool Entered);
    internal readonly record struct SearchScope(Mount? Previous,bool PreviousHigh,Mount? Current,bool Entered);
    internal readonly record struct StrikeScope(bool Previous,bool Entered);
    internal static Mount? Displayed{get;private set;}
    internal static bool Ready=>ready;

    // Called before any ammunition stat edits. Never infer native L speed
    // from a modded high-charge table or a previously constructed clone.
    internal static void CaptureNative()
    {
        foreach(var id in HowitzerChargePolicy.NativeAmmo)
        {
            if(!MappedResources.bullets.TryGetValue(id,out var b)||b==null||b.speed<=0||b.speed>1000)
                throw new CompatibilityMismatchException("Missing native howitzer speed: "+id);
            nativeSpeeds.Add(id,b.speed);
        }
        captured=true;
    }
    internal static void Initialize()
    {
        if(!captured)return;
        if(nativeSpeeds.Count!=HowitzerChargePolicy.NativeAmmo.Length||!FinalAmmoTables.Active||!RebuiltBallistics.Enabled)
            throw new CompatibilityMismatchException("H/L requires captured native speeds and rebuilt ballistics");
        var h=new Harmony(Plugin.Id+".howitzercharges");
        try
        {
            void Patch(Type type,string method,string? prefix=null,string? postfix=null,string? finalizer=null)
            {
                var target=AccessTools.DeclaredMethod(type,method)??throw new MissingMethodException(type.FullName,method);
                HarmonyMethod? Hook(string? n)=>n==null?null:new(typeof(HowitzerCharges),n){priority=n==nameof(BeforeShoot)?Priority.Last:Priority.First};
                h.Patch(target,prefix:Hook(prefix),postfix:Hook(postfix),finalizer:Hook(finalizer));
            }
            Patch(typeof(PlayerController),"Update",nameof(InputBegin),null,nameof(InputEnd));
            Patch(typeof(ResourcesManager),nameof(ResourcesManager.GetMouseScrollDelta),nameof(ReadScroll));
            // Do not detour AssignTurret. Its trivial setter shares a native
            // entry with unrelated Interaction, UI and script methods.
            Patch(typeof(TurretAI),nameof(TurretAI.RefreshTargets),null,nameof(Refreshed));
            Patch(typeof(TurretAI),nameof(TurretAI.FindBestArtilleryRequest),nameof(SearchBegin),null,nameof(SearchEnd));
            Patch(typeof(TurretAI),nameof(TurretAI.FindBestTarget),nameof(DirectBegin),null,nameof(SearchEnd));
            Patch(typeof(TurretGun),nameof(TurretGun.GetSetZeroingAngle),nameof(BeforeAim));
            Patch(typeof(TurretGun),nameof(TurretGun.Shoot),nameof(BeforeShoot));
            Patch(typeof(VehicleGUI),"Update",null,nameof(UpdateHud));
            Patch(typeof(ArtilleryStrike),nameof(ArtilleryStrike.ShootProjectile),nameof(SupportBegin),null,nameof(SupportEnd));
            Patch(typeof(Projectile),nameof(Projectile.Shoot),nameof(SupportProjectile));
            foreach(var id in HowitzerChargePolicy.AmmoIds)
            {
                var source=MappedResources.bullets[id];
                var copy=ArmorTypePatch.CopyForArmor(source,source.shellType);
                FinalAmmoTables.Inherit(copy,source,source.shellType);
                int speed=nativeSpeeds[HowitzerChargePolicy.Donor(id)];copy.speed=speed;
                lowVariants.Add(id,copy);lowData.Add(copy.Pointer,(id,speed));RebuiltBallistics.InvalidateProfile(copy.Pointer);
            }
            harmony=h;ready=true;
            Compatibility.Report("HowitzerCharges","startup","READY",$"explicit registered artillery carriers; H uses final per-round data; L captured native speeds={string.Join(",",nativeSpeeds.Select(p=>p.Key+":"+p.Value))}; shared counts; Alt+wheel; off-map support uses native L; no new shell slots");
        }
        catch{h.UnpatchSelf();Shutdown();throw;}
    }
    internal static bool IsLow(IntPtr p)=>lowData.ContainsKey(p);
    internal static bool Owns(string id,BulletData? b)=>b!=null&&lowData.TryGetValue(b.Pointer,out var low)&&low.Id==id;
    internal static void Inherit(BulletData copy,BulletData source)
    {
        if(!lowData.TryGetValue(source.Pointer,out var low))return;
        lowData[copy.Pointer]=low;copy.speed=low.Speed;RebuiltBallistics.InvalidateProfile(copy.Pointer);
    }
    internal static void ForgetData(IntPtr p)=>lowData.Remove(p);

    internal static void PrepareGun(TurretGun gun,Vehicle vehicle,string normalized)
    {
        if(!ready||!HowitzerChargePolicy.Vehicle(normalized))return;
        try
        {
            var selected=gun.weapons?.FirstOrDefault(w=>w?.data!=null&&HowitzerChargePolicy.Find(normalized,NativeNameReads.Name(w.data))!=null);
            if(selected==null){if(mounts.TryGetValue(gun.Pointer,out var stale))Remove(stale);return;}
            var family=HowitzerChargePolicy.Find(normalized,NativeNameReads.Name(selected.data))!;
            bool playerHigh=true;
            if(mounts.TryGetValue(gun.Pointer,out var old))
            {
                bool same=old.Vehicle.Pointer==vehicle.Pointer&&old.Weapon.Pointer==selected.Pointer&&old.Data==selected.data.Pointer;
                if(same&&old.Ammos.Pointer==selected.ammos?.Pointer)return;
                if(same)playerHigh=old.PlayerHigh;
                Remove(old);
            }
            var source=selected.ammos;
            if(source==null||source.Length!=family.Slots||mounts.Count>=128)throw new CompatibilityMismatchException("Unexpected trial ammunition layout/capacity");
            var high=new BulletData[source.Length];var low=new BulletData[source.Length];var owned=new TurretWeaponBullet[source.Length];
            for(int i=0;i<source.Length;i++)
            {
                var a=source[i];if(a==null||!family.Accepts(a.bullet_id))throw new CompatibilityMismatchException("Unexpected trial ammo ID");
                high[i]=MappedResources.bullets[a.bullet_id];low[i]=lowVariants[a.bullet_id];
                owned[i]=new TurretWeaponBullet{bullet_id=a.bullet_id,start_ammo_count=a.start_ammo_count,totalStoredAmmo=a.totalStoredAmmo,usedBulletData_cache=high[i]};
            }
            var array=new Il2CppReferenceArray<TurretWeaponBullet>(owned);var mount=new Mount(gun,vehicle,selected,array,high,low,normalized){PlayerHigh=playerHigh};
            selected.ammos=array;mounts.Add(gun.Pointer,mount);
            Resolve(mount);
            Compatibility.Report("HowitzerCharges",normalized,"APPLIED","private per-round cache; new mounts default H; rebind preserves player choice; native loaded/stored counts retained");
        }
        catch(Exception e){Fail(e);}
    }
    // Resolve at use time. Assignment can be inlined, deferred or repeated
    // when changing seats. An AI address must never outlive its old mount.
    private static Mount? CurrentMount(TurretAI ai)
    {
        if(!ready||mounts.Count==0||WorkshopAiIsolation.Current||ai is null)return null;
        var turret=ai.turret;
        if(turret is null||!mounts.TryGetValue(turret.Pointer,out var m)||m.Gun==null)return null;
        return m;
    }
    private static void Apply(Mount m,bool high)
    {
        if(m.Weapon.ammos?.Pointer!=m.Ammos.Pointer)return; // native ApplyData will re-register
        if(m.IsHigh==high)return;
        // TurretWeaponBullet is an IL2CPP value type. The array indexer boxes
        // a copy; changing its field alone never updates the native array.
        for(int i=0;i<m.Ammos.Length;i++)
        {
            var ammo=m.Ammos[i];ammo.usedBulletData_cache=(high?m.High:m.Low)[i];m.Ammos[i]=ammo;
        }
        m.IsHigh=high;
    }
    private static Mount? PlayerMount(PlayerController? pc)
    {
        if(pc==null||mounts.Count==0)return null;
        var vehicle=pc.ControlledVehicle;if(vehicle==null)return null;
        int index=pc.selectedVehicleTurret;
        var seats=vehicle.seats;
        var turret=seats!=null&&index>=0&&index<seats.Length?seats[index]?.connectedTurret:null;
        turret??=pc.ControlledCharacter?.GetCurrentVehicleSeat()?.connectedTurret;
        return turret!=null&&mounts.TryGetValue(turret.Pointer,out var m)
            &&m.Weapon.data?.Pointer==m.Data&&m.Weapon.ammos?.Pointer==m.Ammos.Pointer?m:null;
    }
    private static void Resolve(Mount m)
    {
        bool player=PlayerMount(PlayerController.currentController)==m;
        if(!player&&WorkshopAiIsolation.Current)return;
        if(!player&&searching==m){Apply(m,searchHigh);return;}
        var ai=m.Gun.autoPilot;
        Apply(m,HowitzerChargePolicy.High(player,m.PlayerHigh,ai?.CurrentVisibleTarget!=null,ai!=null&&ai.HasRadioSupportRequest));
    }
    private static void InputBegin(PlayerController __instance,out InputScope __state)
    {
        __state=new(consumeScroll,true);consumeScroll=false;if(!ready)return;
        try
        {
            var m=PlayerMount(__instance);Displayed=m;
            if(m==null)return;
            Apply(m,m.PlayerHigh);
            if(!Application.isFocused||Time.timeScale<=0||ResourcesManager.IsMainMenu||ResourcesManager.isLoadingScene||PlayerGUI.IsChatOpen||__instance.lockRotationAndFiring
                ||!(Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt)))return;
            float wheel=ResourcesManager.GetMouseScrollDelta();
            // Consume only this controller's native scroll reads. Mouse, map,
            // other weapons and UI are unaffected outside the narrow scope.
            consumeScroll=true;
            if(wheel==0)return;
            bool previous=m.PlayerHigh;m.PlayerHigh=HowitzerChargePolicy.Scroll(m.PlayerHigh,wheel);Apply(m,m.PlayerHigh);
            if(previous!=m.PlayerHigh)Compatibility.Report("HowitzerChargeSelection",m.Name,"OBSERVED",m.PlayerHigh?"player H":"player L");
        }
        catch(Exception e){Fail(e);}
    }
    private static Exception? InputEnd(Exception? __exception,InputScope __state){if(__state.Entered)consumeScroll=__state.Previous;return __exception;}
    private static bool ReadScroll(ref float __result){if(!consumeScroll)return true;__result=0;return false;}
    private static void SupportBegin(out StrikeScope __state)
    {__state=new(supportStrike,true);if(ready)supportStrike=true;}
    private static Exception? SupportEnd(Exception? __exception,StrikeScope __state)
    {if(__state.Entered)supportStrike=__state.Previous;return __exception;}
    private static void SupportProjectile(ref BulletData __4)
    {
        if(!ready||!supportStrike||__4==null)return;
        try{var id=FinalAmmoTables.BoundAmmoId(__4);if(id!=null&&lowVariants.TryGetValue(id,out var low))__4=low;}
        catch(Exception e){Fail(e);}
    }
    private static void Refreshed(TurretAI __instance)
    {try{if(CurrentMount(__instance) is {} m)Resolve(m);}catch(Exception e){Fail(e);}}
    private static void SearchBegin(TurretAI __instance,out SearchScope __state)
        =>BeginSearch(__instance,false,out __state);
    private static void DirectBegin(TurretAI __instance,out SearchScope __state)
        =>BeginSearch(__instance,true,out __state);
    private static void BeginSearch(TurretAI ai,bool high,out SearchScope state)
    {
        state=default;
        try
        {
            if(CurrentMount(ai) is not {} m)return;
            state=new(searching,searchHigh,m,true);
            if(PlayerMount(PlayerController.currentController)!=m){searching=m;searchHigh=high;Apply(m,high);}
        }
        catch(Exception e){Fail(e);}
    }
    private static Exception? SearchEnd(Exception? __exception,SearchScope __state)
    {if(__state.Entered){searching=__state.Previous;searchHigh=__state.PreviousHigh;if(ready&&__state.Current!=null)try{Resolve(__state.Current);}catch(Exception e){Fail(e);}}return __exception;}
    private static void BeforeAim(TurretGun __instance)
    {if(ready&&mounts.TryGetValue(__instance.Pointer,out var m))try{Resolve(m);}catch(Exception e){Fail(e);}}
    private static void BeforeShoot(TurretGun __instance,TurretWeapon? __3)
    {
        if(!ready||!mounts.TryGetValue(__instance.Pointer,out var m)||(__3??__instance.selectedWeapon)?.Pointer!=m.Weapon.Pointer)return;
        try
        {
            Resolve(m);int slot=m.Weapon.loadedAmmo_id;
            if(m.LastFireHigh==m.IsHigh&&m.LastFireAmmo==slot)return;
            var data=m.Weapon.BulletData;
            Compatibility.Report("HowitzerChargeFire",m.Name,"OBSERVED",$"fire entry charge={(m.IsHigh?"H":"L")};slot={slot};speed={data?.speed};flight={(data!=null&&IsLow(data.Pointer)?"native":"rebuilt")};changed mode/ammo only, not per projectile");
            m.LastFireHigh=m.IsHigh;m.LastFireAmmo=slot;
        }
        catch(Exception e){Fail(e);}
    }
    private static void UpdateHud(VehicleGUI __instance)
    {
        if(!ready||hudFailed)return;
        try{Displayed=PlayerMount(PlayerController.currentController);HowitzerChargeHud.Tick(__instance,Displayed);}
        catch(Exception e){hudFailed=true;HowitzerChargeHud.Clear();Compatibility.Error("HowitzerChargeHud","display disabled",e);}
    }
    private static void Remove(Mount m)
    {Apply(m,true);mounts.Remove(m.Gun.Pointer);if(Displayed==m)Displayed=null;}
    internal static void Forget(IntPtr vehicle)
    {
        if(mounts.Count==0)return;
        bool changed=false;
        while(true)
        {
            Mount? found=null;
            foreach(var m in mounts.Values)if(m.Vehicle.Pointer==vehicle){found=m;break;}
            if(found==null)break;Remove(found);changed=true;
        }
        if(changed)HowitzerChargeHud.Clear();
    }
    private static void Fail(Exception e)
    {if(!ready)return;ready=false;consumeScroll=false;foreach(var m in mounts.Values)Apply(m,true);HowitzerChargeHud.Clear();Compatibility.Error("HowitzerCharges","trial disabled; high charge/native accounting retained",e);}
    internal static void Shutdown()
    {
        ready=false;consumeScroll=false;searching=null;searchHigh=false;supportStrike=false;hudFailed=false;Displayed=null;harmony?.UnpatchSelf();harmony=null;
        foreach(var m in mounts.Values)Apply(m,true);mounts.Clear();HowitzerChargeHud.Clear();
        foreach(var b in lowVariants.Values)FinalAmmoTables.Forget(b.Pointer);
        lowVariants.Clear();lowData.Clear();nativeSpeeds.Clear();captured=false;
    }
}
