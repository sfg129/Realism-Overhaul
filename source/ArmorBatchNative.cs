using System.Runtime.InteropServices;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N=System.Numerics;
namespace ERRFO;

// Resolve engine icalls by name, not GameAssembly offsets. These boundaries
// also catch IL2CPP-inlined public Physics wrappers. All structs are UNBOXED
// native storage; never treat ref Ray/ref Hit as Il2CppObject pointers.
internal static partial class ArmorBatchNative
{
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    internal struct Vec
    {
        internal float X,Y,Z;internal Vec(N.Vector3 n){X=n.X;Y=n.Y;Z=n.Z;}
        internal readonly N.Vector3 Numerics=>new(X,Y,Z);
    }
    [StructLayout(LayoutKind.Sequential,Pack=4)]internal struct Ray{internal Vec Origin,Direction;}
    [StructLayout(LayoutKind.Sequential,Pack=4)]internal struct Box{internal Vec Center,Extents;}
    [StructLayout(LayoutKind.Sequential,Pack=4)]internal struct Quat{internal float X,Y,Z,W;}
    [StructLayout(LayoutKind.Sequential,Pack=4)]internal struct Hit
    {internal Vec Point,Normal;internal uint Face;internal float Distance,U,V;internal int Collider;}
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate byte Single(ref int scene,ref Ray ray,float max,out Hit hit,int mask,int trigger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int Multiple(ref int scene,ref Ray ray,IntPtr result,float max,int mask,int trigger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr All(ref int scene,ref Ray ray,float max,int mask,int trigger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int SphereMany(ref int scene,ref Vec center,float radius,IntPtr result,int mask,int trigger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr SphereAll(ref int scene,ref Vec center,float radius,int mask,int trigger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void Direct(IntPtr self,ref Ray ray,float max,out byte result,out Hit hit);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr ObjectGet(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void SetEnabled(IntPtr self,byte value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void SetMesh(IntPtr self,IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void SetLayer(IntPtr self,int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void SetMask(IntPtr self,ref LayerMask value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void BoundsGet(IntPtr self,out Box value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void Closest(IntPtr self,ref Vec point,out Vec value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void BoundsClosest(IntPtr self,ref Vec point,out Vec value,out float distance);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void RayJobs(IntPtr parameters,IntPtr commands,int commandCount,IntPtr results,int resultCount,int minimum,int maxHits,IntPtr outputJob);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate byte Penetration(IntPtr a,ref Vec positionA,ref Quat rotationA,IntPtr b,ref Vec positionB,ref Quat rotationB,out Vec direction,out float distance);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void PoseClosest(IntPtr collider,ref Vec position,ref Quat rotation,ref Vec point,out Vec result);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr Clone(IntPtr original);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr CloneParent(IntPtr original,IntPtr parent,byte worldSpace);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr ClonePose(IntPtr original,ref Vec position,ref Quat rotation);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr CloneParentPose(IntPtr original,IntPtr parent,ref Vec position,ref Quat rotation);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr CloneScene(IntPtr original,ref int scene);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void SetParentNative(IntPtr self,IntPtr parent,byte worldPositionStays);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void DetachNative(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void MoveSceneNative(IntPtr go,ref int scene);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void MoveScenesNative(IntPtr ids,int count,ref int scene);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void SetActiveBatchNative(IntPtr ids,int count,byte state);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void DestroyNative(IntPtr obj,float t);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void DestroyImmediateNative(IntPtr obj,byte allowDestroyingAssets);
    private static SetParentNative? setParent;
    private static DetachNative? detachChildren,dontDestroyOnLoad;
    private static MoveSceneNative? moveScene;
    private static MoveScenesNative? moveScenes;
    private static SetEnabled? setActiveRecursively;
    private static SetActiveBatchNative? setActiveBatch;
    private static DestroyNative? destroyObj;
    private static DestroyImmediateNative? destroyImmediateObj;
    internal static bool TopologyHooksReady {get;private set;}
    private static RayJobs rayJobs=null!;
    private static Penetration penetration=null!;private static PoseClosest poseClosest=null!;
    private static Clone clone=null!;private static CloneParent cloneParent=null!;private static ClonePose clonePose=null!;
    private static CloneParentPose cloneParentPose=null!;private static CloneScene cloneScene=null!;
    private static readonly List<INativeDetour> detours=new();
    private static readonly List<Delegate> roots=new();
    private static Single single=null!;private static Multiple multiple=null!;private static All all=null!;
    private static SphereMany sphereMany=null!;private static SphereAll sphereAll=null!;private static Direct direct=null!;
    private static ObjectGet meshGet=null!,bodyGet=null!;private static SetEnabled setEnabled=null!,setActive=null!;private static SetMesh setMesh=null!;
    private static SetLayer setLayer=null!;
    private static SetEnabled setTrigger=null!,setConvex=null!;
    private static SetLayer setCooking=null!,setPriority=null!;
    private static SetMask setInclude=null!,setExclude=null!;
    private static BoundsGet bounds=null!;private static Closest closest=null!;private static BoundsClosest boundsClosest=null!;
    internal static bool Ready{get;private set;}internal static string Failure{get;private set;}="";
    private static bool jobWatching;
    [ThreadStatic]internal static bool Mutating;
    private static bool attempted;
    internal static void WatchJobs()
    {
        if(jobWatching)return;
        if(!OperatingSystem.IsWindows()||IntPtr.Size!=8||!Application.unityVersion.StartsWith("2022.3.",StringComparison.Ordinal))throw new NotSupportedException("Armor job watcher ABI requires Unity 2022.3 Windows x64");
        ArmorBatchJobs.Initialize();
        rayJobs=Install<RayJobs>("UnityEngine.RaycastCommand::ScheduleRaycastBatch_Injected",ScheduleJobs);jobWatching=true;
    }
    private sealed class Work
    {
        internal readonly List<Hit> Hits=new(256);
        internal readonly List<IntPtr> Objects=new(128);
    }
    private readonly struct NativeRoot:IDisposable
    {
        private readonly IntPtr handle;
        internal NativeRoot(IntPtr value){handle=value==IntPtr.Zero?IntPtr.Zero:IL2CPP.il2cpp_gchandle_new(value,false);}
        public void Dispose(){if(handle!=IntPtr.Zero)IL2CPP.il2cpp_gchandle_free(handle);}
    }
    [ThreadStatic]private static List<Work>? work;
    [ThreadStatic]private static int depth;
    // Keep a bounded native root across the managed-to-native return boundary.
    // The caller has acquired its returned array before a later return replaces
    // this root. A raw IntPtr is not, by itself, an IL2CPP GC root.
    [ThreadStatic]private static IntPtr returnedRayRoot,returnedSphereRoot;
    private static IntPtr KeepReturned(IntPtr value,bool sphere)
    {
        IntPtr next=value==IntPtr.Zero?IntPtr.Zero:IL2CPP.il2cpp_gchandle_new(value,false);
        var previous=sphere?returnedSphereRoot:returnedRayRoot;
        if(sphere)returnedSphereRoot=next;else returnedRayRoot=next;
        if(previous!=IntPtr.Zero)IL2CPP.il2cpp_gchandle_free(previous);
        return value;
    }
    private static Work Begin()
    {
        work??=new();if(work.Count==depth)work.Add(new());var w=work[depth++];w.Hits.Clear();w.Objects.Clear();return w;
    }
    private static void End(){var w=work![--depth];w.Hits.Clear();w.Objects.Clear();}
    internal static bool MatchesLayer(int mask,int layers)=>(mask&layers)!=0;
    private static bool MayUse(int mask)=>Ready&&!Mutating&&((ArmorMotionBatch.Count!=0&&MatchesLayer(mask,ArmorMotionBatch.ActiveLayerMask))||(TrackQueryProxy.Active&&MatchesLayer(mask,TrackQueryProxy.QueryLayerBit)));
    private static bool Used=>Ready&&!Mutating&&ArmorMotionBatch.Count!=0;
    private static T Install<T>(string name,T callback)where T:Delegate
    {
        ValidateSignature<T>(name);
        var address=IL2CPP.il2cpp_resolve_icall(name);
        if(address==IntPtr.Zero)throw new MissingMethodException("Engine query icall missing: "+name);
        roots.Add(callback);var detour=INativeDetour.CreateAndApply(address,callback,out T original);detours.Add(detour);return original;
    }
    private static void ValidateSignature<T>(string name)where T:Delegate
    {
        int split=name.IndexOf("::",StringComparison.Ordinal);string typeName=name[..split],methodName=name[(split+2)..];
        var type=typeof(Physics).Assembly.GetType(typeName)??typeof(GameObject).Assembly.GetType(typeName)??throw new TypeLoadException(typeName);
        // Generated managed forwarding wrappers can match the ABI without a
        // matching native entry. A delegate or native MethodInfo field proves
        // this name is native-backed; resolve_icall still verifies availability.
        const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.DeclaredOnly;
        var field=type.GetField(methodName+"DelegateField",fields);
        bool backed=field!=null&&typeof(Delegate).IsAssignableFrom(field.FieldType)
            ||type.GetFields(fields).Any(f=>f.FieldType==typeof(IntPtr)&&f.Name.StartsWith("NativeMethodInfoPtr_"+methodName+"_",StringComparison.Ordinal));
        if(!backed)throw new MissingMethodException("Engine wrapper has no native backing: "+name);
        var methods=type.GetMethods(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.DeclaredOnly).Where(m=>m.Name==methodName).ToArray();
        var callback=typeof(T).GetMethod("Invoke")!;var args=callback.GetParameters();
        if(methods.Length!=1)throw new MissingMethodException("Ambiguous engine query signature: "+name);
        var method=methods[0];var native=method.GetParameters();int self=method.IsStatic?0:1;
        if(args.Length!=native.Length+self||!Matches(callback.ReturnType,method.ReturnType))throw new NotSupportedException("Engine query ABI changed: "+name);
        if(self!=0&&args[0].ParameterType!=typeof(IntPtr))throw new NotSupportedException("Engine query receiver changed");
        for(int i=0;i<native.Length;i++)if(!Matches(args[i+self].ParameterType,native[i].ParameterType))throw new NotSupportedException("Engine query argument changed: "+name+"/"+i);
    }
    private static bool Matches(Type actual,Type expected)
    {
        if(actual==expected)return true;
        if(actual==typeof(IntPtr))return expected.IsByRef||expected.IsPointer||typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).IsAssignableFrom(expected);
        if(actual.IsByRef)return expected.IsByRef&&Matches(actual.GetElementType()!,expected.GetElementType()!);
        if(actual==typeof(byte)&&expected==typeof(bool))return true;
        if(actual==typeof(int)&&expected.IsEnum)return Enum.GetUnderlyingType(expected)==typeof(int);
        if(actual==typeof(int)&&(expected==typeof(PhysicsScene)||expected==typeof(UnityEngine.SceneManagement.Scene)))return true;
        return actual==typeof(Vec)&&expected==typeof(Vector3)||actual==typeof(Ray)&&expected==typeof(UnityEngine.Ray)||actual==typeof(Hit)&&expected==typeof(RaycastHit)||actual==typeof(Box)&&expected==typeof(Bounds)||actual==typeof(Quat)&&expected==typeof(Quaternion);
    }
    internal static unsafe bool Ensure()
    {
        if(attempted)return Ready;attempted=true;
        try
        {
            if(!OperatingSystem.IsWindows()||IntPtr.Size!=8||!Application.unityVersion.StartsWith("2022.3.",StringComparison.Ordinal))throw new NotSupportedException("Armor batch ABI requires Unity 2022.3 Windows x64");
            if(Marshal.SizeOf<Hit>()!=44||Marshal.SizeOf<Ray>()!=24||Marshal.SizeOf<Box>()!=24||Marshal.SizeOf<PhysicsScene>()!=4||Marshal.SizeOf<LayerMask>()!=4
                ||Marshal.SizeOf<RaycastHit>()!=44||Marshal.SizeOf<UnityEngine.Ray>()!=24||Marshal.SizeOf<Bounds>()!=24
                ||Marshal.SizeOf<Vector3>()!=12||Marshal.SizeOf<Quaternion>()!=16||Marshal.SizeOf<UnityEngine.SceneManagement.Scene>()!=4)throw new NotSupportedException("Engine query struct layout changed");
            uint alignment=0;
            if(IL2CPP.il2cpp_class_value_size(Il2CppClassPointerStore<RaycastHit>.NativeClassPtr,ref alignment)!=44)throw new NotSupportedException("Native hit size changed");
            uint bias=uint.MaxValue;
            foreach(var p in new[]{("m_Point",0u),("m_Normal",12u),("m_FaceID",24u),("m_Distance",28u),("m_UV",32u),("m_Collider",40u)})
            {
                var field=IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<RaycastHit>.NativeClassPtr,p.Item1);
                if(field==IntPtr.Zero)throw new NotSupportedException("Native hit field missing: "+p.Item1);
                uint offset=IL2CPP.il2cpp_field_get_offset(field);
                // Metadata APIs can report boxed or unboxed field offsets;
                // accept either consistent bias, never mixed/shifted fields.
                if(bias==uint.MaxValue){if(offset!=0&&offset!=16)throw new NotSupportedException("Native hit header changed");bias=offset;}
                if(offset!=p.Item2+bias)throw new NotSupportedException("Native hit field layout changed: "+p.Item1);
            }
            var probe=new Il2CppStructArray<RaycastHit>(1);probe[0]=new RaycastHit{m_Distance=123.125f,m_Collider=-713};
            if(Length(probe.Pointer)!=1||Hits(probe.Pointer)[0].Distance!=123.125f||Hits(probe.Pointer)[0].Collider!=-713)throw new NotSupportedException("Native array header changed");
            GC.KeepAlive(probe);
            // Read two distinct live references before using a raw slot for a barrier write.
            var fixture=new GameObject("ERRFO array contract");
            try
            {
                fixture.SetActive(false);
                Collider first=fixture.AddComponent<BoxCollider>(),second=fixture.AddComponent<SphereCollider>();
                var probeRefs=new Il2CppReferenceArray<Collider>(new[]{first,second});
                var p=probeRefs.Pointer;
                if(first.Pointer==IntPtr.Zero||second.Pointer==IntPtr.Zero||first.Pointer==second.Pointer||
                    Length(p)!=2||Objects(p)[0]!=first.Pointer||Objects(p)[1]!=second.Pointer)
                    throw new NotSupportedException("Native collider reference slots changed");
                Store(p,1,first.Pointer);
                if(probeRefs[1]?.Pointer!=first.Pointer||probeRefs[0]?.Pointer!=first.Pointer)
                    throw new NotSupportedException("Native collider write barrier contract changed");
                Store(p,0,IntPtr.Zero);
                if(probeRefs[0] is not null||probeRefs[1]?.Pointer!=first.Pointer)
                    throw new NotSupportedException("Native collider slot clearing failed");
                GC.KeepAlive(probeRefs);
            }
            finally{UnityEngine.Object.Destroy(fixture);}
            // Install the complete routing set BEFORE any old shape is disabled.
            single=Install<Single>("UnityEngine.PhysicsScene::Internal_Raycast_Injected",SingleRay);
            multiple=Install<Multiple>("UnityEngine.PhysicsScene::Internal_RaycastNonAlloc_Injected",ManyRays);
            all=Install<All>("UnityEngine.Physics::Internal_RaycastAll_Injected",AllRays);
            sphereMany=Install<SphereMany>("UnityEngine.PhysicsScene::OverlapSphereNonAlloc_Internal_Injected",ManySpheres);
            sphereAll=Install<SphereAll>("UnityEngine.Physics::OverlapSphere_Internal_Injected",AllSpheres);
            direct=Install<Direct>("UnityEngine.Collider::Raycast_Injected",DirectRay);
            meshGet=Install<ObjectGet>("UnityEngine.MeshCollider::get_sharedMesh",GetMesh);
            bodyGet=Install<ObjectGet>("UnityEngine.Collider::get_attachedRigidbody",GetBody);
            setEnabled=Install<SetEnabled>("UnityEngine.Collider::set_enabled",ChangeEnabled);
            setActive=Install<SetEnabled>("UnityEngine.GameObject::SetActive",ChangeActive);
            setLayer=Install<SetLayer>("UnityEngine.GameObject::set_layer",ChangeLayer);
            setTrigger=Install<SetEnabled>("UnityEngine.Collider::set_isTrigger",ChangeTrigger);
            setConvex=Install<SetEnabled>("UnityEngine.MeshCollider::set_convex",ChangeConvex);
            setCooking=Install<SetLayer>("UnityEngine.MeshCollider::set_cookingOptions",ChangeCooking);
            setInclude=Install<SetMask>("UnityEngine.Collider::set_includeLayers_Injected",ChangeInclude);
            setExclude=Install<SetMask>("UnityEngine.Collider::set_excludeLayers_Injected",ChangeExclude);
            setPriority=Install<SetLayer>("UnityEngine.Collider::set_layerOverridePriority",ChangePriority);
            setMesh=Install<SetMesh>("UnityEngine.MeshCollider::set_sharedMesh",ChangeMesh);
            bounds=Install<BoundsGet>("UnityEngine.Collider::get_bounds_Injected",GetBounds);
            closest=Install<Closest>("UnityEngine.Collider::ClosestPoint_Injected",ClosestPoint);
            boundsClosest=Install<BoundsClosest>("UnityEngine.Collider::Internal_ClosestPointOnBounds_Injected",ClosestBounds);
            penetration=Install<Penetration>("UnityEngine.Physics::Query_ComputePenetration_Injected",ComputePenetration);
            poseClosest=Install<PoseClosest>("UnityEngine.Physics::Query_ClosestPoint_Injected",ClosestAtPose);
            clone=Install<Clone>("UnityEngine.Object::Internal_CloneSingle",CloneObject);
            cloneParent=Install<CloneParent>("UnityEngine.Object::Internal_CloneSingleWithParent",CloneWithParent);
            clonePose=Install<ClonePose>("UnityEngine.Object::Internal_InstantiateSingle_Injected",CloneAtPose);
            cloneParentPose=Install<CloneParentPose>("UnityEngine.Object::Internal_InstantiateSingleWithParent_Injected",CloneWithParentAtPose);
            cloneScene=Install<CloneScene>("UnityEngine.Object::Internal_CloneSingleWithScene_Injected",CloneWithScene);
            WatchJobs();
            InstallFallbacks();Ready=true;Failure="";
            TryInstallTopologyHooks();
            Compatibility.Report("ArmorMotionBatch","native query routes","READY",$"icalls={detours.Count};topology={TopologyHooksReady};Unity={Application.unityVersion};unboxed hit=44;array header verified; unsupported swept queries restore original shapes");
        }
        catch(Exception error)
        {
            Failure=error.Message;TopologyHooksReady=false;for(int i=detours.Count-1;i>=0;i--)detours[i].Dispose();detours.Clear();roots.Clear();Ready=false;jobWatching=false;
            Compatibility.Error("ArmorMotionBatch","ABI gate; original shapes retained",error);
        }
        return Ready;
    }
    private static void Error(Exception error){try{ArmorMotionBatch.Failed(error);}catch(Exception cleanup){Compatibility.Error("ArmorMotionBatch","restore failure",cleanup);}}
    private static unsafe int Length(IntPtr array)=>array==IntPtr.Zero?0:checked((int)IL2CPP.il2cpp_array_length(array));
    private static unsafe Hit* Hits(IntPtr array)=>(Hit*)((byte*)array+32);
    private static unsafe IntPtr* Objects(IntPtr array)=>(IntPtr*)((byte*)array+32);
    private static unsafe void Store(IntPtr array,int index,IntPtr value)=>IL2CPP.il2cpp_gc_wbarrier_set_field(array,(IntPtr)(Objects(array)+index),value);
    private static byte SingleRay(ref int scene,ref Ray ray,float max,out Hit hit,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        byte found=single(ref scene,ref ray,max,out hit,mask,trigger);if(found==0||!MayUse(mask))return found;
        ArmorMotionBatch.Group group=null!;
        TrackQueryProxy.Entry trackProxy=default;
        bool isBatch=Used&&ArmorMotionBatch.Physical(hit.Collider,out group);
        bool isTrack=!isBatch&&TrackQueryProxy.Active&&TrackQueryProxy.TryMapId(hit.Collider,out trackProxy);
        if(!isBatch&&!isTrack)return found;
        if(isTrack&&!TrackQueryProxy.ShouldIgnore(trigger,trackProxy.VirtualTrigger)){hit.Collider=trackProxy.LogicalId;return found;}
        try
        {
            var curRay=ray;float curMax=max,skipped=0f;
            int remaining=ArmorMotionBatch.Count+16;
            while(true)
            {
                if(isTrack)
                {
                    if(!TrackQueryProxy.ShouldIgnore(trigger,trackProxy.VirtualTrigger))
                    {hit.Collider=trackProxy.LogicalId;hit.Distance+=skipped;return found;}
                    if(remaining--<=0){hit=default;return 0;}
                    var dir=curRay.Direction.Numerics;float len=dir.Length();
                    if(!float.IsFinite(len)||len<=1e-8f){hit=default;return 0;}
                    dir/=len;
                    float step=MathF.Max(hit.Distance,0f)+0.002f;
                    curMax-=step;if(curMax<=0.001f){hit=default;return 0;}
                    skipped+=step;curRay.Origin=new Vec(curRay.Origin.Numerics+dir*step);
                    found=single(ref scene,ref curRay,curMax,out hit,mask,trigger);
                }
                else
                {
                    if(remaining--<=0)throw new InvalidDataException("Single-ray restoration made no progress");
                    if(ArmorMotionBatch.Map(group,ref hit,curRay,curMax)){hit.Distance+=skipped;return found;}
                    found=single(ref scene,ref curRay,curMax,out hit,mask,trigger);
                }
                if(found==0||!MayUse(mask)){if(found!=0)hit.Distance+=skipped;return found;}
                isBatch=Used&&ArmorMotionBatch.Physical(hit.Collider,out group);
                isTrack=!isBatch&&TrackQueryProxy.Active&&TrackQueryProxy.TryMapId(hit.Collider,out trackProxy);
                if(!isBatch&&!isTrack){hit.Distance+=skipped;return found;}
            }
        }
        catch(Exception error){Error(error);return single(ref scene,ref ray,max,out hit,mask,trigger);}
    }
    private static unsafe void ExpandRays(IntPtr data,int count,Ray ray,float max,int trigger,List<Hit> output)
    {
        bool hasTrack=TrackQueryProxy.Active;
        for(int i=0;i<count;i++)
        {
            var hit=Hits(data)[i];
            if(Used&&ArmorMotionBatch.Physical(hit.Collider,out var group))ArmorMotionBatch.Rays(group,ray,max,output);
            else if(hasTrack&&TrackQueryProxy.TryMapId(hit.Collider,out var tp))
            {if(!TrackQueryProxy.ShouldIgnore(trigger,tp.VirtualTrigger)){hit.Collider=tp.LogicalId;output.Add(hit);}}
            else output.Add(hit);
        }
    }
    private static unsafe int ManyRays(ref int scene,ref Ray ray,IntPtr result,float max,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        int count=multiple(ref scene,ref ray,result,max,mask,trigger);if(count==0||!MayUse(mask))return count;
        int capacity=Length(result);bool batch=false;bool hasTrack=TrackQueryProxy.Active;
        for(int i=0;i<count;i++){int id=Hits(result)[i].Collider;if((Used&&ArmorMotionBatch.Physical(id,out _))||(hasTrack&&TrackQueryProxy.ContainsId(id))){batch=true;break;}}
        // Full arrays may have discarded the merged candidate. Requery once,
        // with the original allocating icall, instead of dropping world hits.
        if(!batch&&(count<capacity||!Used||!ArmorMotionBatch.MayRay(ray,max,mask)))return count;
var w=Begin();
        try
        {
            IntPtr data=count==capacity?all(ref scene,ref ray,max,mask,trigger):result;
            using var root=new NativeRoot(count==capacity?data:IntPtr.Zero);
            int n=count==capacity?Length(data):count;
            ExpandRays(data,n,ray,max,trigger,w.Hits);w.Hits.Sort(HitOrder.Instance);
            int final=Math.Min(capacity,w.Hits.Count);for(int i=0;i<final;i++)Hits(result)[i]=w.Hits[i];return final;
        }
        catch(Exception error){Error(error);return multiple(ref scene,ref ray,result,max,mask,trigger);}
        finally{End();}
    }
    private sealed class HitOrder:IComparer<Hit>
    {internal static readonly HitOrder Instance=new();public int Compare(Hit a,Hit b){int c=a.Distance.CompareTo(b.Distance);return c!=0?c:a.Collider.CompareTo(b.Collider);}}
    private static unsafe IntPtr AllRays(ref int scene,ref Ray ray,float max,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        IntPtr result=all(ref scene,ref ray,max,mask,trigger);if(!MayUse(mask))return result;
        using var root=new NativeRoot(result);
        int count=Length(result);bool batch=false;
        bool hasTrack=TrackQueryProxy.Active;
        for(int i=0;i<count;i++){int id=Hits(result)[i].Collider;if((Used&&ArmorMotionBatch.Physical(id,out _))||(hasTrack&&TrackQueryProxy.ContainsId(id))){batch=true;break;}}
        if(!batch)return result;var w=Begin();
        try
        {
            ExpandRays(result,count,ray,max,trigger,w.Hits);w.Hits.Sort(HitOrder.Instance);
            // Arrays returned to native code must have the EXACT logical length.
            if(w.Hits.Count==count){for(int i=0;i<count;i++)Hits(result)[i]=w.Hits[i];return KeepReturned(result,false);}
            var array=new Il2CppStructArray<RaycastHit>(w.Hits.Count);var p=array.Pointer;for(int i=0;i<w.Hits.Count;i++)Hits(p)[i]=w.Hits[i];KeepReturned(p,false);GC.KeepAlive(array);return p;
        }
        catch(Exception error){Error(error);return all(ref scene,ref ray,max,mask,trigger);}
        finally{End();}
    }
    private static unsafe void ExpandSpheres(IntPtr data,int count,Vec center,float radius,int trigger,List<IntPtr> output)
    {
        bool hasTrack=TrackQueryProxy.Active;
        for(int i=0;i<count;i++)
        {
            var p=Objects(data)[i];
            if(Used&&ArmorMotionBatch.Physical(p,out var group))ArmorMotionBatch.Sphere(group,center,radius,output);
            else if(hasTrack&&TrackQueryProxy.TryMapPtr(p,out var tp))
            {if(!TrackQueryProxy.ShouldIgnore(trigger,tp.VirtualTrigger))output.Add(tp.LogicalPtr);}
            else output.Add(p);
        }
    }
    private static unsafe int ManySpheres(ref int scene,ref Vec center,float radius,IntPtr result,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        int count=sphereMany(ref scene,ref center,radius,result,mask,trigger);if(count==0||!MayUse(mask))return count;
        int capacity=Length(result);bool batch=TrackQueryProxy.HasAnyPtr(Objects(result),count);
        if(!batch&&Used)for(int i=0;i<count;i++)if(ArmorMotionBatch.Physical(Objects(result)[i],out _)){batch=true;break;}
        if(!batch&&(count<capacity||!Used||!ArmorMotionBatch.MaySphere(center,radius,mask)))return count;var w=Begin();
        try
        {
            IntPtr data=count==capacity?sphereAll(ref scene,ref center,radius,mask,trigger):result;
            using var root=new NativeRoot(count==capacity?data:IntPtr.Zero);
            int n=count==capacity?Length(data):count;
            ExpandSpheres(data,n,center,radius,trigger,w.Objects);int final=Math.Min(capacity,w.Objects.Count);
            for(int i=0;i<final;i++)Store(result,i,w.Objects[i]);return final;
        }
        catch(Exception error){Error(error);return sphereMany(ref scene,ref center,radius,result,mask,trigger);}
        finally{End();}
    }
    private static unsafe IntPtr AllSpheres(ref int scene,ref Vec center,float radius,int mask,int trigger)
    {
        if(Ready&&!Mutating)mask=TrackQueryProxy.RewriteMask(mask,trigger);
        IntPtr result=sphereAll(ref scene,ref center,radius,mask,trigger);if(!MayUse(mask))return result;
        using var root=new NativeRoot(result);
        int count=Length(result);bool batch=TrackQueryProxy.HasAnyPtr(Objects(result),count);
        if(!batch&&Used)for(int i=0;i<count;i++)if(ArmorMotionBatch.Physical(Objects(result)[i],out _)){batch=true;break;}
        if(!batch)return result;var w=Begin();
        try
        {
            ExpandSpheres(result,count,center,radius,trigger,w.Objects);
            if(w.Objects.Count==count){for(int i=0;i<count;i++)Store(result,i,w.Objects[i]);return KeepReturned(result,true);}
            var array=new Il2CppReferenceArray<Collider>(w.Objects.Count);var p=array.Pointer;for(int i=0;i<w.Objects.Count;i++)Store(p,i,w.Objects[i]);KeepReturned(p,true);GC.KeepAlive(array);return p;
        }
        catch(Exception error){Error(error);return sphereAll(ref scene,ref center,radius,mask,trigger);}
        finally{End();}
    }
    private static void DirectRay(IntPtr self,ref Ray ray,float max,out byte result,out Hit hit)
    {
        if(TrackQueryProxy.TryGetPhysical(self,out var physPtr)){direct(physPtr,ref ray,max,out result,out hit);if(result!=0&&TrackQueryProxy.TryMapPtr(physPtr,out var tp))hit.Collider=tp.LogicalId;return;}
        if(!Used||!ArmorMotionBatch.Logical(self,out var group,out int member)){direct(self,ref ray,max,out result,out hit);return;}
        var w=Begin();
        try{ArmorMotionBatch.Rays(group,ray,max,w.Hits,member);result=(byte)(w.Hits.Count>0?1:0);hit=result!=0?w.Hits[0]:default;}
        catch(Exception error){Error(error);direct(self,ref ray,max,out result,out hit);}
        finally{End();}
    }
    private static IntPtr GetMesh(IntPtr self)
    {
        if(Used&&ArmorMotionBatch.Logical(self,out var g,out int i))
        {
            var mesh=g.Members[i].Mesh;
            if(mesh!=null)return mesh.Pointer;
        }
        return meshGet(self);
    }
    private static IntPtr GetBody(IntPtr self)
    {
        if(Used&&ArmorMotionBatch.Logical(self,out var g,out _))
        {
            var frame=g.Binding.Frame;
            if(frame.LogicalBody!=null){return frame.LogicalBody.Pointer;}
            if(frame.Body!=null){return frame.Body.Pointer;}
        }
        return bodyGet(self);
    }
    private static void ChangeEnabled(IntPtr self,byte value)
    {try{if(Used)ArmorMotionBatch.ChangingEnabled(self,value!=0);}catch(Exception error){Error(error);}setEnabled(self,value);}
    private static void ChangeActive(IntPtr self,byte value)
    {try{if(Used)ArmorMotionBatch.ChangingActivity(self,value!=0);}catch(Exception error){Error(error);}
        try{if(TopologyHooksReady)VehicleMotionFrames.NotifyObjectActivityChanged(self);}catch{}
        setActive(self,value);
        try{if(TopologyHooksReady)VehicleMotionFrames.NotifyObjectActivityChanged(self);}catch{}
        try{VehicleMotionFrames.ArmorSourceActivityChanged(self);}catch(Exception error){Compatibility.Error("ArmorActorIsolation","activity change callback",error);}}
    private static void ChangeMesh(IntPtr self,IntPtr value)
    {try{if(Used)ArmorMotionBatch.Changed(self,"logical mesh changed");}catch(Exception error){Error(error);}setMesh(self,value);}
    private static void ChangeLayer(IntPtr self,int value)
    {try{if(Used)ArmorMotionBatch.ChangingLayer(self,value);}catch(Exception error){Error(error);}setLayer(self,value);}
    private static void BeforeShapeChange(IntPtr self,string reason)
    {try{if(Used)ArmorMotionBatch.Changed(self,reason);}catch(Exception error){Error(error);}}
    private static void ChangeTrigger(IntPtr self,byte value){BeforeShapeChange(self,"logical trigger changed");setTrigger(self,value);}
    private static void ChangeConvex(IntPtr self,byte value){BeforeShapeChange(self,"logical convex cooking changed");setConvex(self,value);}
    private static void ChangeCooking(IntPtr self,int value){BeforeShapeChange(self,"logical cooking options changed");setCooking(self,value);}
    private static void ChangeInclude(IntPtr self,ref LayerMask value){BeforeShapeChange(self,"logical include layers changed");setInclude(self,ref value);}
    private static void ChangeExclude(IntPtr self,ref LayerMask value){BeforeShapeChange(self,"logical exclude layers changed");setExclude(self,ref value);}
    private static void ChangePriority(IntPtr self,int value){BeforeShapeChange(self,"logical filter priority changed");setPriority(self,value);}
    private static void GetBounds(IntPtr self,out Box value)
    {
        if(TrackQueryProxy.TryGetPhysical(self,out var physPtr)){bounds(physPtr,out value);return;}
        try{if(Used&&ArmorMotionBatch.Bounds(self,out value))return;}
        catch(Exception error){Error(error);}bounds(self,out value);
    }
    private static void ClosestPoint(IntPtr self,ref Vec point,out Vec value)
    {try{if(Used)ArmorMotionBatch.Changed(self,"exact closest-point query");}catch(Exception error){Error(error);}closest(self,ref point,out value);}
    private static void ClosestBounds(IntPtr self,ref Vec point,out Vec value,out float distance)
    {
        if(TrackQueryProxy.TryGetPhysical(self,out var physPtr)){boundsClosest(physPtr,ref point,out value,out distance);return;}
        try
        {
            if(Used&&ArmorMotionBatch.Bounds(self,out var box))
            {var p=N.Vector3.Clamp(point.Numerics,box.Center.Numerics-box.Extents.Numerics,box.Center.Numerics+box.Extents.Numerics);value=new(p);distance=N.Vector3.Distance(p,point.Numerics);return;}
        }
        catch(Exception error){Error(error);}boundsClosest(self,ref point,out value,out distance);
    }
    private static void ScheduleJobs(IntPtr parameters,IntPtr commands,int commandCount,IntPtr results,int resultCount,int minimum,int maxHits,IntPtr outputJob)
    {
        if(jobWatching&&!Mutating){try{ArmorMotionBatch.SuspendForJobs(ArmorBatchJobs.Observe(commands,commandCount));}catch(Exception error){Error(error);}}
        rayJobs(parameters,commands,commandCount,results,resultCount,minimum,maxHits,outputJob);
    }
    private static byte ComputePenetration(IntPtr a,ref Vec positionA,ref Quat rotationA,IntPtr b,ref Vec positionB,ref Quat rotationB,out Vec direction,out float distance)
    {
        try{if(Used){ArmorMotionBatch.Changed(a,"explicit penetration geometry query");ArmorMotionBatch.Changed(b,"explicit penetration geometry query");}}
        catch(Exception error){Error(error);}
        return penetration(a,ref positionA,ref rotationA,b,ref positionB,ref rotationB,out direction,out distance);
    }
    private static void ClosestAtPose(IntPtr collider,ref Vec position,ref Quat rotation,ref Vec point,out Vec result)
    {
        try{if(Used)ArmorMotionBatch.Changed(collider,"explicit closest-point pose query");}
        catch(Exception error){Error(error);}
        poseClosest(collider,ref position,ref rotation,ref point,out result);
    }
    private static void BeforeClone(IntPtr source)
    {try{VehicleMotionFrames.BeforeArmorClone(source);if(Used)ArmorMotionBatch.BeforeClone(source);}catch(Exception error){Error(error);}}
    private static IntPtr CloneObject(IntPtr original)
    {BeforeClone(original);return clone(original);}
    private static IntPtr CloneWithParent(IntPtr original,IntPtr parent,byte worldSpace)
    {BeforeClone(original);return cloneParent(original,parent,worldSpace);}
    private static IntPtr CloneAtPose(IntPtr original,ref Vec position,ref Quat rotation)
    {BeforeClone(original);return clonePose(original,ref position,ref rotation);}
    private static IntPtr CloneWithParentAtPose(IntPtr original,IntPtr parent,ref Vec position,ref Quat rotation)
    {BeforeClone(original);return cloneParentPose(original,parent,ref position,ref rotation);}
    private static IntPtr CloneWithScene(IntPtr original,ref int scene)
    {BeforeClone(original);return cloneScene(original,ref scene);}
    private static void TryInstallTopologyHooks()
    {
        var added=new List<INativeDetour>(7);
        var addedRoots=new List<Delegate>(7);
        T Attach<T>(string name,Type owner,string methodName,bool isStatic,Type[] argTypes,T callback) where T:Delegate
        {
            const System.Reflection.BindingFlags bf=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.DeclaredOnly;
            var m=owner.GetMethod(methodName,bf,null,argTypes,null);
            if(m==null||m.IsStatic!=isStatic||m.ReturnType!=typeof(void))
                throw new MissingMethodException($"Topology signature mismatch: {name}");
            var addr=IL2CPP.il2cpp_resolve_icall(name);
            if(addr==IntPtr.Zero)throw new MissingMethodException($"Topology icall missing: {name}");
            addedRoots.Add(callback);
            var d=INativeDetour.CreateAndApply(addr,callback,out T orig);
            added.Add(d);
            return orig;
        }
        try
        {
            var sceneByRef=typeof(UnityEngine.SceneManagement.Scene).MakeByRefType();
            setParent=Attach<SetParentNative>("UnityEngine.Transform::SetParent",typeof(Transform),"SetParent",false,new[]{typeof(Transform),typeof(bool)},OnSetParent);
            detachChildren=Attach<DetachNative>("UnityEngine.Transform::DetachChildren",typeof(Transform),"DetachChildren",false,Type.EmptyTypes,OnDetachChildren);
            moveScene=Attach<MoveSceneNative>("UnityEngine.SceneManagement.SceneManager::MoveGameObjectToScene_Injected",typeof(UnityEngine.SceneManagement.SceneManager),"MoveGameObjectToScene_Injected",true,new[]{typeof(GameObject),sceneByRef},OnMoveScene);
            moveScenes=Attach<MoveScenesNative>("UnityEngine.SceneManagement.SceneManager::MoveGameObjectsToSceneByInstanceId_Injected",typeof(UnityEngine.SceneManagement.SceneManager),"MoveGameObjectsToSceneByInstanceId_Injected",true,new[]{typeof(IntPtr),typeof(int),sceneByRef},OnMoveScenes);
            dontDestroyOnLoad=Attach<DetachNative>("UnityEngine.Object::DontDestroyOnLoad",typeof(UnityEngine.Object),"DontDestroyOnLoad",true,new[]{typeof(UnityEngine.Object)},OnDontDestroyOnLoad);
            setActiveRecursively=Attach<SetEnabled>("UnityEngine.GameObject::SetActiveRecursively",typeof(GameObject),"SetActiveRecursively",false,new[]{typeof(bool)},OnSetActiveRecursively);
            setActiveBatch=Attach<SetActiveBatchNative>("UnityEngine.GameObject::SetGameObjectsActive",typeof(GameObject),"SetGameObjectsActive",true,new[]{typeof(IntPtr),typeof(int),typeof(bool)},OnSetActiveBatch);
            destroyObj=Attach<DestroyNative>("UnityEngine.Object::Destroy",typeof(UnityEngine.Object),"Destroy",true,new[]{typeof(UnityEngine.Object),typeof(float)},OnDestroyObj);
            destroyImmediateObj=Attach<DestroyImmediateNative>("UnityEngine.Object::DestroyImmediate",typeof(UnityEngine.Object),"DestroyImmediate",true,new[]{typeof(UnityEngine.Object),typeof(bool)},OnDestroyImmediateObj);
            detours.AddRange(added);roots.AddRange(addedRoots);
            TopologyHooksReady=true;
            Compatibility.Report("VehicleMotionFrames","hierarchy/activity invalidation","READY","9 event icalls + SetActive installed; 1/32 staggered full verification retained");
        }
        catch(Exception e)
        {
            for(int i=added.Count-1;i>=0;i--)added[i].Dispose();
            setParent=null;detachChildren=null;dontDestroyOnLoad=null;moveScene=null;moveScenes=null;setActiveRecursively=null;setActiveBatch=null;destroyObj=null;destroyImmediateObj=null;
            TopologyHooksReady=false;
            Compatibility.Report("VehicleMotionFrames","hierarchy/activity invalidation","NATIVE_RETAINED",e.GetType().Name+": "+e.Message);
        }
    }
    private static void OnSetParent(IntPtr self,IntPtr parent,byte worldPositionStays)
    {
        bool hit=VehicleMotionFrames.NotifyTransformParentChanged(self);
        setParent!(self,parent,worldPositionStays);
        if(hit)VehicleMotionFrames.NotifyTransformParentChanged(self);
    }
    private static void OnDetachChildren(IntPtr self)
    {
        bool hit=VehicleMotionFrames.NotifyDetachChildren(self);
        detachChildren!(self);
        if(hit)VehicleMotionFrames.NotifyDetachChildren(self);
    }
    private static void OnMoveScene(IntPtr go,ref int scene)
    {
        bool hit=VehicleMotionFrames.NotifyObjectSceneChanged(go);
        moveScene!(go,ref scene);
        if(hit)VehicleMotionFrames.NotifyObjectSceneChanged(go);
    }
    private static void OnMoveScenes(IntPtr ids,int count,ref int scene)
    {
        VehicleMotionFrames.NotifyGlobalSceneChanged();
        moveScenes!(ids,count,ref scene);
        VehicleMotionFrames.NotifyGlobalSceneChanged();
    }
    private static void OnDontDestroyOnLoad(IntPtr target)
    {
        VehicleMotionFrames.NotifyGlobalSceneChanged();
        dontDestroyOnLoad!(target);
        VehicleMotionFrames.NotifyGlobalSceneChanged();
    }
    private static void OnSetActiveRecursively(IntPtr self,byte value)
    {
        bool hit=VehicleMotionFrames.NotifyObjectActivityChanged(self);
        setActiveRecursively!(self,value);
        if(hit)VehicleMotionFrames.NotifyObjectActivityChanged(self);
    }
    private static void OnSetActiveBatch(IntPtr ids,int count,byte state)
    {
        VehicleMotionFrames.NotifyGlobalActivityChanged();
        setActiveBatch!(ids,count,state);
        VehicleMotionFrames.NotifyGlobalActivityChanged();
    }
    private static void OnDestroyObj(IntPtr obj,float t)
    {
        VehicleMotionFrames.NotifyObjectDestroyed(obj,t);
        destroyObj!(obj,t);
    }
    private static void OnDestroyImmediateObj(IntPtr obj,byte allowDestroyingAssets)
    {
        bool hit=VehicleMotionFrames.NotifyObjectDestroyedImmediate(obj);
        destroyImmediateObj!(obj,allowDestroyingAssets);
        if(hit)VehicleMotionFrames.NotifyObjectDestroyedImmediate(obj);
    }
    internal static void Shutdown()
    {
        Ready=false;TopologyHooksReady=false;jobWatching=false;for(int i=detours.Count-1;i>=0;i--)detours[i].Dispose();detours.Clear();roots.Clear();
        if(returnedRayRoot!=IntPtr.Zero)IL2CPP.il2cpp_gchandle_free(returnedRayRoot);
        if(returnedSphereRoot!=IntPtr.Zero)IL2CPP.il2cpp_gchandle_free(returnedSphereRoot);
        returnedRayRoot=returnedSphereRoot=IntPtr.Zero;work=null;
    }
}
