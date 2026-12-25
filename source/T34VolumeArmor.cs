using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using UnityEngine;
using NV = System.Numerics.Vector3;
using NM = System.Numerics.Matrix4x4;
namespace ERRFO;

// ZiS-S-53 steel and ER2 surface assembly. Rigid reference fits preserve the
// authored steel boundaries. CPU volumes are not vehicle/contact colliders.
internal static class T34VolumeArmor
{
    private sealed class Data
    {
        public string root{get;set;}="T34-85";
        public string id{get;set;}="";public string source{get;set;}="";public string path{get;set;}="";
        public float nominal{get;set;}public string group{get;set;}="turret";public bool variable{get;set;}
        // Some imported meshes use centimetre-sized local coordinates with
        // a 100x model node. Steel geometry is authored in metre-sized
        // coordinates so ray determinant tolerances retain their meaning.
        public float coordinateScale{get;set;}=1;
        // Closed whole-hull reference skins also contain the inward surface
        // of the FAR wall. It must not become a near-side damage prerequisite.
        public bool nearEntryOnly{get;set;}
        public bool nearestCasingEntry{get;set;}
        public float[][] solidV{get;set;}=Array.Empty<float[]>();public int[][] solidT{get;set;}=Array.Empty<int[]>();
        public float[][] skinV{get;set;}=Array.Empty<float[]>();public int[][] skinT{get;set;}=Array.Empty<int[]>();
        public float[][][] cells{get;set;}=Array.Empty<float[][]>();
        public float[][] entryV{get;set;}=Array.Empty<float[]>();public int[][] entryT{get;set;}=Array.Empty<int[]>();
        public float[][][] fallbackCells{get;set;}=Array.Empty<float[][]>();
        public float[] frontLocal{get;set;}=Array.Empty<float>();
        public float[][] guardV{get;set;}=Array.Empty<float[]>();public int[][] guardT{get;set;}=Array.Empty<int[]>();
        internal SteelVolumeMath.CavityMesh? Guard;
        internal float[] DisplayGuards=Array.Empty<float>();
        internal NV Front;
        internal SteelVolumeMath.CavityMesh? Capture;
        internal SteelVolumeMath.Mesh? Fallback;
        public float[][] voidV{get;set;}=Array.Empty<float[]>();
        public int[][] voidT{get;set;}=Array.Empty<int[]>();
        internal SteelVolumeMath.Mesh? Mesh;
        internal SteelVolumeMath.CavityMesh? Solid;
        internal SteelVolumeMath.CavityMesh? Cavity;
        internal SteelVolumeMath.CavityMesh? Skin;
        internal bool Prepared;
    }
    // A fixed surface can share the original reference entity with variable
    // neighbors. Keep that entity for their interior gates, but use ordinary
    // armor rules for this surface; do not cut or duplicate the reference steel.
    private sealed record Binding(Vehicle Vehicle,Transform Frame,VehicleDamagablePart Part,Data Geometry,bool FixedSurface);
    private static Dictionary<string,Data>? geometry;
    private static readonly HashSet<string> preparedRoots=new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,Binding> parts=new();
    private static readonly Dictionary<IntPtr,List<Binding>> assemblies=new();
    private static readonly Dictionary<IntPtr,List<IntPtr>> owners=new();
    private sealed class Scratch
    {
        internal readonly List<SteelVolumeMath.Span> Steel=new(256),Cavity=new(8),Entry=new(128);
        internal readonly List<SteelVolumeMath.Span> Variable=new(256),CostSpans=new(256);
        internal List<SteelVolumeMath.Span>[] Material=Enumerable.Range(0,24).Select(_=>new List<SteelVolumeMath.Span>(128)).ToArray();
        internal readonly List<SteelVolumeMath.Crossing> Events=new(64);
        internal NM[] Inverse=new NM[24];
        internal bool[] Paid=new bool[24];
        internal bool InUse;
        internal void EnsureCapacity(int count)
        {
            if(count<=Inverse.Length)return;
            int next=Math.Max(count,Inverse.Length*2);
            int old=Material.Length;
            Array.Resize(ref Material,next);
            for(int i=old;i<next;i++)Material[i]=new List<SteelVolumeMath.Span>(128);
            Array.Resize(ref Inverse,next);
            Array.Resize(ref Paid,next);
        }
    }
    private sealed class DisplayCache
    {
        internal readonly ArmorPreviewAnchor Anchor=new();
        internal readonly ArmorPreviewPose Pose=new();
        internal NM[] PoseMatrices=new NM[24];
        internal Context Result;
        internal NV Hit,Normal;
        internal float NormalMm;
        internal FinalAmmoTables.Rule? Profile;
        internal bool Failed;
        internal void EnsurePoseCapacity(int count)
        {
            if(count<=PoseMatrices.Length)return;
            Array.Resize(ref PoseMatrices,Math.Max(count,PoseMatrices.Length*2));
        }
    }
    private static readonly DisplayCache nativeDisplay=new(),viewerDisplay=new();
    private static readonly HashSet<string> previewIssues=new(StringComparer.Ordinal);
    [ThreadStatic]private static Scratch? scratch;
    internal readonly record struct Context(IntPtr Part,float Mm,float End,bool Damage,bool Valid,bool FixedOnly=false,float Available=0,float AirMm=0,bool Fallback=false,float ReferenceOffset=0,NV WorldPoint=default,NV WorldDirection=default,bool ExitGuard=false,bool Deflected=false);
    [ThreadStatic]internal static Context Current;
    private static bool errorReported;
    private static int previewFrame=-1;
    private static IntPtr previewPart;
    private static Vector3 previewOrigin,previewDirection;
    private static FinalAmmoTables.Rule? previewProfile;
    private static Context previewContext;
    private static bool HasContext(VehicleDamagablePart part)=>Current.Valid&&Current.Part==part.Pointer;
    internal static bool Active(VehicleDamagablePart part)=>HasContext(part)&&!Current.FixedOnly;
    internal static float DamageBoundary(VehicleDamagablePart part,Vector3 point,Vector3 direction,bool preview=false)
    {
        if(!parts.TryGetValue(part.Pointer,out var binding)||!binding.FixedSurface||direction.sqrMagnitude<1e-12f)return float.NaN;
        if(preview)
        {
            Preview(binding,point-direction.normalized*.004f,direction,out var shown,true);
            return shown.Valid&&shown.Damage?Math.Max(0,shown.End):float.NaN;
        }
        Scratch? work=null;
        try
        {
            work=Take();var result=Solve(binding,point,direction.normalized,work);
            return result.Valid&&result.Damage?Math.Max(0,result.End):float.NaN;
        }
        finally{if(work!=null)work.InUse=false;}
    }

