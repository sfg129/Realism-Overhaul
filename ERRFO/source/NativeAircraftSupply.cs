using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace ERRFO;

internal static class NativeAircraftSupply
{
    internal static void Restore(P51VolleyState state)
    {
        var w=state.Weapon;var inventory=state.Vehicle?.GetInventory()?.inventory;
        var undo=WeaponTransaction.Capture(w,inventory);
        try{Migrate(state,inventory);}catch{undo();throw;}
    }
    private static void Migrate(P51VolleyState state,Inventory? inventory)
    {
        var w=state.Weapon;
        int remaining=Math.Max(0,state.Spec.Integral&&state.AmmoInitialized?state.Pools.Total:(int)w.loadedAmmoCount);
        bool integral=state.Spec.Integral&&state.AmmoInitialized;
        string custom=state.Spec.Ammo;
        if(state.NativeAmmos.Length!=1||state.NativeAmmo.Length==0)throw new InvalidOperationException("Cannot migrate native aircraft supply: expected one original ammo slot");
        var retired=new List<VirtualItem>();
        if(!integral&&inventory!=null&&custom!=state.NativeAmmo)
            foreach(var item in inventory.items.ToArray().Where(i=>i.item_id==custom))
            {var mag=item.TryCast<VirtualMagazineItem>();if(mag==null)continue;remaining=checked(remaining+Math.Max(0,mag.GetAmmoCount()));retired.Add(item);}
        int capacity=Math.Max(1,(int)state.NativeMax),loaded=Math.Min(remaining,capacity),spare=remaining-loaded;
        var native=state.NativeAmmos[0];var replacements=new List<VirtualItem>();
        // Validate/construct the complete replacement supply before touching any
        // live inventory. Never copy an initial full-ammunition snapshot here.
        if(inventory!=null&&spare>0)
        {
            if(native.UseGenericShells())replacements.Add(new VirtualShellAmmo("generic_shell",state.NativeAmmo,spare));
            else
            {
                var probe=new VirtualMagazineItem(state.NativeAmmo,0);int size=Math.Clamp(probe.GetMaxAmmoStackCount(),1,32767);
                while(spare>0){int count=Math.Min(size,spare);replacements.Add(new VirtualMagazineItem(state.NativeAmmo,count));spare-=count;}
            }
        }
        RearSupplyItems.Remove(w);state.RestoreNativeFields();
        if(inventory==null&&spare>0){loaded=remaining;w.maxAmmoCount=checked((short)Math.Max(capacity,remaining));}
        w.loadedAmmoCount=checked((short)loaded);w.loadedAmmo_id=0;w.nextReloadEnd=0;
        var slot=w.ammos![0];slot.totalStoredAmmo=0;w.ammos[0]=slot;
        if(inventory!=null)
        {
            foreach(var item in retired)inventory.items.Remove(item);
            foreach(var item in replacements)inventory.items.Add(item);
            w.RefresStoredAmmoCount(inventory);
        }
        Compatibility.Report("AircraftSupply",state.Spec.Weapon,"FALLBACK_MIGRATED",$"remaining={remaining};loaded={loaded};native-item={state.NativeAmmo};no spawn refill");
    }
}
