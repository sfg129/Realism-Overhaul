using System.Collections;
using System.Reflection;
using UnityEngine;

namespace ERRFOArmorViewer;

// A read-only bridge. No dependence on the main mod's assembly at compile time,
// no projectile/physics hooks, no calls to global armor-position synchronization.
internal sealed class ArmorBridge
{
    private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    private readonly Func<Vehicle,IEnumerable> bindings;
    private readonly Func<Vehicle,string>? canonicalRoot;
    private readonly Func<VehicleDamagablePart,bool> isAdditional;
    private readonly Func<VehicleDamagablePart,int>? category;
    private readonly Func<VehicleDamagablePart,bool>? displayExterior;
    private readonly Func<VehicleDamagablePart,string>? volumeGroup;
    private readonly Func<VehicleDamagablePart,float[]>? viewerGuards;
    private delegate void ReadRule(VehicleDamagablePart part,out long assembly,out int role,out bool frontOnly,out Vector3 axis,out long conditional);
    private readonly ReadRule? rule;
    private delegate bool ReadOriented(VehicleDamagablePart part,out long entity);
    private readonly ReadOriented? oriented;
    private readonly Func<VehicleDamagablePart,Vector3,Vector3,int>? entryFacing;
    private readonly Func<VehicleDamagablePart,Vector3,bool>? acceptBacking;
    private readonly Func<VehicleDamagablePart,Vector3,Vector3,float>? damageEntryDistance;
    internal readonly record struct RuleData(long Assembly,int Role,bool FrontOnly,Vector3 Axis,long Conditional,bool Oriented=false,long Entity=0);
    private readonly FieldInfo? mudguardMesh;
    private readonly FieldInfo source=null!,shapes=null!,frame=null!,anchor=null!;
    private delegate bool VolumeField(VehicleDamagablePart part,out float[] xyz,out float[] mm);
    private delegate int VolumeDetail(VehicleDamagablePart part,Vector3 origin,Vector3 direction,Vector3 normal,out float mm,out float local,out bool interior);
    private readonly VolumeField? volumeField;
    private readonly VolumeDetail? volumeDetail;
    private delegate float Simulation(Vector3 origin,Vector3 direction,List<(VehicleDamagablePart,float,Vector3,bool,bool)> route);
    private readonly Simulation? simulation;
    private delegate bool TrackPhysical(IntPtr logicalPtr,out IntPtr physicalPtr);
    private readonly TrackPhysical? trackPhysical;
    internal bool HasSimulation=>simulation!=null;
    internal float Simulate(Vector3 origin,Vector3 direction,List<(VehicleDamagablePart,float,Vector3,bool,bool)> route)
    {
        try{return simulation?.Invoke(origin,direction,route)??float.NaN;}
        catch(Exception e){VolumeIssue("simulation",e.Message);return float.NaN;}
    }
    private readonly HashSet<string> volumeIssues=new(StringComparer.Ordinal);
    internal readonly record struct Shape(Collider Collider,Transform Source,Transform Anchor,Matrix4x4 Relative);
    internal ArmorBridge()
    {
        var assembly=Plugin.MainAssembly;
        if(assembly==null)
        {
            bindings=_=>Array.Empty<object>();isAdditional=_=>false;
            return;
        }
        simulation=TryBind<Simulation>(assembly.GetType("ERRFO.ArmorViewerSimulation",false),"Required");
        trackPhysical=TryBind<TrackPhysical>(assembly.GetType("ERRFO.TrackQueryProxy",false),"TryGetPhysical");
        var motion=assembly.GetType("ERRFO.VehicleMotionFrames",true)!;
        var method=motion.GetMethod("ArmorBindings",Flags)??throw new MissingMethodException("ArmorBindings");
        // Covariant return binding is wrapped once, outside the frame loop.
        bindings=v=>(IEnumerable)method.Invoke(null,new object[]{v})!;
        canonicalRoot=TryBind<Func<Vehicle,string>>(assembly.GetType("ERRFO.GroundArmorGeometry",false),"LayoutRoot");
        var binding=motion.GetNestedType("Binding",Flags)!;
        mudguardMesh=binding.GetField("MudguardMesh",Flags);
        source=binding.GetField("Source",Flags)!;shapes=binding.GetField("Shapes",Flags)!;frame=binding.GetField("Frame",Flags)!;
        anchor=motion.GetNestedType("Frame",Flags)!.GetField("Anchor",Flags)!;
        var skirt=assembly.GetType("ERRFO.GroundLayeredArmor",true)!.GetMethod("IsSkirt",Flags)!;
        isAdditional=skirt.CreateDelegate<Func<VehicleDamagablePart,bool>>();
        var volume=assembly.GetType("ERRFO.T34VolumeArmor",false);
        volumeDetail=TryBind<VolumeDetail>(volume,"ReadViewer")??throw new MissingMethodException("ERRFO viewer requires ReadViewer");
        volumeField=TryBind<VolumeField>(volume,"TryColors")??throw new MissingMethodException("ERRFO viewer requires TryColors");
        volumeGroup=TryBind<Func<VehicleDamagablePart,string>>(volume,"PreviewGroup")??throw new MissingMethodException("ERRFO viewer requires PreviewGroup");
        viewerGuards=TryBind<Func<VehicleDamagablePart,float[]>>(volume,"ViewerGuards")??throw new MissingMethodException("ERRFO viewer requires ViewerGuards");
        var metadata=assembly.GetType("ERRFO.ArmorViewerQueries",false);
        displayExterior=TryBind<Func<VehicleDamagablePart,bool>>(metadata,"DisplayExterior");
        category=TryBind<Func<VehicleDamagablePart,int>>(metadata,"Category")??throw new MissingMethodException("ERRFO viewer requires Category");
        rule=TryBind<ReadRule>(metadata,"Rule")??throw new MissingMethodException("ERRFO viewer requires Rule");
        oriented=TryBind<ReadOriented>(metadata,"OrientedRule")??throw new MissingMethodException("ERRFO viewer requires OrientedRule");
        entryFacing=TryBind<Func<VehicleDamagablePart,Vector3,Vector3,int>>(metadata,"EntryFacing")??throw new MissingMethodException("ERRFO viewer requires EntryFacing");
        acceptBacking=TryBind<Func<VehicleDamagablePart,Vector3,bool>>(metadata,"AcceptBacking")??throw new MissingMethodException("ERRFO viewer requires AcceptBacking");
        damageEntryDistance=TryBind<Func<VehicleDamagablePart,Vector3,Vector3,float>>(metadata,"DamageEntryDistance")??throw new MissingMethodException("ERRFO viewer requires DamageEntryDistance");
        if(source==null||shapes==null||frame==null||anchor==null)throw new MissingFieldException("Armor motion-frame contract");
    }
    private static T? TryBind<T>(Type? type,string methodName) where T:Delegate
    {
        if(type==null)return null;
        try
        {
            var m=type.GetMethod(methodName,Flags);
            return m?.CreateDelegate<T>();
        }
        catch(Exception error)
        {
            Plugin.Instance?.Log.LogWarning($"ARMOR VIEWER optional bridge {type.Name}.{methodName} unavailable: {error.Message}");
            return null;
        }
    }
    internal bool Additional(VehicleDamagablePart part)=>isAdditional(part);
    internal string CanonicalRoot(Vehicle vehicle)=>canonicalRoot?.Invoke(vehicle)??vehicle.gameObject.name;
    // Older RO versions put applique (1) and fittings (2) on the same
    // continuation path even though their display palettes used to differ.
    internal bool DisplayExterior(VehicleDamagablePart part,bool legacyLayer)=>displayExterior?.Invoke(part)??legacyLayer;
    internal int Category(VehicleDamagablePart part)=>category?.Invoke(part)??(Additional(part)?2:0);
    internal RuleData Rule(VehicleDamagablePart part)
    {
        if(rule==null)return new(0,-1,false,Vector3.zero,0);
        rule(part,out long assembly,out int role,out bool front,out var axis,out long backing);
        long entity=0;bool hasEntry=oriented!=null&&entryFacing!=null&&oriented(part,out entity);
        return new(assembly,role,front,axis,backing,hasEntry,entity);
    }
    internal int EntryFacing(VehicleDamagablePart part,Vector3 point,Vector3 direction)=>entryFacing?.Invoke(part,point,direction)??0;
    internal bool AcceptBacking(VehicleDamagablePart part,Vector3 direction)=>acceptBacking?.Invoke(part,direction)??true;
    internal float DamageEntryDistance(VehicleDamagablePart part,Vector3 point,Vector3 direction)=>damageEntryDistance?.Invoke(part,point,direction)??float.PositiveInfinity;
    internal string VolumeGroup(VehicleDamagablePart part)=>volumeGroup?.Invoke(part)??"";
    internal Geometry.Data DisplayGeometry(VehicleDamagablePart part,Geometry.Data mesh)
        =>Geometry.WithoutCaptureGuards(mesh,viewerGuards?.Invoke(part)??Array.Empty<float>());
    private void VolumeIssue(string role,string detail)
    {
        if(volumeIssues.Count<16&&volumeIssues.Add(role+"/"+detail))
            Plugin.Instance?.Log.LogWarning("Volume "+role+" temporarily unavailable; armor display retained: "+detail);
    }
    internal bool VolumePath(VehicleDamagablePart part,Vector3 origin,Vector3 direction,out float mm,out bool interior,out bool unavailable)
    {
        mm=float.NaN;interior=unavailable=false;if(volumeDetail==null)return false;
        try
        {
            int status=volumeDetail(part,origin,direction,default,out mm,out _,out interior);
            unavailable=status is not (0 or 1);
            return status==1;
        }
        catch(Exception error){unavailable=true;VolumeIssue("path",error.Message);return false;}
    }
    internal float[]? Colors(VehicleDamagablePart part,Geometry.Data mesh)
    {
        if(volumeField==null)return null;
        // The field identifies real volume surfaces; its local extremes no
        // longer drive presentation. Nominal thickness is a moderate per-part
        // representative only. Readout and penetration still use real paths.
        try{return volumeField(part,out _,out _)?VolumeColors.Uniform(mesh.Vertices.Length,part.armorThickness):null;}
        catch(Exception error){Plugin.Instance.Log.LogWarning("Volume color field unavailable: "+error.Message);return null;}
    }
    internal ArmorReadout Readout(VehicleDamagablePart part,float nominal,Vector3 origin,Vector3 direction,Vector3 point,Vector3 normal)
    {
        try
        {
            if(volumeDetail==null)return ArmorReadout.From(nominal,Vector3.Dot(-direction,normal));
            int status=volumeDetail(part,origin,direction,normal,out float detailedLos,out float local,out _);
            if(status==1)return new(ArmorReadout.Round(local),ArmorReadout.Round(detailedLos),true);
            if(status==0)return ArmorReadout.From(nominal,Vector3.Dot(-direction,normal));
            return new(float.NaN,float.NaN,true);
        }
        catch(Exception error)
        {
            VolumeIssue("readout",error.Message);
            return new(float.NaN,float.NaN,true);
        }
    }
    internal static bool Cosmetic(Transform node)=>node.gameObject.layer==15||
        node.name=="ERRFO motion query batch"||
        node.name.StartsWith("ERRFO ejected",StringComparison.Ordinal)||
        node.name.StartsWith("ERRFO viewer",StringComparison.Ordinal);
    private static bool Eligible(Collider collider,Vehicle vehicle)
    {
        var node=collider.transform;
        int layer=node.gameObject.layer;
        if(layer==2||Cosmetic(node)||((int)ResourcesManager.bulletMask&(1<<layer))==0||
            collider.GetComponentInParent<Soldier>()!=null)return false;
        var part=collider.GetComponent<VehicleDamagablePart>()??collider.GetComponentInParent<VehicleDamagablePart>();
        return part!=null&&part.rootVeh!=null&&part.rootVeh.Pointer==vehicle.Pointer;
    }
    private Collider ResolveTrack(Collider collider,HashSet<IntPtr> seen)
    {
        // Merged track query colliders live on an isolated unused layer while
        // the native track owner holds a meshless logical proxy collider.
        // Map logical -> physical so the viewer renders the real merged mesh
        // without changing physics isolation or duplicating end-wheel shapes.
        if(trackPhysical!=null&&trackPhysical(collider.Pointer,out IntPtr physPtr)&&physPtr!=IntPtr.Zero)
        {
            seen.Add(physPtr);
            return new Collider(physPtr);
        }
        return collider;
    }
    internal List<Shape> Read(Vehicle vehicle)
    {
        var result=new List<Shape>();var seen=new HashSet<IntPtr>();
        foreach(var value in bindings(vehicle))
        {
            var logical=(Transform)source.GetValue(value)!;
            bool fittedSheet=mudguardMesh?.GetValue(value) is string;
            var rigid=(Transform)anchor.GetValue(frame.GetValue(value)!)!;
            foreach(var collider in (IEnumerable<Collider>)shapes.GetValue(value)!)
            {
                if(collider==null||!seen.Add(collider.Pointer)||!Eligible(collider,vehicle))continue;
                var t=collider.transform;
                var display=ResolveTrack(collider,seen);
                // SU corner sheets are individually parented to their random detail.
                // Renderer-only hiding disables the query child, leaving the model
                // transform active. Use that child for signature, picking and drawing.
                if(fittedSheet)result.Add(new(display,t,rigid,Matrix4x4.identity));
                else result.Add(new(display,logical,rigid,Matrix4x4.TRS(t.localPosition,t.localRotation,t.localScale)));
            }
        }
        var axes=new HashSet<IntPtr>();
        foreach(var turret in vehicle.GetComponentsInChildren<Turret>(true))
        {
            if(turret.xAxis!=null)axes.Add(turret.xAxis.transform.Pointer);
            if(turret.yAxis!=null)axes.Add(turret.yAxis.transform.Pointer);
        }
        foreach(var collider in vehicle.GetComponentsInChildren<Collider>(true))
        {
            if(collider==null||!seen.Add(collider.Pointer)||!Eligible(collider,vehicle))continue;
            var t=collider.transform;
            var display=ResolveTrack(collider,seen);
            Transform rigid=vehicle.transform;
            for(Transform? p=t;p!=null&&p.Pointer!=vehicle.transform.Pointer;p=p.parent)
            {
                // Hatches/animated model nodes retain their own live pose.
                if(axes.Contains(p.Pointer)||p.name.Contains("hatch",StringComparison.OrdinalIgnoreCase)||p.name.Contains("lid",StringComparison.OrdinalIgnoreCase)
                    ||p.name is "GunPivot" or "Barrel"||p.GetComponent<Animator>()!=null||p.GetComponent<Animation>()!=null)
                {rigid=p;break;}
            }
            result.Add(new(display,t,rigid,Matrix4x4.identity));
        }
        return result;
    }
}