    internal static bool OuterOnly(VehicleDamagablePart part)=>HasContext(part)&&!Current.Damage;
    internal static bool TryCost(VehicleDamagablePart part,BulletData ammo,out float mm)
    {
        if(!TryThickness(part,out mm))return false;
        // This is the pre-existing HEAT air-gap rule, separate from steel LOS.
        var context=Active(part)?Current:previewContext;
        if(context.Valid&&context.Part==part.Pointer&&ammo.shellType==ShellType.HEAT)
            mm+=context.AirMm*.1f;
        return true;
    }
    internal static bool TryThickness(VehicleDamagablePart part,out float mm)
    {
        mm=0;if(HasContext(part)){if(Current.FixedOnly)return false;mm=Current.Mm;return true;}
        if(!AngularPreviewScope.Active||!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface)return false;
        var camera=ResourcesManager.mainCamera;if(camera==null)return false;
        var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
        var profile=binding.Geometry.variable?VolumeDeflection.Rule(AngularPreviewScope.GetAmmo()):null;
        bool same=ReferenceEquals(profile,previewProfile)&&previewFrame==Time.frameCount&&previewPart==part.Pointer&&
            previewOrigin.x==ray.origin.x&&previewOrigin.y==ray.origin.y&&previewOrigin.z==ray.origin.z&&
            previewDirection.x==ray.direction.x&&previewDirection.y==ray.direction.y&&previewDirection.z==ray.direction.z;
        if(!same)
        {
            previewFrame=Time.frameCount;previewPart=part.Pointer;previewOrigin=ray.origin;previewDirection=ray.direction;previewProfile=profile;
            previewContext=Preview(binding,ray.origin,ray.direction,out var next)?next:default;
        }
        var preview=previewContext;if(!preview.Valid||preview.FixedOnly)return false;
        mm=preview.Mm;return true;
    }
    internal static void Warm()
    {
        if(geometry!=null)return;
        foreach(string hook in new[]{nameof(T34VolumeHit),nameof(AngularPreviewArmor),nameof(GroundLayeredArmorHit),nameof(GroundLayeredArmorBudget),nameof(GroundSkirtDirect)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("Volume armor requires "+hook);
        geometry=new(StringComparer.Ordinal);
        T34ArmorColors.Warm();
        scratch??=new();
    }
    private static readonly HashSet<string> loadedRoots=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,Data[]> rootGeometry=new(StringComparer.Ordinal);
    private static void ReadRoot(string key)
    {
        if(loadedRoots.Contains(key))return;
        var rows=new List<Data>();
        if(key=="T3485")
        {
            var t34=VehicleGeometryStore.Read<Data>("T34VolumeGeometry",key);
            if(t34.Length!=9||t34.Select(x=>x.id).Distinct().Count()!=t34.Length)throw new InvalidDataException("T34 armor assembly scope");
            rows.AddRange(t34);
        }
        foreach(var source in new[]{"USVolumeGeometry","SovietVolumeGeometry","GermanVolumeGeometry"})
        {
            var added=VehicleGeometryStore.Read<Data>(source,key);
            int expected=source=="USVolumeGeometry"?USArmorSurfaceScope.VolumeCount(key):source=="SovietVolumeGeometry"?SovietArmorSurfaceScope.VolumeCount(key):GermanArmorSurfaceScope.VolumeCount(key);
            if(added.Length!=expected||added.Any(x=>GroundWeaponPolicy.Normalize(x.root)!=key||
                !(source=="USVolumeGeometry"?USArmorSurfaceScope.Volume(key,x.id):source=="SovietVolumeGeometry"?SovietArmorSurfaceScope.Volume(key,x.id):GermanArmorSurfaceScope.Volume(key,x.id))))
                throw new InvalidDataException("Per-vehicle steel assembly scope: "+key);
            rows.AddRange(added);
        }
        if(rows.Any(x=>x.group is not("turret" or "hull"))||rows.Select(x=>x.id).Distinct().Count()!=rows.Count||rows.Any(x=>geometry!.ContainsKey(x.id)))
            throw new InvalidDataException("Invalid per-vehicle steel identity");
        foreach(var row in rows)geometry!.Add(row.id,row);
        rootGeometry.Add(key,rows.ToArray());
        loadedRoots.Add(key);
    }
    internal static void Warm(string root)
    {
        Warm();
        string key=GroundWeaponPolicy.Normalize(root);
        if(preparedRoots.Contains(key))return;
        ReadRoot(key);T34ArmorColors.Warm(key);
        foreach(var row in rootGeometry[key])
        {
            if(row.Prepared||GroundWeaponPolicy.Normalize(row.root)!=key)continue;
            if(!float.IsFinite(row.coordinateScale)||row.coordinateScale is <.0001f or >10000f)
                throw new InvalidDataException("Invalid steel coordinate scale");
            if(row.variable)row.Solid=new(row.solidV,row.solidT);
            else row.Mesh=new(row.cells);
            if(row.voidT.Length>0)row.Cavity=new(row.voidV,row.voidT);
            if(row.guardT.Length>0)
            {
                row.Guard=new(row.guardV,row.guardT);
                row.DisplayGuards=row.guardT.SelectMany(t=>t.SelectMany(i=>row.guardV[i].Select(x=>x/row.coordinateScale))).ToArray();
            }
            row.Skin=new(row.skinV,row.skinT,open:true);row.Capture=new(row.entryV,row.entryT,open:true);row.Fallback=new(row.fallbackCells);
            row.Front=row.frontLocal.Length==3?new(row.frontLocal[0],row.frontLocal[1],row.frontLocal[2]):NV.Zero;
            row.Prepared=true;
        }
        preparedRoots.Add(key);
    }
    internal static void Bind(Vehicle vehicle,VehicleDamagablePart part,Transform frame,string id,bool fixedSurface=false)
    {
        string root=GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(vehicle));Warm(root);
        if(!geometry!.TryGetValue(id,out var data)||GroundWeaponPolicy.Normalize(data.root)!=root||
            root!="T3485"&&!USArmorSurfaceScope.Volume(root,id)&&!SovietArmorSurfaceScope.Volume(root,id)&&!GermanArmorSurfaceScope.Volume(root,id))throw new InvalidDataException("Volume vehicle scope");
        if(parts.ContainsKey(part.Pointer))return;
        var binding=new Binding(vehicle,frame,part,data,fixedSurface);
        parts.Add(part.Pointer,binding);
        if(!owners.TryGetValue(vehicle.Pointer,out var ids))owners[vehicle.Pointer]=ids=new();
        ids.Add(part.Pointer);
        if(!assemblies.TryGetValue(vehicle.Pointer,out var list))assemblies[vehicle.Pointer]=list=new(9);
        bool added=!list.Any(b=>b.Geometry.id==id);if(added)list.Add(binding);
        if(added&&list.Count==Expected(root))Plugin.Logger.LogInfo("VOLUME ARMOR READY: "+data.root+"; independently transformed steel entities; finite ER2 entry sheets; interior entry gates; pure steel path.");
    }
    internal static void Remove(VehicleDamagablePart part)
    {
        if(!parts.Remove(part.Pointer,out var binding))return;
        if(!owners.TryGetValue(binding.Vehicle.Pointer,out var ids))return;
        ids.Remove(part.Pointer);
        if(assemblies.TryGetValue(binding.Vehicle.Pointer,out var list))
        {
            int index=list.FindIndex(b=>b.Geometry.id==binding.Geometry.id);
            Binding? replacement=null;
            foreach(var id in ids)if(parts.TryGetValue(id,out var candidate)&&candidate.Geometry.id==binding.Geometry.id){replacement=candidate;break;}
            if(index>=0){if(replacement!=null)list[index]=replacement;else list.RemoveAt(index);}
            if(list.Count==0)assemblies.Remove(binding.Vehicle.Pointer);
        }
        if(ids.Count==0)owners.Remove(binding.Vehicle.Pointer);
        previewFrame=-1;
        nativeDisplay.Anchor.Clear();viewerDisplay.Anchor.Clear();
    }
    internal static void Forget(Vehicle vehicle)
    {
        assemblies.Remove(vehicle.Pointer);
        if(owners.Remove(vehicle.Pointer,out var ids))foreach(var id in ids)parts.Remove(id);
        previewFrame=-1;
        nativeDisplay.Anchor.Clear();viewerDisplay.Anchor.Clear();
    }
    internal static bool Variable(VehicleDamagablePart part)
    {
        if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface)return false;
        bool active=Active(part);
        var context=active?Current:(AngularPreviewScope.Active&&previewPart==part.Pointer?previewContext:default);
        return binding.Geometry.variable||context.Valid&&!context.FixedOnly;
    }
    private static void Steel(Binding binding,NV origin,NV direction,float near,float far,Scratch work,List<SteelVolumeMath.Span> output)
    {
        if(binding.Geometry.Solid is {} solid)solid.Trace(origin,direction,work.Events,output);
        else binding.Geometry.Mesh!.Trace(origin,direction,near,far,output);
    }
    private static NV Point(Transform frame,Vector3 p)
    {
        var world=frame.localToWorldMatrix;var inverse=frame.worldToLocalMatrix;
        double x=(double)p.x-world.m03,y=(double)p.y-world.m13,z=(double)p.z-world.m23;
        return new((float)(inverse.m00*x+inverse.m01*y+inverse.m02*z),(float)(inverse.m10*x+inverse.m11*y+inverse.m12*z),(float)(inverse.m20*x+inverse.m21*y+inverse.m22*z));
    }
    private static NV Vector(Transform frame,Vector3 p)
    {var v=frame.worldToLocalMatrix.MultiplyVector(p);return new(v.x,v.y,v.z);}
    private static Scratch Take()
    {
        var work=scratch??=new();if(work.InUse)throw new InvalidOperationException("Recursive steel solve");
        work.InUse=true;work.Steel.Clear();work.Cavity.Clear();work.Entry.Clear();work.Variable.Clear();work.CostSpans.Clear();foreach(var spans in work.Material)spans.Clear();return work;
    }
    private static NM Relative(Transform root,Transform leaf)
    {
        var result=NM.Identity;
        for(int depth=0;depth<24;depth++)
        {
            if(leaf.Pointer==root.Pointer)return result;
            var p=leaf.localPosition;var q=leaf.localRotation;var s=leaf.localScale;
            result*=NM.CreateScale(s.x,s.y,s.z)*NM.CreateFromQuaternion(new(q.x,q.y,q.z,q.w))*NM.CreateTranslation(p.x,p.y,p.z);
            leaf=leaf.parent??throw new InvalidDataException("Steel frame outside vehicle");
        }
        throw new InvalidDataException("Steel frame hierarchy depth");
    }
    private static ulong Prepare(Binding binding,Scratch work)
    {
        var list=assemblies[binding.Vehicle.Pointer];work.EnsureCapacity(list.Count);var root=binding.Vehicle.transform;ulong hash=14695981039346656037;
        for(int i=0;i<list.Count;i++)
        {
            int prior=-1;for(int j=0;j<i;j++)if(list[j].Frame.Pointer==list[i].Frame.Pointer&&list[j].Geometry.coordinateScale==list[i].Geometry.coordinateScale){prior=j;break;}
            if(prior>=0){work.Inverse[i]=work.Inverse[prior];continue;}
            var relative=Relative(root,list[i].Frame);
            if(!NM.Invert(relative,out work.Inverse[i]))throw new InvalidDataException("Singular steel frame");
            work.Inverse[i]*=NM.CreateScale(list[i].Geometry.coordinateScale);
            void Add(float v){unchecked{hash=(hash^(uint)BitConverter.SingleToInt32Bits(v))*1099511628211;}}
            Add(relative.M11);Add(relative.M12);Add(relative.M13);Add(relative.M21);Add(relative.M22);Add(relative.M23);
            Add(relative.M31);Add(relative.M32);Add(relative.M33);Add(relative.M41);Add(relative.M42);Add(relative.M43);
        }
        return hash;
    }
    private static int Index(Binding binding)
    {var list=assemblies[binding.Vehicle.Pointer];for(int i=0;i<list.Count;i++)if(list[i].Geometry.id==binding.Geometry.id)return i;throw new InvalidDataException("Unregistered steel owner");}
    private static int Expected(string root)=>root=="T3485"?9:USArmorSurfaceScope.VolumeCount(root)+SovietArmorSurfaceScope.VolumeCount(root)+GermanArmorSurfaceScope.VolumeCount(root);
    private static Context Solve(Binding binding,Vector3 point,Vector3 direction,Scratch work,Context previous=default,NV? localPoint=null,NV? localDirection=null,BulletData? paidAmmo=null,FinalAmmoTables.Rule? deflection=null,float? viewerHeatBody=null)
    {
        if(!assemblies.TryGetValue(binding.Vehicle.Pointer,out var list)||list.Count!=Expected(GroundWeaponPolicy.Normalize(binding.Geometry.root)))throw new InvalidDataException("Incomplete armor assembly");
        // Entry colliders follow ER2. WT steel retains its own shape. Probe
        // around THIS entry, then anchor to a genuine outward reference entry;
        // never choose an opposite wall merely because the near gun port is open.
        const float probe=.45f;
        if(localPoint==null)Prepare(binding,work);
        var root=binding.Vehicle.transform;
        var hit=localPoint??Point(root,point);var ray=localDirection??Vector(root,direction);
        var origin=hit-ray*probe;
        int owner=Index(binding);
        var ownerInverse=work.Inverse[owner];
        var worldPoint=new NV(point.x,point.y,point.z);var worldDirection=new NV(direction.x,direction.y,direction.z);
        // Double-sided native ray queries also report the exterior EXIT when a
        // ray is already inside. That is not another armor entry / health hit.
        bool found=binding.Geometry.Capture!.FirstSurface(NV.Transform(hit-ray*.002f,ownerInverse),
            NV.TransformNormal(ray,ownerInverse),.006f,out float surfaceAt,out float facing,out var localNormal);
        if(found&&
            Math.Abs(surfaceAt-.002f)<.001f&&facing<-.0001f)
            return new(binding.Part.Pointer,0,0,false,true,WorldPoint:worldPoint,WorldDirection:worldDirection,ExitGuard:true);
        bool samePath=previous.Valid&&parts.TryGetValue(previous.Part,out var coveredPart)&&
            coveredPart.Vehicle.Pointer==binding.Vehicle.Pointer&&coveredPart.Geometry.group==binding.Geometry.group&&
            NV.Dot(previous.WorldDirection,worldDirection)>.9999f;
        bool covered=samePath&&VolumeDeflection.Covered(previous.WorldPoint,previous.WorldDirection,previous.End,worldPoint,worldDirection);
        bool deflected=false;
        if(deflection!=null&&binding.Geometry.variable&&!covered)
        {
            // The query membrane locates the actual ER2 impact surface. Its
            // normal selects a NEW ray, not a multiplier on the previous LOS.
            var inverse=root.worldToLocalMatrix;
            var worldToRoot=new NM(inverse.m00,inverse.m10,inverse.m20,0,inverse.m01,inverse.m11,inverse.m21,0,
                inverse.m02,inverse.m12,inverse.m22,0,0,0,0,1);
            var worldToMesh=worldToRoot*ownerInverse;
            NV normal;
            if(found)normal=NV.TransformNormal(localNormal,NM.Transpose(worldToMesh));
            else
            {
                var local=NV.Transform(hit,ownerInverse);
                if(!binding.Geometry.Capture.NearSurface(local,worldToMesh,worldDirection,out normal))
                {
                    var incoming=NV.TransformNormal(ray,ownerInverse);
                    if(binding.Geometry.root is not ("Panzer v Panther" or "Panzer v Panther Winter"
                            or "Panzer V Panther A" or "Panzer V Panther A ZM")
                        || !binding.Geometry.id.EndsWith("/gun_mask_01_dm",StringComparison.Ordinal)
                        || !binding.Geometry.Capture.MaskEntryNormal(local,incoming,out var entryNormal))
                        throw new InvalidDataException($"No nearby volume entry: {binding.Geometry.root}/{binding.Geometry.id} local={local} dir={incoming}");
                    normal=NV.TransformNormal(entryNormal,NM.Transpose(worldToMesh));
                }
                if(NV.Dot(normal,worldDirection)>.0001f)
                    return new(binding.Part.Pointer,0,0,false,true,WorldPoint:worldPoint,WorldDirection:worldDirection,ExitGuard:true);
            }
            deflected=VolumeDeflection.Direction(deflection,worldDirection,normal,out var bent,out _);
            if(deflected)
            {
                worldDirection=bent;direction=new(bent.X,bent.Y,bent.Z);
                ray=Vector(root,direction);origin=hit-ray*probe;
            }
        }
        float consumed=0;
        if(samePath&&(deflection==null||covered))
            consumed=Math.Max(consumed,Math.Max(0,NV.Dot(previous.WorldPoint-worldPoint,worldDirection)+probe+previous.End));
        float requiredEnd=0,anchor=float.PositiveInfinity;bool ownerMapped=false,paidAny=false;
        for(int memberIndex=0;memberIndex<list.Count;memberIndex++)
        {
            var member=list[memberIndex];
            work.Paid[memberIndex]=false;
            if(member.Geometry.group!=binding.Geometry.group)continue;
            bool paid=work.Paid[memberIndex]=GroundLayeredArmor.PaidBefore(member.Part.Pointer,binding.Vehicle.Pointer,paidAmmo,direction);
            paidAny|=paid;
            var o=NV.Transform(origin,work.Inverse[memberIndex]);var d=NV.TransformNormal(ray,work.Inverse[memberIndex]);
            work.Entry.Clear();Steel(member,o,d,consumed,8,work,work.Entry);
            if(consumed>0)Trim(work.Entry,consumed);
            SteelVolumeMath.Union(work.Entry);
            bool own=member.Geometry.id==binding.Geometry.id;
            work.Material[memberIndex].AddRange(work.Entry);
            // A bow MG or gun mask on the opposite side of the crew space is
            // not another mandatory wall when shooting from behind it.
            if(work.Entry.Count>0&&(own||member.Geometry.Front==NV.Zero||NV.Dot(member.Geometry.Front,d)<0))
            {
                float first;
                float gateEnd=member.Geometry.nearestCasingEntry?
                    member.Geometry.Skin!.NearestEntryGate(o,d,work.Events,work.Entry,probe*2,out first):member.Geometry.nearEntryOnly?
                    member.Geometry.Skin!.EntryGateBounded(o,d,work.Events,work.Entry,probe*2,out first):
                    member.Geometry.Skin!.EntryGate(o,d,work.Events,work.Entry,probe*2,out first);
                anchor=Math.Min(anchor,first);requiredEnd=Math.Max(requiredEnd,gateEnd);if(own)ownerMapped=float.IsFinite(first);
            }
            work.Steel.AddRange(work.Entry);
            if(!paid)work.CostSpans.AddRange(work.Entry);
            if(!paid&&member.Geometry.variable)work.Variable.AddRange(work.Entry);
            member.Geometry.Cavity?.Trace(o,d,work.Events,work.Cavity);
        }
        bool unmapped=!float.IsFinite(anchor);
        bool guard=!unmapped&&binding.Geometry.variable&&!ownerMapped&&binding.Geometry.Guard is {} guardMesh&&guardMesh.FirstHit(NV.Transform(origin,ownerInverse),NV.TransformNormal(ray,ownerInverse),out float guardAt,out _)&&Math.Abs(guardAt-probe)<.001f;
        bool fallback=unmapped||binding.Geometry.variable&&!ownerMapped&&!guard;
        if(fallback)
        {
            // A reference omission on a closed tank needs a finite local skin,
            // including backing entry guards. A tangential skim of a ball must
            // not bypass the main-plate closure behind it and award hull damage.
            if(unmapped)requiredEnd=0;
            bool added=false;
            for(int i=0;i<list.Count;i++)
            {
                var member=list[i];bool own=member.Geometry.id==binding.Geometry.id;
                if(member.Geometry.group!=binding.Geometry.group||!unmapped&&!own)continue;
                var o=NV.Transform(origin,work.Inverse[i]);var d=NV.TransformNormal(ray,work.Inverse[i]);
                if(!own&&member.Geometry.Front!=NV.Zero&&NV.Dot(member.Geometry.Front,d)>=0)continue;
                work.Entry.Clear();member.Geometry.Fallback!.Trace(o,d,0,8,work.Entry);SteelVolumeMath.Union(work.Entry);
                float first=float.PositiveInfinity,last=0;
                if(own&&!unmapped)
                {
                    foreach(var span in work.Entry)if(span.A<=probe+.001f&&span.B>=probe-.001f){first=span.A;last=span.B;break;}
                }
                else last=member.Geometry.Capture!.EntryGateBounded(o,d,work.Events,work.Entry,probe*2,out first);
                if(!float.IsFinite(first))continue;
                if(last<=consumed+.00001f)continue;
                foreach(var span in work.Entry)
                {
                    float a=Math.Max(consumed,Math.Max(first,span.A)),b=Math.Min(last,span.B);
                    if(b-a<=1e-7f)continue;
                    work.Material[i].Add(new(a,b));anchor=Math.Min(anchor,a);added=true;
                }
                requiredEnd=Math.Max(requiredEnd,last);SteelVolumeMath.Union(work.Material[i]);
            }
            if(!added)
            {
                if(consumed>0)return new(binding.Part.Pointer,0,Math.Max(0,consumed-probe),false,true,WorldPoint:worldPoint,WorldDirection:worldDirection);
                throw new InvalidDataException("Closed entry has neither reference steel nor finite local fallback");
            }
            work.Steel.Clear();work.CostSpans.Clear();work.Variable.Clear();
            for(int i=0;i<list.Count;i++)
            {
                work.Steel.AddRange(work.Material[i]);
                if(!work.Paid[i])work.CostSpans.AddRange(work.Material[i]);
                if(!work.Paid[i]&&list[i].Geometry.variable)work.Variable.AddRange(work.Material[i]);
            }
        }
        Shift(work.Steel,anchor);Shift(work.CostSpans,anchor);Shift(work.Variable,anchor);Shift(work.Cavity,anchor);
        requiredEnd=Math.Max(0,requiredEnd-anchor);
        bool damage=SteelVolumeMath.BarrierTo(work.Steel,work.Cavity,requiredEnd,out float occupiedMm,out float end);
        float mm=SteelVolumeMath.LayerCost(work.CostSpans,end);
        if(!float.IsFinite(mm)||mm<0||mm==0&&!paidAny)throw new InvalidDataException("Closed entry produced no steel path");
        bool variable=false;
        foreach(var span in work.Variable)if(Math.Min(end,span.B)>Math.Max(0,span.A)+1e-7f){variable=true;break;}
        float airMm=Math.Max(0,end*1000-occupiedMm);
        if(paidAny)
        {
            // Earlier fixed layers already paid their preceding flight. Keep
            // all real steel for the cavity gate, but charge new air only.
            float start=Math.Max(0,probe-anchor),occupied=0;
            foreach(var span in work.Steel)occupied+=Math.Max(0,Math.Min(end,span.B)-Math.Max(start,span.A));
            airMm=Math.Max(0,(end-start-occupied)*1000);
        }
        if(airMm>0&&(viewerHeatBody.HasValue||paidAmmo!=null&&paidAmmo.shellType==ShellType.HEAT))
        {
            float body=viewerHeatBody??GroundLayeredArmor.IncomingBody(binding.Part,paidAmmo!);
            if(body>0)airMm=Math.Max(0,airMm-SteelVolumeMath.UnchargedAir(work.Steel,work.CostSpans,
                paidAny?Math.Max(0,probe-anchor):0,end,body));
        }
        return new(binding.Part.Pointer,mm,Math.Max(0,end+anchor-probe),damage,true,!binding.Geometry.variable&&!variable,
            AirMm:airMm,Fallback:fallback,ReferenceOffset:anchor-probe,WorldPoint:worldPoint,WorldDirection:worldDirection,Deflected:deflected);
    }
    private static void Trim(List<SteelVolumeMath.Span> spans,float start)
    {
        int count=0;
        for(int i=0;i<spans.Count;i++){var span=spans[i];if(span.B>start+1e-5f)spans[count++]=new(Math.Max(start,span.A),span.B);}
        if(count<spans.Count)spans.RemoveRange(count,spans.Count-count);
    }
    private static void Shift(List<SteelVolumeMath.Span> spans,float offset)
    {for(int i=0;i<spans.Count;i++){var span=spans[i];spans[i]=new(span.A-offset,span.B-offset);}}
    internal static Context Enter(VehicleDamagablePart part,Vector3 point,ref Vector3 direction,BulletData? ammo=null)
    {
        var before=Current;Current=default;
        if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface)return before;
        Scratch? work=null;
        try
        {
            if(direction.sqrMagnitude<1e-12f)throw new InvalidDataException("Invalid volume ray");
            var queryDirection=direction;queryDirection.Normalize();work=Take();Current=Solve(binding,point,queryDirection,work,before.FixedOnly?default:before,
                paidAmmo:ammo,deflection:binding.Geometry.variable?VolumeDeflection.Rule(ammo):null);
            if(Current.FixedOnly&&Current.Damage)Current=default;
            if(Current.Valid&&!Current.FixedOnly&&Current.Deflected)
                direction=new(Current.WorldDirection.X,Current.WorldDirection.Y,Current.WorldDirection.Z);
        }
        catch(Exception error)
        {
            // An invalid/missing interval must never turn an exterior support
            // into an unconditional vehicle-health hit or a fixed 75mm wall.
            Current=new(part.Pointer,int.MaxValue,0,false,true);
            if(!errorReported){errorReported=true;Compatibility.Error("T34VolumeArmor","steel ray rejected",error);}
        }
        finally{if(work!=null)work.InUse=false;}
        return before;
    }
    private static bool Preview(Binding binding,Vector3 origin,Vector3 direction,out Context result,bool viewer=false)
    {
        result=default;Scratch? work=null;
        try
        {
            direction.Normalize();work=Take();
            Prepare(binding,work);var root=binding.Vehicle.transform;
            var o=Point(root,origin);var d=Vector(root,direction);var cache=viewer?viewerDisplay:nativeDisplay;
            var profile=viewer||!binding.Geometry.variable?null:VolumeDeflection.Rule(AngularPreviewScope.GetAmmo());
            var members=assemblies[binding.Vehicle.Pointer];cache.EnsurePoseCapacity(members.Count);int poseCount=0;
            for(int i=0;i<members.Count;i++)if(members[i].Geometry.group==binding.Geometry.group)cache.PoseMatrices[poseCount++]=work.Inverse[i];
            ulong pose=cache.Pose.Read(binding.Vehicle.Pointer.ToInt64(),cache.PoseMatrices,poseCount);
            int owner=Index(binding);var inverse=work.Inverse[owner];
            if(!binding.Geometry.Capture!.FirstHit(NV.Transform(o,inverse),NV.TransformNormal(d,inverse),out float entry,out _))
            {cache.Anchor.Clear();cache.Failed=false;return false;}
            var hit=o+d*entry;
            // Mesh chunks of the same authored steel entity share a readout
            // anchor. A genuinely different entity still refreshes immediately.
            if(ReferenceEquals(cache.Profile,profile)&&cache.Anchor.Matches(owner,pose,hit,d))
            {result=cache.Result with{Part=binding.Part.Pointer};return !cache.Failed&&(!result.FixedOnly||!result.Damage);}
            cache.Profile=profile;
            try{result=Solve(binding,origin+direction*entry,direction,work,localPoint:hit,localDirection:d,deflection:profile);}
            catch(InvalidDataException error)
            {
                cache.Anchor.Set(owner,pose,hit,d);cache.Result=default;cache.Failed=true;
                if(previewIssues.Count<16&&previewIssues.Add(binding.Geometry.id+"/"+error.Message))
                {
                    var frames=new float[members.Count][];
                    for(int i=0;i<frames.Length;i++){var m=work.Inverse[i];frames[i]=new[]{m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44};}
                    Compatibility.Report("VolumePreview",binding.Geometry.id,"READOUT_UNAVAILABLE",
                        $"{error.Message};owner={owner};localHit={hit};localDirection={d};inverseFrames={JsonSerializer.Serialize(frames)};display only; real-hit guard unchanged");
                }
                return false;
            }
            cache.Anchor.Set(owner,pose,hit,d);cache.Result=result;cache.Failed=false;cache.Hit=hit;cache.NormalMm=0;
            return !result.FixedOnly||!result.Damage;
        }
        finally{if(work!=null)work.InUse=false;}
    }
    // Read-only bridge for the independent viewer. Geometric LOS only, with the
    // same moving mantlet/cheek assembly and crew-cavity stop as real hits.
    public static bool TryRay(VehicleDamagablePart part,Vector3 origin,Vector3 direction,out float mm,out bool reachesInterior)
    {
        mm=0;reachesInterior=false;
        if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface||!Preview(binding,origin,direction,out var context,true))return false;
        mm=context.Mm;reachesInterior=context.Damage;return true;
    }
    // A separate scratch lease keeps the viewer out of the live hit context.
    internal static Context ViewerCost(VehicleDamagablePart part,Vector3 point,Vector3 direction,BulletData ammo,float? heatBody)
    {
        if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface)return default;
        var work=Take();
        try{return Solve(binding,point,direction,work,deflection:binding.Geometry.variable?VolumeDeflection.Rule(ammo):null,viewerHeatBody:heatBody);}
        finally{work.InUse=false;}
    }
    // Viewer-only status: 0 ordinary/fixed path, 1 measured steel, 2 unavailable.
    // No guessed nominal substitute and no relaxation of the real-hit solver.
    public static int ReadViewer(VehicleDamagablePart part,Vector3 origin,Vector3 direction,Vector3 normal,out float mm,out float local,out bool interior)
    {
        mm=local=float.NaN;interior=false;
        if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface)return 0;
        if(!Preview(binding,origin,direction,out var context,viewer:true))return viewerDisplay.Failed?2:0;
        mm=context.Mm;local=binding.Geometry.nominal;interior=context.Damage;
        if(normal.sqrMagnitude>1e-12f)
        {
            var n=Vector(binding.Vehicle.transform,normal);
            if(viewerDisplay.NormalMm>0&&NV.DistanceSquared(n,viewerDisplay.Normal)<=1e-8f)local=viewerDisplay.NormalMm;
            else
            {
                var relative=Relative(binding.Vehicle.transform,binding.Frame);
                if(NM.Invert(relative,out var inverse))
                {
                    inverse*=NM.CreateScale(binding.Geometry.coordinateScale);
                    if(TryNormalLocal(binding,NV.Transform(viewerDisplay.Hit,inverse),NV.TransformNormal(n,inverse),out float measured))local=measured;
                }
                viewerDisplay.Normal=n;viewerDisplay.NormalMm=local;
            }
        }
        return 1;
    }
    public static bool TryColors(VehicleDamagablePart part,out float[] xyz,out float[] mm)
    {
        xyz=mm=Array.Empty<float>();
        return parts.TryGetValue(part.Pointer,out var binding)&&!binding.FixedSurface&&binding.Geometry.variable&&T34ArmorColors.TryGet(binding.Geometry.root,binding.Geometry.id,out xyz,out mm);
    }
    public static string PreviewGroup(VehicleDamagablePart part)
        =>parts.TryGetValue(part.Pointer,out var binding)&&!binding.FixedSurface?binding.Geometry.group:"";
    // Capture membranes close ray-entry holes. They are neither visible steel
    // nor another charged layer; the viewer filters them once during build.
    public static float[] ViewerGuards(VehicleDamagablePart part)
        =>parts.TryGetValue(part.Pointer,out var binding)&&!binding.FixedSurface?binding.Geometry.DisplayGuards:Array.Empty<float>();
    public static bool TryReadout(VehicleDamagablePart part,Vector3 origin,Vector3 direction,Vector3 normal,out float mm,out float local)
    {
        mm=local=0;
        if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface||!Preview(binding,origin,direction,out var context,true))return false;
        mm=context.Mm;local=binding.Geometry.nominal;
        var n=Vector(binding.Vehicle.transform,normal);
        if(viewerDisplay.NormalMm>0&&NV.DistanceSquared(n,viewerDisplay.Normal)<=1e-8f)local=viewerDisplay.NormalMm;
        else
        {
            var relative=Relative(binding.Vehicle.transform,binding.Frame);
            if(NM.Invert(relative,out var inverse))
            {
                inverse*=NM.CreateScale(binding.Geometry.coordinateScale);
                if(TryNormalLocal(binding,NV.Transform(viewerDisplay.Hit,inverse),NV.TransformNormal(n,inverse),out float measured))local=measured;
            }
            viewerDisplay.Normal=n;viewerDisplay.NormalMm=local;
        }
        return true;
    }
    internal static bool TryNormal(VehicleDamagablePart part,Vector3 point,Vector3 normal,out float mm)
    {
        mm=0;if(!parts.TryGetValue(part.Pointer,out var binding)||binding.FixedSurface||!binding.Geometry.variable)return false;
        return TryNormalLocal(binding,Point(binding.Frame,point)*binding.Geometry.coordinateScale,Vector(binding.Frame,normal)*binding.Geometry.coordinateScale,out mm);
    }
    private static bool TryNormalLocal(Binding binding,NV point,NV normal,out float mm)
    {
        mm=0;if(!binding.Geometry.variable)return false;Scratch? work=null;
        try
        {
            normal=NV.Normalize(normal);work=Take();const float probe=.45f;
            var o=point+normal*probe;var d=-normal;
            Steel(binding,o,d,0,8,work,work.Entry);SteelVolumeMath.Union(work.Entry);
            binding.Geometry.Skin!.EntryGate(o,d,work.Events,work.Entry,probe*2,out float entry);
            if(float.IsFinite(entry))foreach(var span in work.Entry)if(entry>=span.A-.00005f&&entry<=span.B+.00005f){mm=(span.B-span.A)*1000;return mm>.001f;}
            work.Entry.Clear();binding.Geometry.Fallback!.Trace(o,d,0,8,work.Entry);SteelVolumeMath.Union(work.Entry);
            foreach(var span in work.Entry)if(span.A<=probe+.001f&&span.B>=probe-.001f){mm=(span.B-span.A)*1000;return mm>.001f;}
            return false;
        }
        finally{if(work!=null)work.InUse=false;}
    }
    internal static float PenetrationValue(VehicleDamagablePart part,BulletData ammo,float available)
    {
        TryCost(part,ammo,out float required);
        Current=Current with {Available=available};
        if(Current.Damage)
            return SteelVolumeMath.NativePenetration(available,required,part.armorThickness);
        return FinalAmmoTables.HasAngles(ammo)?Math.Max(0,available-(required-MathF.Floor(required))):available;
    }
    
}
[HarmonyPatch]
internal static class T34VolumeHit
{
    // Generated steel owners are base parts; do not add this prototype hook to
    // wheel/track/detachable overrides used by every other vehicle.
    internal static IEnumerable<MethodBase> TargetMethods()
    {yield return AccessTools.DeclaredMethod(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryPenetrateArmor));}
    [HarmonyPriority(Priority.Low-10)]
    private static void Prefix(VehicleDamagablePart __instance,BulletData __0,Vector3 __2,ref Vector3 __3,out T34VolumeArmor.Context __state)
        =>__state=T34VolumeArmor.Enter(__instance,__2,ref __3,__0);
    
    private static Exception? Finalizer(Exception? __exception,T34VolumeArmor.Context __state)
    {T34VolumeArmor.Current=__state;return __exception;}
}
