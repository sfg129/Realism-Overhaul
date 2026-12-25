using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// Extend only spawned instances. Shared prefabs/weapon data remain unchanged.
internal static class CannonWeaponExtension
{
    private sealed class Snapshot
    {
        internal readonly TurretGun Gun;
        internal readonly Il2CppReferenceArray<TurretWeapon> Weapons;
        internal readonly Il2CppStructArray<byte> Combined;
        internal readonly byte Count;
        internal readonly short Selected;
        internal readonly IntPtr Vehicle;
        internal readonly List<(TurretWeapon Weapon, TurretWeaponData Data, Il2CppReferenceArray<Transform> Positions, Transform FirePos)> Modified = new();
        internal readonly List<TurretWeaponData> Owned = new();
        internal readonly List<GameObject> OwnedMuzzles = new();
        internal Snapshot(TurretGun gun,Vehicle vehicle) { Gun=gun; Vehicle=vehicle.Pointer; Weapons=gun.weapons; Combined=gun.combinedFireWeapons; Count=gun.wpCount; Selected=gun.selectedWeapon_id; }
    }
    private static readonly Dictionary<IntPtr, Snapshot> prepared = new();
    private static readonly PropertyInfo[] fields = typeof(TurretWeapon).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0).ToArray();
    internal static void RefreshPreparedSlots(TurretGun gun)
    {
        if(prepared.TryGetValue(gun.Pointer,out var state)&&state.OwnedMuzzles.Count==0)RefreshSlots(gun);
    }
    internal static void Prepare(TurretGun gun, Vehicle vehicle)
    {
        if (!AircraftCannonData.Ready || gun.weapons == null) return;
        if (prepared.TryGetValue(gun.Pointer,out var existing))
        { if(existing.OwnedMuzzles.Count==0) RefreshSlots(gun); return; }
        string plane = AircraftVolleyPolicy.CanonicalPlane(CampaignAircraft.ProfileName(vehicle));
        if (plane.Length==0) plane=AircraftVolleyPolicy.CanonicalPlane(vehicle.gameObject.name);
        if(plane is "I16" or "ZeroDrivable")CampaignAircraft.EnsureBattle();
        plane=AircraftVolleyPolicy.ResolvePlane(plane);
        string donor = plane is "BF-109E3" or "BF-109E4" or "FW190A5" ? "TWD_MG151_20_mag40_multi"
            : plane == "FW190F8-R3" ? "TWD_30mm_mk108_multi"
            : plane == "ZeroDrivableCannons" ? "TWD_type97_at_mag7"
            : plane == "G3M" ? "TWD_type99_20mm_mag20"
            : plane is "Macchi_MC200" or "Macchi_MC202" ? "TWD_breda_SAFATs_belt_multi"
            : plane == "MB-152" ? "TWD_Browning30Cal_multi"
            : plane == "Ki30" ? "TWD_type97_belt"
            : plane=="A6M2"?"TWD_type92_mag_multi"
            : plane is "I153" or "I153 RBS-82" or "I15" or "I15 RBS-82" or "I16 1937" or "I16 1939" or "I16 1942" ? "TWD_dp28_mag49_multi" : "";
        if (donor.Length==0) return;
        var original = gun.weapons.FirstOrDefault(w=>w?.data?.name==donor);
        if (original == null) return; // A separate rear turret has no donor.
        var state = new Snapshot(gun,vehicle); prepared.Add(gun.Pointer,state);
        try
        {
            state.Modified.Add((original,original.data,original.firePosMulti,original.firePos));
            if(plane=="A6M2")
            {
                if(original.firePosMulti?.Length!=4||gun.weapons.Length!=1)
                    throw new CompatibilityMismatchException("A6M four-gun layout changed");
                var ordered=original.firePosMulti.OrderBy(p=>MathF.Abs(vehicle.transform.InverseTransformPoint(p.position).x)).ToArray();
                if(MathF.Abs(vehicle.transform.InverseTransformPoint(ordered[1].position).x)>.4f
                    ||MathF.Abs(vehicle.transform.InverseTransformPoint(ordered[2].position).x)<1.5f)
                    throw new CompatibilityMismatchException("A6M nose/wing muzzle grouping changed");
                var template=CampaignAircraft.CannonTemplate();var extra=new TurretWeapon();
                foreach(var field in fields)field.SetValue(extra,field.GetValue(template));
                extra.data=CloneData(template.data,AircraftCannonData.Type99FixedWeapon,state);
                extra.fireFx_instance=null;extra.fireFx_loaded=false;extra.fireFxContinuous_instance=null;extra.fireFxContinuous_loaded=false;
                extra.firePosMulti=new Il2CppReferenceArray<Transform>(ordered.Skip(2).ToArray());extra.firePos=ordered[2];
                extra.ApplyData();AircraftCannonData.Bind(extra);
                original.firePosMulti=new Il2CppReferenceArray<Transform>(ordered.Take(2).ToArray());original.firePos=ordered[0];
                gun.weapons=new Il2CppReferenceArray<TurretWeapon>(new[]{original,extra});
                gun.combinedFireWeapons=new Il2CppStructArray<byte>(new byte[]{0,1});RefreshSlots(gun);
                CampaignAircraft.Commit(vehicle,plane);
            }
            else if(plane is "I16 1937" or "I16 1939" or "I16 1942")
            {
                if(original.firePosMulti?.Length!=2||original.firePosMulti.Any(p=>p==null))
                    throw new CompatibilityMismatchException("I16 native nose pair changed");
                var nose=original.firePosMulti.OrderByDescending(p=>vehicle.transform.InverseTransformPoint(p.position).x).ToArray();
                for(int i=0;i<2;i++)if(Vector3.Distance(vehicle.transform.InverseTransformPoint(nose[i].position),new Vector3(i==0?.22f:-.216f,2.331f,2.6425f))>.12f)
                    throw new CompatibilityMismatchException("I16 native muzzle/model coordinates changed");
                var wings=new Transform[2];
                for(int i=0;i<2;i++)
                {
                    var anchor=new GameObject("ERRFO_I16_wing_ShKAS_"+(i==0?"R":"L"));state.OwnedMuzzles.Add(anchor);
                    anchor.transform.SetParent(vehicle.transform,false);
                    // Native wing-gun tube centres: +/-1.493,1.449,2.121.
                    anchor.transform.localPosition=new Vector3(i==0?1.493f:-1.493f,1.449f,2.155f);
                    // Wing muzzles sit 0.882 m below the nose pair. Harmonize
                    // their vertical firing lines at 150 m before setting horizontal convergence.
                    float noseHeight=vehicle.transform.InverseTransformPoint(nose[i].position).y;
                    float correction=Mathf.Atan2(noseHeight-anchor.transform.localPosition.y,150f)*Mathf.Rad2Deg;
                    anchor.transform.rotation=nose[i].rotation*Quaternion.Euler(-correction,0,0);wings[i]=anchor.transform;
                }
                if(plane=="I16 1937")
                {
                    original.data=CloneData(original.data,AircraftVariantPolicy.I16WingWeapon,state);
                    original.firePosMulti=new Il2CppReferenceArray<Transform>(wings);original.firePos=wings[0];
                    gun.weapons=new Il2CppReferenceArray<TurretWeapon>(gun.weapons.Where(w=>w.data.name!="TWD_RBS-82Rocket").ToArray());
                    gun.combinedFireWeapons=new Il2CppStructArray<byte>(0);gun.selectedWeapon_id=0;
                }
                else
                {
                    // Independent native weapon instances give the two groups
                    // separate cadence, ammunition, audio sources and stop state.
                    var extra=new TurretWeapon();
                    foreach(var field in fields)field.SetValue(extra,field.GetValue(original));
                    extra.data=CloneData(original.data,AircraftVariantPolicy.I16WingWeapon,state);
                    extra.fireFx_instance=null;extra.fireFx_loaded=false;extra.fireFxContinuous_instance=null;extra.fireFxContinuous_loaded=false;
                    extra.firePosMulti=new Il2CppReferenceArray<Transform>(wings);extra.firePos=wings[0];extra.ApplyData();
                    original.firePosMulti=new Il2CppReferenceArray<Transform>(nose);original.firePos=nose[0];
                    var old=gun.weapons.ToArray();int donorIndex=Array.FindIndex(old,w=>w.Pointer==original.Pointer);
                    var ordered=old.Take(donorIndex+1).Concat(new[]{extra}).Concat(old.Skip(donorIndex+1)).ToArray();
                    var combined=gun.combinedFireWeapons?.ToArray()??Array.Empty<byte>();
                    gun.weapons=new Il2CppReferenceArray<TurretWeapon>(ordered);
                    // Preserve existing rocket selection and All Weapons membership.
                    var remapped=combined.Select(i=>(int)i>donorIndex?(byte)(i+1):i).ToList();
                    if(combined.Contains((byte)donorIndex))remapped.Add(checked((byte)(donorIndex+1)));
                    else if(combined.Length==0)remapped.AddRange(new[]{checked((byte)donorIndex),checked((byte)(donorIndex+1))});
                    gun.combinedFireWeapons=new Il2CppStructArray<byte>(remapped.OrderBy(i=>i).ToArray());
                    if(gun.selectedWeapon_id>donorIndex)gun.selectedWeapon_id++;
                    I16WeaponGroup.Register(gun);
                }
                RefreshSlots(gun);CampaignAircraft.Commit(vehicle,plane);
            }
            else if (plane is "I153" or "I153 RBS-82" or "I15" or "I15 RBS-82")
            {
                if (original.firePosMulti == null || original.firePosMulti.Length != 2
                    || original.firePosMulti.Any(p => p == null))
                    throw new InvalidOperationException("I-153 native upper muzzle pair changed");
                var upper = original.firePosMulti.OrderByDescending(p => vehicle.transform.InverseTransformPoint(p.position).x).ToArray();
                for (int i=0;i<2;i++)
                {
                    var position=vehicle.transform.InverseTransformPoint(upper[i].position);
                    if (Vector3.Distance(position,new Vector3(i==0?.2041f:-.2026f,2.423f,2.363f))>.12f)
                        throw new InvalidOperationException("I-153 muzzle/model coordinates changed; lower-pair extension skipped");
                }
                var expanded = new Transform[4] { upper[0],upper[1],null!,null! };
                for(int i=0;i<2;i++)
                {
                    var anchor=new GameObject("ERRFO_I153_ShKAS_lower_"+(i==0?"R":"L"));
                    state.OwnedMuzzles.Add(anchor);
                    anchor.transform.SetParent(vehicle.transform,false);
                    // Centres of the native front-panel oval firing channels,
                    // measured from current mesh; 35 mm ahead of outer face.
                    anchor.transform.localPosition=new Vector3(i==0?.44875f:-.44875f,1.7657f,plane is "I15" or "I15 RBS-82"?2.37f:2.47f);
                    // Lower guns are 0.6573 m below the native pair. Match its
                    // vertical line at 300 m before setting horizontal convergence.
                    anchor.transform.rotation=upper[i].rotation*Quaternion.Euler(-.126f,0,0);
                    expanded[2+i]=anchor.transform;
                }
                original.firePosMulti=new Il2CppReferenceArray<Transform>(expanded);
            }
            else if (plane=="FW190A5")
            {
                if (original.firePosMulti.Length!=4) throw new InvalidOperationException("A5 four-cannon baseline changed");
                // Sort by actual root-local wing distance, never assume the
                // serialized muzzle order. Preserve original ordering within pairs.
                var inside=Enumerable.Range(0,4).OrderBy(i=>MathF.Abs(vehicle.transform.InverseTransformPoint(original.firePosMulti[i].position).x)).Take(2).ToHashSet();
                var inner=original.firePosMulti.Where((p,i)=>inside.Contains(i)).ToArray();
                var outer=original.firePosMulti.Where((p,i)=>!inside.Contains(i)).ToArray();
                var extra=new TurretWeapon();
                foreach(var field in fields) field.SetValue(extra,field.GetValue(original));
                extra.fireFx_instance=null; extra.fireFx_loaded=false;
                extra.fireFxContinuous_instance=null; extra.fireFxContinuous_loaded=false;
                extra.firePosMulti=new Il2CppReferenceArray<Transform>(outer); extra.firePos=outer[0];
                extra.data=CloneData(original.data,AircraftCannonData.MgffMWeapon,state);
                // A new native TurretWeapon has no initialized ammunition
                // array on some Awake/AcquireAmmo paths. Copy its data before
                // binding private rounds or counting native selector rows.
                extra.ApplyData();
                AircraftCannonData.Bind(extra);
                original.firePosMulti=new Il2CppReferenceArray<Transform>(inner); original.firePos=inner[0];
                int index=gun.weapons.Length;
                gun.weapons=new Il2CppReferenceArray<TurretWeapon>(gun.weapons.Concat(new[]{extra}).ToArray());
                RefreshSlots(gun);
                var previous=gun.combinedFireWeapons?.ToArray() ?? Array.Empty<byte>();
                int donorIndex=Array.FindIndex(state.Weapons.ToArray(),w=>w.Pointer==original.Pointer);
                // Only add the external pair to the same Allweapon group that
                // already includes its original donor; don't add to other seats.
                if (previous.Contains((byte)donorIndex))
                    gun.combinedFireWeapons=new Il2CppStructArray<byte>(previous.Concat(new[]{checked((byte)index)}).ToArray());
                OrderA5(gun);
            }
            else
            {
                if(plane=="Ki30" && (gun.weapons.Length!=1 || original.firePosMulti?.Length!=1))
                    throw new InvalidOperationException("Ki30 single-gun station layout changed");
                string name=plane=="Ki30"?(gun.TryCast<TurretMG>() != null ? JapaneseAircraftPolicy.Ki30RearWeapon : JapaneseAircraftPolicy.Ki30FrontWeapon)
                    : plane=="FW190F8-R3"?AircraftCannonData.Mk103Weapon
                    : plane=="ZeroDrivableCannons"?AircraftCannonData.Type99FixedWeapon
                    : plane=="G3M"?AircraftCannonData.Type99RearWeapon
                    : plane is "Macchi_MC200" or "Macchi_MC202"?AircraftCannonData.BredaWeapon
                    : plane=="MB-152"?AircraftCannonData.MacWeapon:plane=="BF-109E4"?AircraftCannonData.MgffMWeapon:AircraftCannonData.MgffWeapon;
                original.data=CloneData(original.data,name,state); AircraftCannonData.Bind(original);
            }
            // A deferred registration may create the extra guns after MGConvergence.Start.
            if(state.OwnedMuzzles.Count!=0) AircraftConvergence.Align(gun);
        }
        catch { Restore(gun); CampaignAircraft.Restore(vehicle); throw; }
    }
    private static void OrderA5(TurretGun gun)
    {
        var old=gun.weapons.ToArray();
        var selected=gun.selectedWeapon_id>=0 && gun.selectedWeapon_id<old.Length ? old[gun.selectedWeapon_id] : null;
        static int Rank(TurretWeapon w) => w.data.name == "TWD_mg17_multi" ? 0
            : w.data.name == "TWD_MG151_20_mag40_multi" ? 1
            : w.data.name == AircraftCannonData.MgffMWeapon ? 2 : 3;
        var ordered=old.OrderBy(Rank).ToArray();
        int NewIndex(int i) => Array.FindIndex(ordered,w=>w.Pointer==old[i].Pointer);
        var combined=gun.combinedFireWeapons?.ToArray();
        gun.weapons=new Il2CppReferenceArray<TurretWeapon>(ordered);
        if(combined!=null) gun.combinedFireWeapons=new Il2CppStructArray<byte>(combined
            .Where(i=>i<old.Length).Select(i=>checked((byte)NewIndex(i))).ToArray());
        if(selected!=null) gun.selectedWeapon_id=checked((short)Array.FindIndex(ordered,w=>w.Pointer==selected.Pointer));
        RefreshSlots(gun);
    }
    internal static void RefreshSlots(TurretGun gun)
    {
        if (!prepared.ContainsKey(gun.Pointer) || gun.weapons == null) return;
        int count=0;
        foreach(var weapon in gun.weapons)
        {
            var ammo=weapon?.ammos;
            if(ammo==null || ammo.Length==0) ammo=weapon?.data?.ammos;
            count=checked(count+(ammo?.Length ?? 0));
        }
        if(count>byte.MaxValue) throw new InvalidOperationException("Too many aircraft ammunition selector rows");
        // Native SelectAmmo/GUI read this flattened ammunition count, not
        // weapons.Length. Other initialization paths can overwrite the cache
        // after the extra cannon pair was appended.
        gun.wpCount=(byte)count;
    }
    private static TurretWeaponData CloneData(TurretWeaponData original,string name,Snapshot state)
    {
        var copy=UnityEngine.Object.Instantiate(original); copy.name=name; state.Owned.Add(copy);
        return copy;
    }
    internal static void Restore(TurretGun gun)
    {
        if (!prepared.Remove(gun.Pointer,out var state)) return;
        I16WeaponGroup.Remove(gun);
        state.Gun.weapons=state.Weapons; state.Gun.wpCount=state.Count; state.Gun.combinedFireWeapons=state.Combined; state.Gun.selectedWeapon_id=state.Selected;
        foreach(var row in state.Modified) { row.Weapon.data=row.Data; row.Weapon.firePosMulti=row.Positions; row.Weapon.firePos=row.FirePos; }
        foreach(var data in state.Owned) if(data!=null) UnityEngine.Object.Destroy(data);
        foreach(var muzzle in state.OwnedMuzzles) if(muzzle!=null) UnityEngine.Object.Destroy(muzzle);
    }
    internal static void Clear() { foreach(var state in prepared.Values.ToArray()) Restore(state.Gun); }
    internal static void RestorePointer(IntPtr gun) { if(prepared.TryGetValue(gun,out var state)) Restore(state.Gun); }
    internal static void RestoreVehicle(Vehicle vehicle) { foreach(var state in prepared.Values.Where(s=>s.Vehicle==vehicle.Pointer).ToArray()) Restore(state.Gun); }
}

// WeaponsCount is folded with UnityEngine.UI.Selectable.get_isPointerInside.
// Refresh the native cache at real turret lifecycle/use entries, never detour
// the shared byte getter. Awake/fire preparation also refreshes this cache.
[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.SelectAmmo))]
[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.OnUserInteractingRefresh))]
internal static class ExtendedCannonSelector
{
    private static void Prefix(TurretGun __instance) => CannonWeaponExtension.RefreshSlots(__instance);
}

[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.AcquireAmmo))]
[HarmonyPatch(typeof(TurretGun), nameof(TurretGun.Start))]
internal static class ExtendedCannonSelectorAfterLoad
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TurretGun __instance) => CannonWeaponExtension.RefreshSlots(__instance);
}
