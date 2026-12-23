using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Query actors need not be children of the destructible model. Retire just
// the markers on the actual loose roots, preserving static lower shields.
internal static class FixedGunWreck
{
    private sealed record Entry(Transform Source,GameObject Marker);
    private static readonly Dictionary<IntPtr,List<Entry>> byOwner=new();
    // Type 1 LOD1 still has its own barrel, cradle and shield. LOD2 merges
    // everything. Keep the stock near (including the native loose parts),
    // and use only the three surviving LOD1 supports for both distant bands.
    private const string Type1Root="jap_47mm_type1_gun";
    private sealed record Type1State(LODGroup Group,LOD[] Original,(Renderer Part,bool Hidden)[] Hidden);
    private static readonly Dictionary<IntPtr,Type1State> type1=new();
    private static readonly Dictionary<IntPtr,LODGroup> nearOnly=new();

    private static void RestoreType1(Type1State state)
    {
        try
        {
            if(state.Group!=null)state.Group.SetLODs(state.Original);
        }
        finally
        {
            foreach(var (part,hidden) in state.Hidden)
                if(part!=null)part.forceRenderingOff=hidden;
        }
    }

    private static void Type1Display(Vehicle owner,Transform root)
    {
        var group=owner.GetComponent<LODGroup>();
        if(group==null)return;
        var original=group.GetLODs().ToArray();
        if(original.Length<2)return;
        var supports=new List<Renderer>();
        foreach(var part in new[]{"base","leg_left","leg_right"})
        {
            var child=root.Find(part+"/"+part+"_LOD");
            if(child!=null && child.GetComponent<Renderer>() is {} renderer && renderer!=null)
                supports.Add(renderer);
        }
        if(supports.Count!=3)throw new InvalidOperationException("Type 1 wreck support mesh missing");
        // Removed LOD renderers may become independent. Suppress them even
        // if the gun pivot has already been detached from the vehicle.
        var hidden=new List<(Renderer Part,bool Hidden)>();
        void Hide(Renderer? part)
        {
            if(part==null || supports.Any(x=>x==part) || hidden.Any(x=>x.Part==part))return;
            hidden.Add((part,part.forceRenderingOff));
        }
        foreach(var level in original.Skip(1))
        {
            if(level.renderers==null)continue;
            foreach(var part in level.renderers)Hide(part);
        }
        var far=root.Find("base/base_LOD2");
        if(far!=null)Hide(far.GetComponent<Renderer>());
        var state=new Type1State(group,original,hidden.ToArray());
        try
        {
            foreach(var (part,_) in hidden)part.forceRenderingOff=true;
            var mid=new LOD(original[^1].screenRelativeTransitionHeight,supports.ToArray());
            group.SetLODs(new[]{original[0],mid});
            type1[owner.Pointer]=state;
        }
        catch {RestoreType1(state);throw;}
    }

