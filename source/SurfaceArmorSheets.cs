using System.Text.Json;
using UnityEngine;

namespace ERRFO;

internal static partial class GroundArmorGeometry
{
    private const string SurfaceHatchFallback="Surface commander hatch fallback";
    private static Dictionary<string,Piece>? surfaceHatches;
    private static Dictionary<string,Piece[]>? surfaceHatchHardware;
    private static Dictionary<string,Piece[]>? lateStuartMounts;
    private static Dictionary<string,Piece[]> LateStuartMounts()
    {
        if(lateStuartMounts!=null)return lateStuartMounts;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.M5RoofMountGeometry.json")
            ??throw new InvalidDataException("Missing late Stuart moving mount surfaces");
        return lateStuartMounts=JsonSerializer.Deserialize<Dictionary<string,Piece[]>>(stream)
            ??throw new InvalidDataException("Invalid late Stuart moving mount surfaces");
    }
    internal static void WarmLateStuartMounts()
    {
        foreach(var entry in LateStuartMounts())foreach(var p in entry.Value)
            Geometry(p,"M5A1 1944 moving mount "+entry.Key,warm:true,surface:true);
    }
    internal static void LateStuartMount(Vehicle vehicle,GameObject owner,string id)
    {
        foreach(var p in LateStuartMounts()[id])
        {
            var collider=RoofMeshCache.AddCollisionWithFilter(owner,Geometry(p,"M5A1 1944 moving mount "+id,surface:true),null,null);
            GroundArmorQueryBatch.RegisterCollider(vehicle,collider);
        }
    }
    private static Dictionary<string,Piece> SurfaceHatches()
    {
        if(surfaceHatches!=null)return surfaceHatches;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.SurfaceArmorHatches.json")
            ??throw new InvalidDataException("Missing surface hatch geometry");
        return surfaceHatches=JsonSerializer.Deserialize<Dictionary<string,Piece>>(stream)
            ??throw new InvalidDataException("Invalid surface hatch geometry");
    }
    private static Dictionary<string,Piece[]> SurfaceHatchHardware()
    {
        if(surfaceHatchHardware!=null)return surfaceHatchHardware;
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.SurfaceArmorHatchHardware.json")
            ??throw new InvalidDataException("Missing moving hatch hardware");
        return surfaceHatchHardware=JsonSerializer.Deserialize<Dictionary<string,Piece[]>>(stream)
            ??throw new InvalidDataException("Invalid moving hatch hardware");
    }
    private static Matrix4x4 SurfaceSourceRelative(Transform parent,Transform source)
    {
        var relative=Matrix4x4.identity;
        // Local transforms avoid cancellation at distant map coordinates.
        for(int depth=0;depth<16;depth++)
        {
            if(source.Pointer==parent.Pointer)return relative;
            relative=MotionFrameMath.Multiply(Matrix4x4.TRS(source.localPosition,source.localRotation,source.localScale),relative);
            source=source.parent??throw new InvalidDataException("Surface source is outside its armor frame");
        }
        throw new InvalidDataException("Surface source hierarchy is too deep");
    }
    private static void ValidateSurfaceScope(Layout layout)
    {
        if(!layout.ops.Any(o=>o.surface))return;
        string root=GroundWeaponPolicy.Normalize(layout.root);
        // Keep the weapon, feed and mount in one preflight/rollback transaction.
        // A changed model or missing layer hooks must retain the original query.
        if(ArtilleryDamagePolicy.Protected(layout.root))
        {
            if(!layout.preflight||layout.fallback.Length!=0||layout.ops.Length is <1 or >MaxAddedCollidersPerVehicle||
                layout.ops[0].layer||!layout.ops[0].guards.Any(g=>!g.visual&&g.remove)||
                !layout.ops[0].guards.Any(g=>g.visual&&!g.remove)||
                layout.ops.Any(o=>!o.surface||o.reuse||o.boxes.Length!=0||o.hollow||o.trigger||o.contact||
                    o.pieces.Length!=1||!o.inheritRules||o.rulesPath==null||o.IsAccessory||
                    o.volume!=""||o.preserveNativeRules||
                    o.layer!=o.id.StartsWith("Front shield ",StringComparison.Ordinal)||
                    o.armor!=(o.id.StartsWith("Shield ",StringComparison.Ordinal)?6f:4f)))
                throw new InvalidDataException("Fixed artillery layout: "+layout.root);
            return;
        }
        if(ArmorThicknessPolicy.FixedGuns.Contains(layout.root))
        {
            if(!layout.preflight||layout.fallback.Length!=0||layout.ops.Length is <2 or >MaxAddedCollidersPerVehicle||
                !layout.ops.Any(o=>o.layer)||layout.ops[0].layer||
                !layout.ops[0].guards.Any(g=>!g.visual&&g.remove)||
                !layout.ops[0].guards.Any(g=>g.visual&&!g.remove)||
                layout.ops.Any(o=>!o.surface||o.reuse||o.boxes.Length!=0||o.hollow||o.trigger||o.contact||
                    o.pieces.Length!=1||o.armor!=2f||!o.inheritRules||o.rulesPath==null||o.IsAccessory||
                    o.volume!=""||o.preserveNativeRules))
                throw new InvalidDataException("Single mounted machine gun layout: "+layout.root);
            return;
        }
        if(root=="T3485")
        {
            var allowed=new Dictionary<string,(string Path,float Mm)>{
                ["casting"]=("Turret/AxisY/t34_1944_turret",75),["mantlet"]=("Turret/AxisY/AxisX",75),
                ["cupola"]=("Turret/AxisY/t34_1944_turret",75),["roof"]=("Turret/AxisY/t34_1944_turret",20),
                ["collar"]=("Turret/AxisY/t34_1944_turret",30),["hull_mg"]=("FrontMG/pivot",60),
                ["driver"]=("t34_1944_hull",75),["hull45"]=("t34_1944_hull",45),["hull20"]=("t34_1944_hull",20)};
            bool Deck(Op o)=>o.id=="Engine deck and louvers"&&o.volume==""&&o.path=="t34_1944_hull"&&
                o.armor==20&&!o.layer&&o.inheritRules&&o.rulesPath=="aroundArmor";
            if(!layout.preflight||layout.fallback.Length!=0||layout.ops.Count(Deck)!=1||
                layout.ops.Where(o=>!Deck(o)).Select(o=>o.volume).Distinct().Count()!=allowed.Count||
                layout.ops.Any(o=>!o.surface||o.reuse||o.boxes.Length!=0||o.pieces.Length!=1||
                    !Deck(o)&&(!allowed.TryGetValue(o.volume,out var spec)||spec.Path!=o.path||spec.Mm!=o.armor)))
                throw new InvalidDataException("T34 exact steel/surface scope");
            return;
        }
        if((root is not ("M4A375SHERMAN" or "M5A11944STUART")&&!USArmorSurfaceScope.Matches(root,layout.ops.Length)&&!SovietArmorSurfaceScope.Matches(root,layout.ops.Length)&&!GermanArmorSurfaceScope.Matches(root,layout.ops.Length))||!layout.preflight||layout.fallback.Length!=0||
            layout.ops.Any(o=>!o.surface||o.reuse||o.boxes.Length!=0||o.hollow||o.trigger||o.contact||o.pieces.Length!=1))
            throw new InvalidDataException("Surface armor scope: "+layout.root);
    }
    internal static bool SurfaceApplied(Vehicle vehicle)
        =>Load(LayoutRoot(vehicle)).TryGetValue(GroundWeaponPolicy.Normalize(LayoutRoot(vehicle)),out var layout)
          &&layout.ops.Any(o=>o.surface)&&HasApplied(vehicle);
    internal static IEnumerable<string> SurfaceNativePaths(Vehicle vehicle)
    {
        if(!Load(LayoutRoot(vehicle)).TryGetValue(GroundWeaponPolicy.Normalize(LayoutRoot(vehicle)),out var layout))yield break;
        foreach(string path in layout.ops.Where(o=>o.surface).SelectMany(o=>o.guards.Where(g=>!g.visual&&g.remove)
            .Select(g=>g.path??o.path)).Distinct())yield return path;
    }
    internal static IEnumerable<Transform> SurfaceNativeFrames(Vehicle vehicle)
    {
        foreach(string path in SurfaceNativePaths(vehicle))yield return Find(vehicle.transform,path);
    }
    private static void WarmSurfaceHatches(string root)
    {
        string? resource=USArmorSurfaceScope.Hatch(root)??(root=="M4A375SHERMAN"?"Turret8":null);
        if(resource==null)return;
        foreach(string side in new[]{"/left","/right"})
        {
            if(SurfaceHatches().TryGetValue(resource+side,out var piece))Geometry(piece,"Surface hatch/"+resource+side,true,true);
            if(SurfaceHatchHardware().TryGetValue(resource+side,out var hardware))
                foreach(var p in hardware)Geometry(p,"Surface hatch hardware/"+resource+side,true,true);
        }
    }
    internal static Mesh DshkLidSurface(int side)
    {
        string key=side switch {0=>"DShK/left",1=>"DShK/right",2=>"DShK/seat",
            _=>throw new ArgumentOutOfRangeException(nameof(side))};
        return Geometry(SurfaceHatches()[key],key,surface:true);
    }
    internal static VehicleDamagablePart? SurfaceLidArmor(Vehicle vehicle,Transform leaf,string resource,int side)
    {
        if(!SurfaceApplied(vehicle))return null;
        string key=resource+(side==0?"/left":"/right");
        if(!SurfaceHatches().TryGetValue(key,out var geometry))throw new InvalidDataException("Missing surface lid: "+key);
        var parent=GroundArmorQueryBatch.Parent(vehicle,leaf);
        var obj=M4SplitHatch.Child(Prefix+"Surface moving hatch "+side,parent);
        obj.SetActive(false);
        try
        {
            var part=RoofGunArmor.Armor(vehicle,obj,25.4f,false);
            ArmorViewerQueries.Register(vehicle,part,false,false);
            var collider=RoofMeshCache.AddCollisionWithFilter(obj,Geometry(geometry,"M4A3 75 Sherman/"+key,surface:true),null,null);
            GroundArmorQueryBatch.RegisterCollider(vehicle,collider);
            if(!SurfaceHatchHardware().TryGetValue(key,out var hardware)||hardware.Length>8)
                throw new InvalidDataException("Moving hatch hardware scope: "+key);
            if(hardware.Length>0)
            {
                var detail=M4SplitHatch.Child("Exterior hatch handle",obj.transform);
                var fitting=RoofGunArmor.Armor(vehicle,detail,1,true);
                GroundLayeredArmor.Add(vehicle,fitting);ArmorViewerQueries.Register(vehicle,fitting,true,false);
                foreach(var p in hardware)
                {
                    var c=RoofMeshCache.AddCollisionWithFilter(detail,Geometry(p,"Hatch handle/"+key,surface:true),null,null);
                    GroundArmorQueryBatch.RegisterCollider(vehicle,c);
                }
            }
            obj.SetActive(true);
            return part;
        }
        catch{DiscardHatchSurface(vehicle,obj);throw;}
    }
    internal static void DiscardHatchSurface(Vehicle vehicle,GameObject obj)
    {
        obj.SetActive(false);
        foreach(var collider in obj.GetComponentsInChildren<Collider>(true))
        {collider.enabled=false;GroundArmorQueryBatch.RemoveCollider(vehicle,collider);}
        foreach(var part in obj.GetComponentsInChildren<VehicleDamagablePart>(true))
        {ArmorViewerQueries.Remove(part);GroundLayeredArmor.RemovePart(vehicle,part);RoofGunArmor.RemovePart(vehicle,part);}
        UnityEngine.Object.Destroy(obj);
    }
    internal static void RetireSurfaceHatchFallback(Vehicle vehicle,Transform turret)
    {
        if(!SurfaceApplied(vehicle))return;
        var layout=Load(LayoutRoot(vehicle))[GroundWeaponPolicy.Normalize(LayoutRoot(vehicle))];
        var retired=new List<Transform>();
        foreach(var op in layout.ops)
        {
            if(!op.hatchReplaced&&op.id!=SurfaceHatchFallback)continue;
            var frame=Find(vehicle.transform,op.path);var marker=Marker(frame,Tag(op));
            if(marker==null)throw new InvalidDataException("Missing retired hatch surface: "+op.id);
            retired.Add(marker);
        }
        foreach(var marker in retired)
        {
            foreach(var collider in marker.GetComponents<Collider>())collider.enabled=false;
            marker.gameObject.SetActive(false);
        }
    }

