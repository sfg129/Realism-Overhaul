#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class NativeCVMG
{
	internal const string DonorName = "TWD_breda38_belt_multi";

	private const string DonorPrefab = "assets/er2 assets/prefabs/vehicles/tanks/m14_41.prefab";

	private static TurretWeaponData? donor;

	private static readonly Dictionary<IntPtr, IntPtr> weapons = new Dictionary<IntPtr, IntPtr>();

	internal static bool Matches(string vehicle, string weapon, int barrels)
	{
		string text = AircraftVolleyPolicy.CanonicalPlane(vehicle);
		bool flag = ((text == "CV33" || text == "CV35") ? true : false);
		if (flag && weapon == "TWD_breda38_belt")
		{
			return barrels == 2;
		}
		return false;
	}

	private static TurretWeaponData GetDonor()
	{
		if (donor != null)
		{
			return donor;
		}
		donor = Find();
		if (donor == null)
		{
			foreach (AssetBundle item in AssetBundle.GetAllLoadedAssetBundles_Native())
			{
				if (item.Contains("assets/er2 assets/prefabs/vehicles/tanks/m14_41.prefab"))
				{
					if (item.LoadAsset("assets/er2 assets/prefabs/vehicles/tanks/m14_41.prefab", Il2CppType.Of<GameObject>()) == null)
					{
						throw new InvalidOperationException("M14/41 hull machine-gun donor unavailable");
					}
					donor = Find();
					break;
				}
			}
		}
		return donor ?? throw new InvalidOperationException("Native twin Breda38 weapon data unavailable");
		static TurretWeaponData? Find()
		{
			return Resources.FindObjectsOfTypeAll<TurretWeaponData>().FirstOrDefault((TurretWeaponData d) => d != null && d.name == "TWD_breda38_belt_multi");
		}
	}

    private sealed class Identity
    {
        internal IntPtr Owner;
        internal string? Id,Model;
        internal bool Applies;
    }
    private static readonly Dictionary<IntPtr,Identity> identities=new();
    private const int IdentityLimit=2048;
    internal static int IdentityCount=>identities.Count;
    internal static void Reset(TurretGun gun){if(gun!=null)identities.Remove(gun.Pointer);}
    internal static void Prepare(TurretGun gun)
    {
        try
        {
            if(gun==null)return;
            var vehicle=gun.rootVehicle;
            if(vehicle==null)
            {
                // Fixed/unowned guns used to stop after their weapon test.
                // Do not replace that with a hierarchy search on every shot.
                if(!UnownedCandidate(gun))return;
                vehicle=gun.GetRootVehicle();if(vehicle==null)return;
            }
            // Current identity is checked, but non-CV guns exit before any
            // weapon/array/ammo/barrel enumeration or donor lookup.
            string? id=NativeNameReads.VehicleId(vehicle);
            string? model=IsCV(id)?null:NativeNameReads.Name(vehicle.gameObject);
            if(!Applies(gun.Pointer,vehicle.Pointer,id,model))
            {return;}
            var array=gun.weapons;if(array==null)return;
            // Positive mounts retain live array/data/barrel checks. No cached
            // ammo stock, selected weapon, or mutable prefab is used.
            for(int i=0;i<array.Length;i++)
            {
                var weapon=array[i];var data=weapon?.data;if(data==null)continue;
                if(donor!=null&&data.Pointer==donor.Pointer)
                {if(weapons.ContainsKey(weapon!.Pointer))weapons[weapon.Pointer]=vehicle.Pointer;continue;}
                if(NativeNameReads.Name(data)!="TWD_breda38_belt")continue;
                var barrels=weapon!.firePosMulti;if(barrels==null||barrels.Length!=2)continue;
                var desired=GetDonor();weapons[weapon.Pointer]=vehicle.Pointer;weapon.data=desired;weapon.ApplyData();
            }
        }
        catch(Exception ex){Plugin.Logger.LogWarning("CV native twin setup deferred: "+ex.Message);}
    }
    private static bool Applies(IntPtr gun,IntPtr owner,string? id,string? model)
    {
            if(!identities.TryGetValue(gun,out var state))
            {
                if(identities.Count>=IdentityLimit)identities.Clear();
                identities[gun]=state=new();
            }
            if(state.Owner!=owner||state.Id!=id||state.Model!=model)
            {
                state.Owner=owner;state.Id=id;state.Model=model;
                state.Applies=IsCV(id)||IsCV(model);
            }
            return state.Applies;
    }
    private static bool IsCV(string? name)
    {string value=AircraftVolleyPolicy.CanonicalPlane(name??"");return value is "CV33" or "CV35";}
    private static bool UnownedCandidate(TurretGun gun)
    {
        var array=gun.weapons;if(array==null)return false;
        for(int i=0;i<array.Length;i++)
        {
            var weapon=array[i];var data=weapon?.data;
            if(data!=null&&NativeNameReads.Name(data)=="TWD_breda38_belt"&&weapon!.firePosMulti is {} barrels&&barrels.Length==2)return true;
        }
        return false;
    }
    internal static void Reapply(TurretWeapon weapon)
    {
        if(weapon==null||!weapons.ContainsKey(weapon.Pointer))return;
        var desired=GetDonor();var current=weapon.data;
        if(current==null||current.Pointer!=desired.Pointer)
        {
            // A private capacity/loadout clone with the correct donor name was
            // accepted by the old code; do not replace its independent stock.
            if(current!=null&&NativeNameReads.Name(current)==DonorName)return;
            weapon.data=desired;weapon.ApplyData();
        }
    }
    internal static void Forget(Vehicle vehicle)
    {
        // Remove does not invalidate Dictionary enumerators on .NET 6.
        foreach(var pair in weapons)if(pair.Value==vehicle.Pointer)weapons.Remove(pair.Key);
        foreach(var pair in identities)if(pair.Value.Owner==vehicle.Pointer)identities.Remove(pair.Key);
    }

}
[HarmonyPatch(typeof(TurretGun), "Awake")]
internal static class CVAwakePatch
{
	private static void Prefix(TurretGun __instance)
	{
		NativeCVMG.Reset(__instance);NativeCVMG.Prepare(__instance);
	}
}
[HarmonyPatch(typeof(TurretGun), "Start")]
internal static class CVStartPatch
{
	private static void Prefix(TurretGun __instance)
	{
		NativeCVMG.Reset(__instance);NativeCVMG.Prepare(__instance);
	}
}
[HarmonyPatch(typeof(TurretGun), "Shoot")]
internal static class CVShootPatch
{
	private static void Prefix(TurretGun __instance)
	{
		NativeCVMG.Prepare(__instance);
	}
}
[HarmonyPatch(typeof(TurretWeapon), "ApplyData")]
internal static class CVDataPatch
{
	private static void Postfix(TurretWeapon __instance)
	{
		NativeCVMG.Reapply(__instance);
	}
}
[HarmonyPatch(typeof(Vehicle), "OnDestroy")]
internal static class CVForgetPatch
{
	private static void Prefix(Vehicle __instance)
	{
		NativeCVMG.Forget(__instance);
	}
}
