using System.Text.Json;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Offline-fitted belt strips and wheel cylinders. They all stay on the native
// damage owner, but never enter vehicle contact solving or mass recomputation.
internal static class GroundTrackGeometry
{
    private const string Marker="ERRFO fitted track queries",CarrierName="ERRFO fitted track query";
    private sealed class Part
    {
        public string path{get;set;}="";
        public string rendererPath{get;set;}="";
        public string mesh{get;set;}="";
        public int vertices{get;set;}
        public bool added{get;set;}
        public string[] shapes{get;set;}=Array.Empty<string>();
        public bool[] endWheels{get;set;}=Array.Empty<bool>();
        public int side{get;set;}
        public Guard[] guards{get;set;}=Array.Empty<Guard>();
    }
    private sealed class Guard
    {public string path{get;set;}="";public string mesh{get;set;}="";public int vertices{get;set;}}
    private sealed class Layout
    {
        public string root{get;set;}="";public Part[] parts{get;set;}=Array.Empty<Part>();
        public Layout? alternate{get;set;}
    }
    private sealed class Shape
    {
        public float[][] v{get;set;}=Array.Empty<float[]>();public int[][] t{get;set;}=Array.Empty<int[]>();

    }
    private sealed class Data
    {public Layout[] models{get;set;}=Array.Empty<Layout>();public Dictionary<string,Shape> meshes{get;set;}=new();}
    private static Data? data;
    private static readonly HashSet<string> readRoots=new(StringComparer.Ordinal);
    private static Dictionary<string,Layout>? layouts;
    private static readonly Dictionary<string,Mesh> meshes=new(),mergedMeshes=new();
    private static readonly HashSet<string> warmed=new();
    private static readonly Dictionary<IntPtr,IntPtr[]> vehicles=new();
    private static readonly Dictionary<IntPtr,VehicleDamageableTrackPart[]> addedMotionParts=new();
    private static readonly HashSet<IntPtr> fitted=new();
    internal static bool Registered(VehicleDamagablePart part)=>fitted.Contains(part.Pointer);
    internal static void Forget(Vehicle v)
    {TrackQueryProxy.ForgetVehicle(v.Pointer);addedMotionParts.Remove(v.Pointer);if(vehicles.Remove(v.Pointer,out var parts))foreach(var part in parts){fitted.Remove(part);GroundTrackImpact.Forget(part);}}
    // Query frames may be detached from the visible vehicle hierarchy. Keep
    // only these two explicit added owners, so Start ordering never requires
    // a new vehicle-wide native-part scan or loses their mobility damage.
    internal static void AddMotionParts(GroundMotion.State state)
    {
        if(addedMotionParts.TryGetValue(state.Vehicle.Pointer,out var parts))
            foreach(var part in parts)state.AddPart(part);
    }
    private static void BindAddedMotion(Vehicle vehicle,VehicleDamageableTrackPart[] parts)
    {
        addedMotionParts[vehicle.Pointer]=parts;
        foreach(var part in parts)
        {
            if(!GroundGearProxies.Registered(vehicle,part))part.Initialize();
            if(!GroundGearProxies.Registered(vehicle,part))vehicle.RegisterDamageablePart(part);
        }
        if(GroundMotion.FindVehicle(vehicle) is {} state){AddMotionParts(state);state.SyncPool();}
    }
    private static readonly HashSet<Part> halfTrackBelts=new();
    // Only the explicit additional resource can create a missing belt owner.
    // The old disabled independent wheel/half-track prototype stays disabled.
    private static bool ExistingOwner(Part p)=>!p.added||halfTrackBelts.Contains(p)||p.path.StartsWith("ER2_Zrinyi/",StringComparison.Ordinal);
    private static Layout? Find(string id)
    {
        string key=GroundWeaponPolicy.Normalize(id);data??=new();layouts??=new(StringComparer.Ordinal);
        if(!readRoots.Contains(key))
        {
            var staged=new List<(Data Data,bool Extra)>();
            foreach(var source in new[]{"GroundTrackGeometry","HalfTrackBeltGeometry"})
            foreach(var chunk in VehicleGeometryStore.Read<Data>(source,key))
            {
                if(chunk.models.Length!=1||GroundWeaponPolicy.Normalize(chunk.models[0].root)!=key)throw new InvalidDataException("Per-vehicle running-gear scope");
                bool extra=source=="HalfTrackBeltGeometry";
                if(extra&&chunk.models.Any(m=>m.parts.Length!=2||m.parts.Any(p=>!p.added||p.shapes.Length!=9||!p.path.EndsWith("/ERRFO fitted belt owner",StringComparison.Ordinal))))throw new InvalidDataException("Half-track belt contract changed");
                staged.Add((chunk,extra));
            }
            if(staged.Sum(x=>x.Data.models.Length)>1)throw new InvalidDataException("Duplicate per-vehicle running gear");
            foreach(var entry in staged)
            {
                foreach(var layout in entry.Data.models){layouts.Add(key,layout);if(entry.Extra)foreach(var part in layout.parts)halfTrackBelts.Add(part);}
                foreach(var mesh in entry.Data.meshes)data.meshes.TryAdd(mesh.Key,mesh.Value);
            }
            readRoots.Add(key);
        }
        return layouts.GetValueOrDefault(key);
    }
    private static Mesh ShapeMesh(string key)
    {
        if(meshes.TryGetValue(key,out var mesh)&&mesh!=null)return mesh;
        var s=data!.meshes[key];
        // Half-track suspension is one disconnected triangle mesh in the old
        // underframe slot. Individual convex wheels retain the smaller budget.
        bool support = key.StartsWith("half-belt-suspension-",StringComparison.Ordinal);
        if(s.v.Length<4 || s.v.Length>(support?1100:128) || s.t.Length<4 || s.t.Length>(support?2166:252))throw new InvalidDataException("Track shape budget");
        if(key.StartsWith("half-belt-",StringComparison.Ordinal))
        {
            mesh=GroundArmorQueryBatch.SurfaceMesh("Half-track belt",key,s.v,s.t);
            mesh.name="ERRFO track query "+key;meshes[key]=mesh;return mesh;
        }
        mesh=new Mesh{name="ERRFO track query "+key,
            vertices=s.v.Select(v=>new Vector3(v[0],v[1],v[2])).ToArray(),
            triangles=s.t.SelectMany(t=>t).ToArray()};
        mesh.RecalculateBounds();
        RoofMeshCache.Keep(mesh);meshes[key]=mesh;return mesh;
    }
    internal static bool NeedsWarm(string id)=>Find(id) is {} layout&&layout.parts.Any(ExistingOwner)&&!warmed.Contains(GroundWeaponPolicy.Normalize(id));
    internal static void Warm(string id)
    {
        var layout=Find(id);if(layout==null)return;
        foreach(var key in layout.parts.Where(ExistingOwner).SelectMany(p=>p.shapes).Distinct())RoofMeshCache.Bake(ShapeMesh(key));
        if(layout.alternate is {} alternate)
            foreach(var key in alternate.parts.Where(ExistingOwner).SelectMany(p=>p.shapes).Distinct())RoofMeshCache.Bake(ShapeMesh(key));
        warmed.Add(GroundWeaponPolicy.Normalize(id));
        Plugin.Logger.LogInfo($"TRACK QUERY WARM: vehicle={id}");
    }
    internal static void ResetWarm()=>warmed.Clear();
    internal static Transform? Resolve(Transform root,string path)
    {
        var node=root;
        foreach(string segment in path.Split('/',StringSplitOptions.RemoveEmptyEntries))
        {
            int split=segment.LastIndexOf('#');
            if(split<0){node=segment=="ERRFO fitted belt owner"?GroundArmorGeometry.Marker(node,segment):node.Find(segment);if(node==null)return null;continue;}
            if(!int.TryParse(segment.AsSpan(split+1),out int ordinal))return null;
            string name=segment[..split];Transform? selected=null;
            for(int i=0;i<node.childCount;i++)
            {var child=node.GetChild(i);if(child.name==name&&ordinal--==0){selected=child;break;}}
            if(selected==null)return null;node=selected;
        }
        return node;
    }
    internal static void Apply(Vehicle vehicle)
    {
        if(vehicle.TryCast<VehicleWithWheels>()==null)return;
        string id=VehicleRoofDetails.Id(vehicle.transform);
        var layout=Find(id);if(layout==null)return;
        layout=SelectVisualLayout(layout,vehicle);
        var marker=vehicle.transform.Find(Marker);
        bool addedBelts=layout.parts.Any(halfTrackBelts.Contains);
        // Motion-frame cleanup can remove detached added owners while the
        // vehicle's native marker survives pooling. Rebuild that pair instead
        // of accepting an empty "already applied" marker.
        if(marker!=null&&addedBelts&&layout.parts.Any(p=>Resolve(vehicle.transform,p.path)?.GetComponent<VehicleDamageableTrackPart>()==null))
        {marker.name=Marker+" retired";UnityEngine.Object.Destroy(marker.gameObject);marker=null;}
        if(marker!=null)
        {
            bool rebuildMerged=false;
            var pooledProxies=new List<(Collider Phys,Collider Logical,int OrigLayer,bool VirtualTrigger)>();
            var pooledEnds=new List<(VehicleDamageableTrackPart Part,List<Collider> Ends,List<Collider>? Aliases)>();
            var existing=layout.parts.Select(p=>Resolve(vehicle.transform,p.path)?.GetComponent<VehicleDamageableTrackPart>())
                .Where(p=>p!=null).Select(p=>p!.Pointer).Distinct().ToArray();
            foreach(var p in layout.parts)
            {
                var part=Resolve(vehicle.transform,p.path)?.GetComponent<VehicleDamageableTrackPart>();
                if(part==null)continue;
                if(p.endWheels.Length!=p.shapes.Length)throw new InvalidDataException("Track end-wheel tags changed");
                var names=p.shapes.Where((_,i)=>p.endWheels[i]).Select(k=>"ERRFO track query "+k).ToHashSet();
                var carrier=!halfTrackBelts.Contains(p)?part.transform.Find(CarrierName):null;
                if(carrier!=null)
                {
                    int qLayer=TrackQueryProxy.EnsureQueryLayer();
                    if(!ArmorBatchNative.Ensure()||qLayer<0){rebuildMerged=true;break;}
                    carrier.gameObject.layer=qLayer;
                    MeshCollider? mainPhys=null;var endPhys=new List<Collider>();
                    foreach(var mc in carrier.GetComponents<MeshCollider>())
                    {
                        if(mc==null||!mc.enabled)continue;
                        if(!mc.convex&&mc.sharedMesh!=null&&mainPhys==null)mainPhys=mc;
                        else if(mc.convex&&mc.sharedMesh!=null&&names.Contains(mc.sharedMesh.name))endPhys.Add(mc);
                    }
                    var logicals=new List<MeshCollider>();
                    foreach(var mc in part.GetComponents<MeshCollider>())
                        if(mc!=null&&mc.enabled&&mc.sharedMesh==null&&ArmorCollision.IsQueryOnly(mc))logicals.Add(mc);
                    if(mainPhys==null||logicals.Count!=1+endPhys.Count){rebuildMerged=true;break;}
                    int origLayer=part.gameObject.layer;
                    pooledProxies.Add((mainPhys,logicals[0],origLayer,true));
                    var aliases=new List<Collider>(endPhys.Count);
                    for(int k=0;k<endPhys.Count;k++){pooledProxies.Add((endPhys[k],logicals[k+1],origLayer,true));aliases.Add(logicals[k+1]);}
                    pooledEnds.Add((part,endPhys,aliases));
                }
                else if(!halfTrackBelts.Contains(p)&&part.GetComponents<MeshCollider>().Any(mc=>mc!=null&&mc.sharedMesh==null&&ArmorCollision.IsQueryOnly(mc)))
                {
                    rebuildMerged=true;break;
                }
                else
                {
                    pooledEnds.Add((part,part.GetComponents<Collider>().Where(c=>c.enabled
                        &&c.TryCast<MeshCollider>()?.sharedMesh is {} mesh&&names.Contains(mesh.name)).ToList(),null));
                }
            }
            if(!rebuildMerged)
            {
                vehicles[vehicle.Pointer]=existing;foreach(var owner in existing)fitted.Add(owner);
                foreach(var pr in pooledProxies)TrackQueryProxy.Register(vehicle.Pointer,pr.Phys,pr.Logical,pr.OrigLayer,pr.VirtualTrigger);
                foreach(var row in pooledEnds)GroundTrackImpact.Register(row.Part,row.Ends,row.Aliases);
                if(addedBelts)
                    BindAddedMotion(vehicle,layout.parts.Select(p=>Resolve(vehicle.transform,p.path)?.GetComponent<VehicleDamageableTrackPart>()
                        ??throw new InvalidDataException("Pooled added belt owner missing: "+p.path)).ToArray());
                return;
            }
            foreach(var p in layout.parts)
            {
                var part=Resolve(vehicle.transform,p.path)?.GetComponent<VehicleDamageableTrackPart>();
                if(part==null)continue;
                if(part.transform.Find(CarrierName) is {} c){c.gameObject.SetActive(false);UnityEngine.Object.Destroy(c.gameObject);}
                foreach(var mc in part.GetComponents<MeshCollider>())
                    if(mc!=null&&mc.sharedMesh==null&&ArmorCollision.IsQueryOnly(mc)){mc.enabled=false;UnityEngine.Object.Destroy(mc);}
            }
            marker.name=Marker+" retired";UnityEngine.Object.Destroy(marker.gameObject);
        }
        if(!GroundLayeredArmor.Available)throw new MissingMethodException("Ground layered armor/track surface hooks");
        var prepared=new List<(Part Spec,Transform Owner,SkinnedMeshRenderer Renderer,VehicleDamageableTrackPart? Part)>();
        var createdOwners=new List<GameObject>();
        // Verify every part before retiring any stock query, including inactive
        // alternate models and the historically duplicated KV-2 tracks.
        var preparedOwners=new HashSet<IntPtr>();
        foreach(var p in layout.parts)
        {
            bool newBelt=halfTrackBelts.Contains(p);
            if((p.shapes.Length<3&&!newBelt)||p.shapes.Length>(layout.root.StartsWith("Churchill ",StringComparison.Ordinal)?114:96)||p.side is not (-1 or 1)||p.endWheels.Length!=p.shapes.Length)
                throw new InvalidDataException("Track per-part shape/layer budget");
            var owner=Resolve(vehicle.transform,newBelt?p.rendererPath:p.path)??throw new InvalidDataException("Track owner missing: "+p.path);
            if(!preparedOwners.Add(owner.Pointer))continue;
            var renderer=Resolve(vehicle.transform,p.rendererPath)?.GetComponent<SkinnedMeshRenderer>();
            if(renderer?.sharedMesh is not {} visual||visual==null||visual.name!=p.mesh||visual.vertexCount!=p.vertices)
                throw new InvalidDataException("Track visual changed: "+p.rendererPath);
            var part=Resolve(vehicle.transform,p.path)?.GetComponent<VehicleDamageableTrackPart>();
            if(part==null&&!newBelt){if(p.added)continue;throw new InvalidDataException("Native track owner changed: "+p.path);}
            if(part!=null&&part.rootVeh?.Pointer!=vehicle.Pointer)throw new InvalidDataException("Native track vehicle association changed: "+p.path);
            if(part!=null&&part.trackMesh!=null&&part.trackMesh.Pointer!=renderer.Pointer)
                throw new InvalidDataException("Track renderer association changed: "+p.path);
            foreach(var guard in p.guards)
            {
                var model=Resolve(vehicle.transform,guard.path)?.GetComponent<MeshFilter>()?.sharedMesh;
                if(model==null||model.name!=guard.mesh||model.vertexCount!=guard.vertices)
                    throw new InvalidDataException("Suspension visual changed: "+guard.path);
            }
            foreach(var key in p.shapes)ShapeMesh(key);
            prepared.Add((p,owner,renderer!,part));
        }
        if(prepared.Count==0)return;
        var made=new List<Collider>();
        var ends=new List<(VehicleDamageableTrackPart Part,List<Collider> EndColliders,List<Collider>? EndAliases)>();
        var retired=new List<(Collider Collider,bool Enabled)>();var contacts=new List<GameObject>();
        var createdCarriers=new List<GameObject>();
        var pendingProxies=new List<(Collider Phys,Collider Logical,int OrigLayer,bool VirtualTrigger)>();
        int mergedParts=0;
        try
        {
            foreach(var row in prepared)
            {
                var part=row.Part;
                var owner=row.Owner;
                if(part==null)
                {
                    var go=GroundGearProxies.Child(GroundArmorQueryBatch.Parent(vehicle,owner),"ERRFO fitted belt owner",vehicle.gameObject.layer);
                    createdOwners.Add(go);owner=go.transform;
                    part=go.AddComponent<VehicleDamageableTrackPart>();
                    GroundGearProxies.Fields(part,vehicle,10);part.trackMesh=row.Renderer;
                }
                var endColliders=new List<Collider>();
                List<Collider>? endAliases=null;
                foreach(var c in owner.GetComponents<Collider>())
                {
                    if(c.TryCast<WheelCollider>()!=null)continue;
                    retired.Add((c,c.enabled));
                    if(c.enabled&&!c.isTrigger&&!ArmorCollision.IsQueryOnly(c))contacts.Add(ArmorCollision.CopyContact(c));
                }
                bool isHalfBelt=halfTrackBelts.Contains(row.Spec);
                Mesh? merged=null;
                int proxyLayer=-1;
                if(!isHalfBelt&&owner.Pointer!=vehicle.transform.Pointer&&ArmorBatchNative.Ensure()&&(proxyLayer=TrackQueryProxy.EnsureQueryLayer())>=0)
                    merged=MergedMesh(id+"/"+row.Spec.path,row.Spec);
                if(merged!=null)
                {
                    // Place one merged non-convex MeshCollider plus convex end-wheel
                    // triggers on a private kinematic child carrier on a dedicated
                    // unused Unity layer (ignored by all 32 layers in the collision
                    // matrix) so WheelCollider's internal C++ suspensionRaycasts
                    // cannot hit them. Proxy hits back to meshless logical colliders.
                    int origLayer=owner.gameObject.layer;
                    var carrier=M4SplitHatch.Child(CarrierName,owner);
                    carrier.SetActive(false);carrier.layer=proxyLayer;
                    createdCarriers.Add(carrier);
                    var body=carrier.AddComponent<Rigidbody>();
                    body.isKinematic=true;body.useGravity=false;
                    body.interpolation=RigidbodyInterpolation.None;
                    body.detectCollisions=true;
                    endAliases=new List<Collider>();
                    bool prevMut=ArmorBatchNative.Mutating;ArmorBatchNative.Mutating=true;
                    try
                    {
                        var mainPhys=RoofMeshCache.AddCollision(carrier,merged);
                        mainPhys.isTrigger=false;made.Add(mainPhys);
                        var mainLogical=AddLogicalMeshless(owner.gameObject);made.Add(mainLogical);
                        pendingProxies.Add((mainPhys,mainLogical,origLayer,true));
                        for(int index=0;index<row.Spec.shapes.Length;index++)
                        {
                            if(!row.Spec.endWheels[index])continue;
                            var endPhys=RoofMeshCache.AddCollision(carrier,ShapeMesh(row.Spec.shapes[index]));
                            endPhys.isTrigger=true;made.Add(endPhys);
                            var endLogical=AddLogicalMeshless(owner.gameObject);made.Add(endLogical);
                            pendingProxies.Add((endPhys,endLogical,origLayer,true));
                            endColliders.Add(endPhys);endAliases.Add(endLogical);
                        }
                    }
                    finally{ArmorBatchNative.Mutating=prevMut;}
                    carrier.SetActive(true);
                    mergedParts++;
                }
                else
                {
                    for(int index=0;index<row.Spec.shapes.Length;index++)
                    {
                        string key=row.Spec.shapes[index];
                        var c=RoofMeshCache.AddCollision(owner.gameObject,ShapeMesh(key));
                        c.isTrigger=!isHalfBelt;made.Add(c);
                        if(isHalfBelt)GroundArmorQueryBatch.RegisterCollider(vehicle,c,row.Spec.rendererPath);
                        if(row.Spec.endWheels[index])endColliders.Add(c);
                    }
                }
                ends.Add((part!,endColliders,endAliases));
                part!.armorThickness=10;part.considerAngledArmor=false;
            }
            foreach(var go in createdOwners)
            {
                var part=go.GetComponent<VehicleDamageableTrackPart>();go.SetActive(true);
                if(!GroundGearProxies.Registered(vehicle,part))part.Initialize();
                if(!GroundGearProxies.Registered(vehicle,part))vehicle.RegisterDamageablePart(part);
            }
            foreach(var c in retired)c.Collider.enabled=false;
            var owners=ends.Select(p=>p.Part.Pointer).ToArray();
            vehicles[vehicle.Pointer]=owners;
            foreach(var owner in owners)fitted.Add(owner);
            if(mergedParts>0&&TrackQueryProxy.QueryLayer>=0)
            {
                int bit=1<<TrackQueryProxy.QueryLayer;
                var wheels=vehicle.GetComponentsInChildren<WheelCollider>(true);
                int wLayer=-1,wBefore=0,wAfter=0,wCount=0;
                if(wheels!=null)
                {
                    foreach(var w in wheels)
                    {
                        if(w==null)continue;
                        wCount++;
                        int before=w.excludeLayers.value;
                        int after=before|bit;
                        if(wLayer<0){wLayer=w.gameObject.layer;wBefore=before;wAfter=after;}
                        if(after!=before)w.excludeLayers=(LayerMask)after;
                    }
                }
                if(id.Contains("Sherman",StringComparison.OrdinalIgnoreCase)&&prepared.Count>0)
                    TrackQueryProxy.LogOnceDiag(id,prepared[0].Owner.gameObject.layer,wLayer,wCount,wBefore,wAfter);
            }
            foreach(var pr in pendingProxies)TrackQueryProxy.Register(vehicle.Pointer,pr.Phys,pr.Logical,pr.OrigLayer,pr.VirtualTrigger);
            foreach(var row in ends)GroundTrackImpact.Register(row.Part,row.EndColliders,row.EndAliases);
            if(prepared.Any(row=>halfTrackBelts.Contains(row.Spec)))BindAddedMotion(vehicle,ends.Select(row=>row.Part).ToArray());
            if(createdOwners.Count>0)GroundArmorQueryBatch.Finish(vehicle);
            M4SplitHatch.Child(Marker,vehicle.transform);
            Compatibility.Report("GroundTrackGeometry",id,"APPLIED",
                $"parts={prepared.Count};mergedParts={mergedParts};proxyLayer={TrackQueryProxy.QueryLayer};queryShapes={made.Count};addedTrackParts={createdOwners.Count};pure AP debit=5mm;end-wheel damage=x2;one armor/health owner per side;queries only");
        }
        catch
        {
            Forget(vehicle);
            foreach(var c in retired)if(c.Collider!=null)c.Collider.enabled=c.Enabled;
            foreach(var c in made)if(c!=null){GroundArmorQueryBatch.RemoveCollider(vehicle,c);c.enabled=false;UnityEngine.Object.Destroy(c);}
            foreach(var c in contacts)if(c!=null)UnityEngine.Object.Destroy(c);
            foreach(var go in createdCarriers)if(go!=null){go.SetActive(false);UnityEngine.Object.Destroy(go);}
            foreach(var go in createdOwners)if(go!=null)
            {
                go.SetActive(false);foreach(var p in go.GetComponents<VehicleDamagablePart>())vehicle.damageableParts?.Remove(p);
                UnityEngine.Object.Destroy(go);
            }
            throw;
        }
    }
    private static MeshCollider AddLogicalMeshless(GameObject target)
    {
        var mc=target.AddComponent<MeshCollider>();
        mc.enabled=false;mc.convex=true;mc.sharedMesh=null;mc.isTrigger=true;
        ArmorCollision.QueryOnly(mc);
        mc.enabled=true;
        return mc;
    }
    private static Mesh? MergedMesh(string cacheKey,Part spec)
    {
        if(mergedMeshes.TryGetValue(cacheKey,out var cached)&&cached!=null)return cached;
        if(data==null)return null;
        int vTotal=0,iTotal=0;
        for(int i=0;i<spec.shapes.Length;i++)
        {
            if(spec.endWheels[i])continue;
            if(!data.meshes.TryGetValue(spec.shapes[i],out var s))return null;
            vTotal+=s.v.Length;iTotal+=s.t.Length*3;
        }
        if(vTotal<3||iTotal<3)return null;
        var verts=new Vector3[vTotal];var tris=new int[iTotal];
        int vAt=0,iAt=0;
        for(int i=0;i<spec.shapes.Length;i++)
        {
            if(spec.endWheels[i])continue;
            var s=data.meshes[spec.shapes[i]];
            int baseV=vAt;
            for(int k=0;k<s.v.Length;k++){var p=s.v[k];verts[vAt++]=new Vector3(p[0],p[1],p[2]);}
            for(int k=0;k<s.t.Length;k++){var f=s.t[k];tris[iAt++]=baseV+f[0];tris[iAt++]=baseV+f[1];tris[iAt++]=baseV+f[2];}
        }
        var mesh=new Mesh{name="ERRFO merged track "+cacheKey};
        if(vTotal>65000)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices=verts;mesh.triangles=tris;
        mesh.RecalculateBounds();
        RoofMeshCache.TriangleMesh(mesh);
        RoofMeshCache.Keep(mesh);
        mergedMeshes[cacheKey]=mesh;
        return mesh;
    }
    private static Layout SelectVisualLayout(Layout layout,Vehicle vehicle)
    {
        if(layout.alternate is not {} alternate)return layout;
        bool matches=true;
        foreach(var p in alternate.parts)
        {
            var mesh=Resolve(vehicle.transform,p.rendererPath)?.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
            if(mesh==null||mesh.name!=p.mesh||mesh.vertexCount!=p.vertices){matches=false;break;}
        }
        // Only a complete known alternate is selected. All original part,
        // suspension, ownership and geometry checks still run before changes.
        return matches?alternate:layout;
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class GroundTrackGeometrySpawn
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    {try{GroundTrackGeometry.Apply(__instance);}catch(Exception e){Compatibility.Error("GroundTrackGeometry",__instance.gameObject.name,e);}}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundTrackGeometryDestroy
{private static void Prefix(Vehicle __instance)=>GroundTrackGeometry.Forget(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class GroundTrackGeometryReuse
{private static void Prefix(Vehicle __instance)=>GroundTrackGeometry.Forget(__instance);}
