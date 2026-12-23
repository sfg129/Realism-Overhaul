using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace ERRFO;

// Synchronous transaction only: inventory is never restored to a spawn-time
// snapshot after gameplay. Used before publishing a new supply conversion.
internal static class WeaponTransaction
{
    internal static Action Capture(TurretWeapon w,Inventory? inventory)
    {
        var data=w.data;var ammos=Copy(w.ammos);var dataAmmos=data?.ammos;
        var loaded=w.loadedAmmoCount;var selected=w.loadedAmmo_id;var max=w.maxAmmoCount;
        var rpm=w.roundPerMinute;var reload=w.reloadTime;var end=w.nextReloadEnd;var next=w.nextAvailableShot;var spread=w.dispersionAngle;
        var sound=w.fireSound;var start=w.fireSound_start;var loop=w.fireSound_loop;var tail=w.fireSound_tail;var far=w.fireSound_distance;var farLoop=w.fireSound_distance_loop;var farTail=w.fireSound_distance_tail;var volume=w.fireSoundVolume;
        var items=inventory?.items?.ToArray();var restoreCounts=new List<Action>();
        if(items!=null)foreach(var item in items)
        {
            var mag=item.TryCast<VirtualMagazineItem>();var shell=item.TryCast<VirtualShellAmmo>();var ammo=item.TryCast<VirtualAmmo>();var stack=item.TryCast<VirtualItemStackable>();
            if(mag!=null){int count=mag.GetAmmoCount();restoreCounts.Add(()=>mag.SetAmmoCount(count));}
            else if(shell!=null){int count=shell.GetAmmoCount();restoreCounts.Add(()=>shell.SetAmmoCount(count));}
            else if(ammo!=null){int count=ammo.GetAmmoCount();restoreCounts.Add(()=>ammo.SetAmmoCount(count));}
            else if(stack!=null){int count=stack.GetStackCount();restoreCounts.Add(()=>stack.SetStackCount(count));}
        }
        return ()=>{
            w.data=data;if(data!=null)data.ammos=dataAmmos;w.ammos=ammos;w.loadedAmmoCount=loaded;w.loadedAmmo_id=selected;w.maxAmmoCount=max;
            w.roundPerMinute=rpm;w.reloadTime=reload;w.nextReloadEnd=end;w.nextAvailableShot=next;w.dispersionAngle=spread;
            w.fireSound=sound;w.fireSound_start=start;w.fireSound_loop=loop;w.fireSound_tail=tail;w.fireSound_distance=far;w.fireSound_distance_loop=farLoop;w.fireSound_distance_tail=farTail;w.fireSoundVolume=volume;
            if(inventory!=null&&items!=null){foreach(var restore in restoreCounts)restore();inventory.items.Clear();foreach(var item in items)inventory.items.Add(item);}
        };
    }
    internal static Il2CppReferenceArray<TurretWeaponBullet>? Copy(Il2CppReferenceArray<TurretWeaponBullet>? source)=>source==null?null:new(source.Select(a=>new TurretWeaponBullet{bullet_id=a.bullet_id,start_ammo_count=a.start_ammo_count,totalStoredAmmo=a.totalStoredAmmo,usedBulletData_cache=a.usedBulletData_cache}).ToArray());
}
