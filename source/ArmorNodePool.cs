using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// Only empty shells live here. A marker that acquired a damage owner belongs
// to that vehicle forever. A synthetic batch has no damage owner and may
// return its empty GameObject after its old collider ID has been retired.
internal static class ArmorNodePool
{
    private readonly record struct Slot(GameObject Object,MeshCollider Collider);
    private readonly record struct Retired(GameObject Object,MeshCollider Collider,int Frame);
    private static readonly Stack<Slot> ready=new(Capacity);
    private static readonly Queue<Retired> retired=new(Capacity);
    internal const int Capacity=128;
    private static GameObject? root;
    private static bool failed;
    private static int lastUse;
    internal static void Start(Transform parent)
    {
        if(root!=null||failed)return;
        try
        {
            root=M4SplitHatch.Child("RO empty armor nodes",parent);
            root.SetActive(false);
        }
        catch(Exception e){Fail(e);}
    }
    private static void Fail(Exception e)
    {
        failed=true;
        Compatibility.Report(nameof(ArmorNodePool),"empty query nodes","FALLBACK",e.GetType().Name+"; create on demand");
    }
    internal static void Clear()
    {
        ready.Clear();retired.Clear();failed=false;
        if(root!=null)Object.Destroy(root);
        root=null;
    }
    internal static void Prepare()
    {
        if(failed||ready.Count>=Capacity||root==null)return;
        GameObject? obj=null;
        try
        {
            if(retired.TryPeek(out var old)&&old.Frame!=Time.frameCount&&old.Collider==null)
            {
                retired.Dequeue();obj=old.Object;
                if(obj==null)return;
                if(obj.activeSelf||obj.transform.parent!=root.transform||obj.transform.childCount!=0||
                   obj.GetComponents<Component>().Length!=1)
                {Object.Destroy(obj);return;}
            }
            else
            {
                if(ready.Count+retired.Count>=Capacity)return;
                obj=M4SplitHatch.Child("RO standby",root.transform);
                obj.SetActive(false);
            }
            var collider=obj.AddComponent<MeshCollider>();
            collider.enabled=false;
            ready.Push(new(obj,collider));
        }
        catch(Exception e){if(obj!=null)Object.Destroy(obj);Fail(e);}
    }
    internal static void Refill()
    {
        // A miss is always synchronous. Do no background work on a long
        // frame or during a spawn burst. Never queue work per vehicle.
        if(!failed&&ready.Count<Capacity&&Time.unscaledDeltaTime<.017f&&Time.frameCount-lastUse>2)
            Prepare();
    }
    internal static GameObject? Rent(string name,Transform parent,out MeshCollider? collider)
    {
        collider=null;
        if(failed||!ready.TryPop(out var slot))return null;
        var obj=slot.Object;
        try
        {
            if(obj==null)return null;
            var t=obj.transform;
            var scene=parent.gameObject.scene;
            if(slot.Collider==null||obj.activeSelf||slot.Collider.enabled||slot.Collider.sharedMesh!=null||
                root==null||t.parent!=root.transform||!scene.isLoaded)
            {Object.Destroy(obj);return null;}
            lastUse=Time.frameCount;
            obj.name=name;
            t.SetParent(parent,false);
            if(t.parent!=parent||obj.scene.handle!=scene.handle)
                throw new InvalidOperationException("Armor pool scene transfer");
            collider=slot.Collider;
            return obj;
        }
        catch(Exception e){if(obj!=null)Object.Destroy(obj);Fail(e);return null;}
    }
    // Caller has already removed every batch forwarding/clone entry. Only
    // detach from an isolated query root, never from a dying vehicle tree.
    internal static bool RetireBatch(MeshCollider collider,Transform frame)
    {
        if(failed||root==null||retired.Count>=32)return false;
        try
        {
            if(frame==null||frame.parent!=null||collider.transform.parent!=frame)return false;
            var obj=collider.gameObject;
            if(!obj.scene.isLoaded||obj.activeSelf||collider.enabled||obj.transform.childCount!=0||
                obj.GetComponents<Component>().Length!=2)return false;
            collider.sharedMesh=null;collider.sharedMaterial=null;
            var t=obj.transform;
            t.SetParent(root.transform,false);
            if(t.parent!=root.transform)return false;
            t.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            t.localScale=Vector3.one;obj.layer=0;obj.name="RO standby";
            Object.Destroy(collider);
            retired.Enqueue(new(obj,collider,Time.frameCount));
            return true;
        }
        catch(Exception e){Fail(e);return false;}
    }
}
