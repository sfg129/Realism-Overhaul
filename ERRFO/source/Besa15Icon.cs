using HarmonyLib;

namespace ERRFO;

internal static class Besa15Icon
{
    internal const string Item="besa_15mm_belt",Donor="mg42_belt";
    private static bool preparing;
    internal static void Prepare()
    {
        if(preparing||!ItemsDatabase.Loaded)return;
        preparing=true;
        try
        {
            var item=ItemsDatabase.GetItemObject(Item);var donor=ItemsDatabase.GetItemObject(Donor);
            if(item!=null&&donor!=null&&donor.icon!=null)item.icon=donor.icon;
        }
        catch(Exception e){AircraftProtection.Warn(e);}
        finally{preparing=false;}
    }
}

// The inventory's async icon path can cache a null icon independently of the
// loaded Magazine. Redirect only the lookup argument, never the inventory item.
[HarmonyPatch(typeof(ResourcesManager),nameof(ResourcesManager.LoadItemIconAsync))]
internal static class Besa15InventoryIcon
{
    private static void Prefix(ref VirtualItem __0)
    {
        if(__0?.item_id==Besa15Icon.Item)__0=new VirtualMagazineItem(Besa15Icon.Donor,25);
    }
}