    // Other audited far meshes include the gun and the non-detachable
    // base together. On a wreck extend the preceding split LOD to the same
    // culling threshold. Leave the near levels and nested LOD groups alone.
    private sealed record SavedLevel(LODGroup Group,LOD Last,float MidThreshold,Renderer Merged,bool WasHidden);
    private static readonly Dictionary<IntPtr,SavedLevel> farLevels=new();
    private static void Restore(SavedLevel saved)
    {
        try
        {
            if(saved.Group==null)return;
            var current=saved.Group.GetLODs();
            if(current.Length!=2)return;
            var mid=current[1];
            mid.screenRelativeTransitionHeight=saved.MidThreshold;
            saved.Group.SetLODs(new[]{current[0],mid,saved.Last});
        }
        finally
        {
            if(saved.Merged!=null)saved.Merged.forceRenderingOff=saved.WasHidden;
        }
    }
    private static void WreckDisplay(Vehicle owner,bool wreck)
    {
        var id=owner.Pointer;
        if(nearOnly.TryGetValue(id,out var forced))
        {
            if(!wreck){if(forced!=null)forced.ForceLOD(-1);nearOnly.Remove(id);}
            return;
        }
        if(type1.TryGetValue(id,out var gun))
        {
            if(!wreck){RestoreType1(gun);type1.Remove(id);}
            return;
        }
        if(farLevels.TryGetValue(id,out var saved))
        {
            if(!wreck){Restore(saved);farLevels.Remove(id);}
            return;
        }
        if(!wreck)return;
        // The prefab node survives detachment and does not depend on the
        // localized or runtime instance name.
        var root=owner.transform.Find(Type1Root);
        if(root!=null)
        {
            try{Type1Display(owner,root);}
            catch(Exception error)
            {
                // A different prefab revision may not have separate supports.
                // Its nearest level follows the actual detached parts.
                var fallback=owner.GetComponent<LODGroup>();
                if(fallback==null)throw;
                fallback.ForceLOD(0);
                nearOnly[id]=fallback;
                Compatibility.Error("Type 1 wreck LOD","using near level",error);
            }
            return;
        }
        if(GroundWeaponPolicy.Normalize(owner.gameObject.name)!="BATTLESHIPUSA1")return;
        const string path="New Orleans Class Heavy Cruiser/hull_LOD2";
        var group=owner.GetComponent<LODGroup>();
        var far=owner.transform.Find(path);
        if(group==null||far==null)return;
        var levels=group.GetLODs();
        if(levels.Length!=3)return;
        var last=levels[2];var mid=levels[1];
        var renderers=last.renderers;
        if(renderers==null||renderers.Length!=1||renderers[0]==null||renderers[0].transform!=far)return;
        const string retained="hull_LOD1";
        if(mid.renderers==null||!mid.renderers.Any(r=>r!=null&&r.name==retained))return;
        // A renderer removed from a LODGroup can draw independently.
        var merged=renderers[0];
        saved=new(group,last,mid.screenRelativeTransitionHeight,merged,merged.forceRenderingOff);
        try
        {
            merged.forceRenderingOff=true;
            mid.screenRelativeTransitionHeight=last.screenRelativeTransitionHeight;
            group.SetLODs(new[]{levels[0],mid});
            farLevels[id]=saved;
        }
        catch { Restore(saved);throw; }
    }
    internal static void CheckDisabled(Vehicle owner,bool detaching=false)
    {
        if(owner.life<=0)SetWreck(owner,true);
        else if((detaching||owner.IsDisabled()) && !type1.ContainsKey(owner.Pointer) && owner.transform.Find(Type1Root)!=null)
            SetWreck(owner,true);
    }
    internal static void Bind(Vehicle owner,IEnumerable<(Transform Source,string Name,GameObject? Marker)> parts)
    {
        CheckDisabled(owner);
        var loose=owner.loosePartsOnInternalExplosion;
        if(loose==null||loose.Length==0)return;
        var roots=loose.Where(g=>g!=null).Select(g=>g.transform).ToArray();
        var entries=new List<Entry>();
        foreach(var (source,name,known) in parts)
        {
            if(!roots.Any(root=>source==root||source.IsChildOf(root)))continue;
            var marker=known!=null?known:GroundArmorGeometry.Marker(source,name)?.gameObject;
            if(marker!=null)entries.Add(new(source,marker));
        }
        if(entries.Count==0)return;
        byOwner[owner.Pointer]=entries;
        if(owner.life<=0||type1.ContainsKey(owner.Pointer))SetWreck(owner,true);
    }
    internal static void SetWreck(Vehicle owner,bool wreck)
    {
        try{WreckDisplay(owner,wreck);}
        catch(Exception error){Compatibility.Error("Fixed gun wreck LOD",owner.name_id,error);}
        if(!byOwner.TryGetValue(owner.Pointer,out var entries))return;
        try
        {
            foreach(var e in entries)
            {
                if(e.Marker==null)continue;
                bool enable=!wreck&&e.Source!=null&&e.Source.IsChildOf(owner.transform);
                if(e.Marker.activeSelf==enable)continue;
                ArmorMotionBatch.ChangingActivity(e.Marker.Pointer,enable);
                e.Marker.SetActive(enable);
            }
        }
        catch(Exception error){Compatibility.Error("Fixed gun wreck",owner.name_id,error);}
    }
    internal static void Forget(Vehicle owner)
    {
        nearOnly.Remove(owner.Pointer);
        type1.Remove(owner.Pointer);
        farLevels.Remove(owner.Pointer);
        byOwner.Remove(owner.Pointer);
    }
    internal static void Clear()
    {
        foreach(var group in nearOnly.Values)
            try{if(group!=null)group.ForceLOD(-1);}
            catch(Exception error){Compatibility.Error("Type 1 wreck LOD","release",error);}
        nearOnly.Clear();
        foreach(var state in type1.Values)
            try{RestoreType1(state);}
            catch(Exception error){Compatibility.Error("Type 1 wreck LOD","restore",error);}
        type1.Clear();
        foreach(var saved in farLevels.Values)
            try{Restore(saved);}
            catch(Exception error){Compatibility.Error("Fixed gun wreck LOD","restore",error);}
        farLevels.Clear();
        byOwner.Clear();
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDisableVehicle))]
internal static class FixedGunDisabled
{
    private static void Postfix(Vehicle __instance)
    {
        FixedGunWreck.CheckDisabled(__instance);
    }
}
// The normal destruction coroutine does not call LoosePartsFXImmediate.
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.LoosePartsFX))]
internal static class FixedGunLooseSequence
{
    private static void Postfix(Vehicle __instance)
    {
        FixedGunWreck.CheckDisabled(__instance,true);
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.LoosePartsFXImmediate))]
internal static class FixedGunDetached
{
    private static void Postfix(Vehicle __instance)=>FixedGunWreck.SetWreck(__instance,true);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnRepaired))]
internal static class FixedGunRepaired
{
    private static void Postfix(Vehicle __instance)=>FixedGunWreck.SetWreck(__instance,false);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class FixedGunRemoved
{
    private static void Prefix(Vehicle __instance)=>FixedGunWreck.Forget(__instance);
}