    private sealed class RingSurfaceData
    {
        public string name{get;set;}="";
        public int count{get;set;}
        public Piece[] raised{get;set;}=Array.Empty<Piece>();
        public Piece[] rim{get;set;}=Array.Empty<Piece>();
        public Piece[] support{get;set;}=Array.Empty<Piece>();
    }
    private static RingSurfaceData? ringSurface;
    internal static GameObject? SurfaceRingArmor(Vehicle vehicle,Transform source,bool loader,VehicleDamagablePart? original)
    {
        if(!SurfaceApplied(vehicle))return null;
        if(ringSurface==null)
        {
            using var file=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.M4RingSurfaceGeometry.json")
                ??throw new InvalidDataException("Missing actual M4 ring surfaces");
            var data=JsonSerializer.Deserialize<RingSurfaceData>(file)??throw new InvalidDataException("Empty M4 ring surfaces");
            if(data.rim.Length==0||data.raised.Length!=1||Math.Max(data.rim.Length,data.raised.Length)+data.support.Length>9)throw new InvalidDataException("M4 actual ring surface budget");
            ringSurface=data;
        }
        var mesh=source.GetComponent<MeshFilter>()?.sharedMesh;
        if(mesh==null||mesh.name!=ringSurface.name||mesh.vertexCount!=ringSurface.count)
            throw new InvalidDataException("Actual Scott ring renderer changed");
        var parent=GroundArmorQueryBatch.Parent(vehicle,source);
        const string name="ERRFO actual split-hatch armored ring";
        if(parent.Find(name)!=null)throw new InvalidDataException("Duplicate split-hatch ring installation");
        var group=M4SplitHatch.Child(name,parent);group.SetActive(false);
        try
        {
            void Make(string label,Piece[] pieces,float mm,bool exterior)
            {
                var obj=M4SplitHatch.Child(label,group.transform);
                var part=RoofGunArmor.Armor(vehicle,obj,mm,exterior);
                if(!exterior&&original!=null)RoofGunArmor.CopyImpactRules(part,original);
                if(exterior)GroundLayeredArmor.Add(vehicle,part);
                foreach(var p in pieces)
                {
                    var c=RoofMeshCache.AddCollisionWithFilter(obj,Geometry(p,label,surface:true),null,null);
                    GroundArmorQueryBatch.RegisterCollider(vehicle,c);
                }
                ArmorViewerQueries.Register(vehicle,part,exterior,false);
            }
            // The fixed collar owns the steel below the split lid.
            // Only the raised lip of the rotating bearing is exposed.
            var layout=Load(LayoutRoot(vehicle))[GroundWeaponPolicy.Normalize(LayoutRoot(vehicle))];
            bool authoredCylinder=layout.ops.Any(o=>loader
                ?o.id is "Loader fixed split-hatch collar" or "Loader split hatch outer wall"
                :o.id.StartsWith("Commander simple cylinder wall",StringComparison.Ordinal));
            if(authoredCylinder)Make("Raised split hatch rim",ringSurface.raised,1,true);
            else Make("Armored hatch rim",ringSurface.rim,loader?25.4f:50.8f,false);
            if(ringSurface.support.Length>0)Make("Exterior gun bearing",ringSurface.support,25,true);
            group.SetActive(true);
            return group;
        }
        catch{DiscardHatchSurface(vehicle,group);throw;}
    }
}
