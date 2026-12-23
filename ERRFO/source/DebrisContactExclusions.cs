using UnityEngine;

namespace ERRFO;

// Shared, build-once discovery and debris-only filtering for invisible native
// opening caps. No scene scan or per-piece/per-frame allocation.
internal static class DebrisContactExclusions
{
    internal static bool VirtualOpenRoof(string name)=>name==GroundArmorGeometry.Prefix+"Open turret roof 6 mm"
        ||name==GroundArmorGeometry.Prefix+"Open turret forward cap 6 mm";
    internal static IEnumerable<T> Shapes<T>(Transform parent) where T:Collider
    {
        // Include disabled preserved contacts: the stock driving/LOD script
        // can reactivate them after the first nearby shot built this cache.
        foreach(var collider in parent.GetComponents<T>())
            if(collider!=null&&!collider.isTrigger&&!ArmorCollision.IsQueryOnly(collider))yield return collider;
        for(int i=0;i<parent.childCount;i++)
        {
            var child=parent.GetChild(i);if(!ArmorCollision.IsContactHull(child))continue;
            foreach(var collider in child.GetComponents<T>())
                if(collider!=null&&!collider.isTrigger&&!ArmorCollision.IsQueryOnly(collider))yield return collider;
        }
    }
    internal static void Exclude(Collider target)
    {
        if(target==null||target.isTrigger||ArmorCollision.IsQueryOnly(target))return;
        int mask=1<<MachineGunDebrisBudget.Layer;
        target.includeLayers=(LayerMask)(target.includeLayers.value&~mask);
        target.excludeLayers=(LayerMask)(target.excludeLayers.value|mask);
        target.layerOverridePriority=Math.Max(1,target.layerOverridePriority);
    }

    internal static bool ReplaceBox(Transform? parent, Vector3 center,List<Collider> replaced)
    {
        if(parent==null)return false;
        var contacts=Shapes<BoxCollider>(parent).Where(Matches).ToArray();
        // The query original may have been resized/retired by the armor pass;
        // the preserved contact copy still has the stock solid opening cap.
        if(contacts.Length==0&&!parent.GetComponents<BoxCollider>().Any(Matches))return false;
        replaced.AddRange(contacts);
        return true;

        bool Matches(BoxCollider box) => box != null && !box.isTrigger && (box.center - center).sqrMagnitude < .0004f;
    }

    internal static bool ReplaceMesh(Transform? parent, string name,List<Collider> replaced)
    {
        if(parent==null)return false;
        var contacts=Shapes<MeshCollider>(parent).Where(c=>c.sharedMesh?.name==name).ToArray();
        if(contacts.Length==0&&!parent.GetComponents<MeshCollider>().Any(c=>c!=null&&c.sharedMesh?.name==name))return false;
        replaced.AddRange(contacts);
        return true;
    }

}
