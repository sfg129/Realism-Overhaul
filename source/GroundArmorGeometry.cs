using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Text.Json;
using UnityEngine;
namespace ERRFO;

// Bounded, offline-built query geometry. Surface layouts use exterior sheets
// on kinematic frames; native vehicle contact shapes remain separate.
internal static partial class GroundArmorGeometry
{
    internal const string LayerPrefix="ERRFO spaced plate ";
    internal const string HollowPrefix=LayerPrefix+"hollow ";
    internal const string Prefix="ERRFO armor geometry ";
    internal static Transform? CupolaLid(Transform turret)
    {
        // Surface layouts bind to the visible turret mesh or its query frame.
        // Disable the stationary fallback only once the moving lid is ready.
        var direct=Marker(turret,Prefix+"cupola lid")??Marker(turret,Prefix+"III cupola lid")??
            Marker(turret,Prefix+"IV cupola lid");
        if(direct!=null)return direct;
        if(turret.Find("Pz_III_E_Turret") is {} iii)return Marker(iii,Prefix+"III cupola lid");
        if(turret.Find("pz.4_c_turret") is {} iv)return Marker(iv,Prefix+"IV cupola lid");
        return null;
    }
    private const int MaxCollidersPerRepair=9;
    private const int MaxAddedCollidersPerVehicle=29;
    // Camouflage accessories have a separate, bounded query-only budget.
    private const int MaxAccessoriesPerVehicle=14;
    private const int MaxExteriorCollidersPerVehicle=80;
    private const int MaxBowCollidersPerVehicle=9;
    private const int MaxGunCollidersPerVehicle=9;
    private sealed class Piece {public string key{get;set;}="";public float[][] v{get;set;}=Array.Empty<float[]>();public int[][] t{get;set;}=Array.Empty<int[]>();internal Mesh? Mesh;internal bool SurfaceCached;}
    private sealed class Box
    {
        public float[] c{get;set;}=Array.Empty<float>();public float[] s{get;set;}=Array.Empty<float>();
        // Index of an existing guarded BoxCollider to reshape in place.
        public int native{get;set;}=-1;
    }
    private sealed class Guard
    {
        public string? path{get;set;}
        public string mesh{get;set;}="";public int vertices{get;set;}
        // Audited import variants with the same visible positions/triangles,
        // but fewer duplicated seam vertices. Never accept arbitrary counts.
        public int[] alternateVertices{get;set;}=Array.Empty<int>();
        public Box? box{get;set;}public bool remove{get;set;}=true;
        public float[]? center{get;set;}public float radius{get;set;}
        public int capsuleAxis{get;set;}=-1;public float capsuleHeight{get;set;}
        public bool visual{get;set;}
        public bool skinned{get;set;}
        // Explicitly omitted non-structural sources (antennae/soft props) must
        // not return as native vehicle contact copies when their query retires.
        public bool noContact{get;set;}
        // Optional cold contract for meshes containing unassigned submeshes.
        // Never infer armor activity from camera-dependent Renderer visibility.
        public int subMeshes{get;set;}public int materialSlots{get;set;}
        public float[]? relative{get;set;}
    }
    private sealed class Op
    {
        public string id{get;set;}="";public string path{get;set;}="";
        // Split faces can live under a visual sibling of the old damage owner.
        public string? rulesPath{get;set;}
        // A damageable outer shell can require one specific moving front wall.
        // These paths are fixed embedded geometry, resolved only at spawn.
        public string? backingPath{get;set;}public string? backingAxis{get;set;}
        public string? overlapGroup{get;set;}public string? overlapAxis{get;set;}
        public bool overlapEntryOnly{get;set;}
        public int overlapRole{get;set;}public bool overlapFrontOnly{get;set;}
        public string? overlapEntity{get;set;}public float overlapCoordinateScale{get;set;}=1;
        public float[] overlapEntryDirection{get;set;}=Array.Empty<float>();
        public string? damageRegionPath{get;set;}
        public string? damageAssembly{get;set;}
        public string? mechanism{get;set;}
        public float[][] deckPorts{get;set;}=Array.Empty<float[]>();
        public float[][] damageRegion{get;set;}=Array.Empty<float[]>();
        public float armor{get;set;}=-1;public bool layer{get;set;}public bool reuse{get;set;}
        public bool displayArmor{get;set;}
        public bool stowage{get;set;}public bool hollow{get;set;}public bool optional{get;set;}
        internal bool IsAccessory=>stowage||optional;
        public bool contact{get;set;}
        public bool surface{get;set;}
        // Optional native details can be parented directly to their real source
        // until their visibility/pose lifecycle is safely mirrored by a frame.
        public bool sourceHierarchy{get;set;}
        public string volume{get;set;}="";
        public bool fixedSurface{get;set;}
        public float maxEffective{get;set;}=-1;
        public bool noRicochet{get;set;}
        public bool trigger{get;set;}public bool inheritRules{get;set;}
        public bool metalImpact{get;set;}
        // Collision-only rebuilds copy the effective, policy-adjusted native
        // owner at spawn. Serialized export values must not reset its rules.
        public bool preserveNativeRules{get;set;}
        public bool windowGlass{get;set;}
        internal float NativeThickness(VehicleDamagablePart source)=>windowGlass?0f:source.armorThickness;
        public bool hatchReplaced{get;set;}
        public Guard[] guards{get;set;}=Array.Empty<Guard>();
        public Piece[] pieces{get;set;}=Array.Empty<Piece>();public Box[] boxes{get;set;}=Array.Empty<Box>();
        internal bool? Indexable;
    }
    private sealed class Layout
    {
        public string root{get;set;}="";
        public bool preflight{get;set;}
        public Op[] ops{get;set;}=Array.Empty<Op>();
        public Op[] fallback{get;set;}=Array.Empty<Op>();
        public GroundMechanismEntry.Region[] mechanismRegions{get;set;}=Array.Empty<GroundMechanismEntry.Region>();
        internal Plan? Compiled;
        internal Layout? Legacy,LegacyWithoutLayers;
        internal bool Warmed;
        internal bool OverlapValidated;
        internal OverlapBinding[]? Overlaps;
    }
    private sealed record OverlapBinding(Op Op,LayoutPath Parent,LayoutPath Axis,string Mark);
    private readonly record struct PathStep(string Name,int? Ordinal);
    private sealed record LayoutPath(string Text,PathStep[]? Steps);
    private sealed record PlannedOp(Op Data,int Parent,int Rules,int Backing,int Axis,int Region,int[] GuardPaths,string Mark,string MeshName);
    private sealed record Plan(LayoutPath[] Paths,PlannedOp[] Operations,bool NeedsLayeredArmor);
    private readonly record struct Prepared(Collider?[] Guards,VehicleDamagablePart? Rules);
    private sealed record StagedLayout(Plan Plan,InstanceLookup Lookup,Prepared[] Rows);

    private sealed class InstanceLookup
    {
        private readonly Transform root;
        private readonly LayoutPath[] paths;
        private readonly Node?[] nodes;
        internal InstanceLookup(Transform root,LayoutPath[] paths)
        {this.root=root;this.paths=paths;nodes=new Node?[paths.Length];}
        internal Node At(int index)=>nodes[index]??=new Node(Resolve(root,paths[index]));
    }
    private sealed class Node
    {
        private Il2CppArrayBase<Collider>? colliders;
        private MeshFilter? filter;
        private Mesh? mesh;
        private VehicleDamagablePart? part,inherited;
        private bool readFilter,readMesh,readPart,readInherited;
        internal readonly Transform Transform;
        internal Node(Transform transform)=>Transform=transform;
        internal Il2CppArrayBase<Collider> Colliders =>
            colliders??=Transform.GetComponents<Collider>();
        internal MeshFilter? Filter
        {
            get
            {
                if(!readFilter){filter=Transform.GetComponent<MeshFilter>();readFilter=true;}
                return filter;
            }
        }
        internal Mesh? Mesh
        {
            get
            {
                if(!readMesh){mesh=Filter?.sharedMesh;readMesh=true;}
                return mesh;
            }
        }
        internal VehicleDamagablePart? Part
        {
            get
            {
                if(!readPart){part=Transform.GetComponent<VehicleDamagablePart>();readPart=true;}
                return part;
            }
        }
        internal VehicleDamagablePart? Inherited
        {
            get
            {
                if(!readInherited){inherited=Transform.GetComponentInParent<VehicleDamagablePart>();readInherited=true;}
                return inherited;
            }
        }
        internal void InvalidateColliders()=>colliders=null;
    }
    private static Dictionary<string,Layout>? layouts;
    private static Dictionary<string,Layout>? externalDrums;
    private static Dictionary<string,Layout>? exterior;
    private static readonly Dictionary<string,Mesh> shared=new();
    private static readonly HashSet<string> loadedMain=new(StringComparer.Ordinal);
    private static Dictionary<string,Layout> Load(string root)
    {
        layouts??=new(StringComparer.Ordinal);string key=GroundWeaponPolicy.Normalize(root);
        if(loadedMain.Contains(key))return layouts;
        var rows=LoadOne(key);foreach(var row in rows)layouts.Add(row.Key,row.Value);
        loadedMain.Add(key);return layouts;
    }
    // Explicit offline inspection only. Runtime entry points always pass a root.
    private static Dictionary<string,Layout> Load()
    {
        foreach(var root in MainRoots())Load(root);
        return layouts??=new(StringComparer.Ordinal);
    }
    private static IEnumerable<string> MainRoots()=>new[]{"GroundArmorGeometry","BowMGArmorGeometry","SurfaceArmorGeometry","T34VolumeLayout","USSurfaceArmorGeometry","SovietSurfaceArmorGeometry","USAdditionalSurfaceArmorGeometry","BritishSurfaceArmorGeometry","JapaneseSurfaceArmorGeometry","FrenchSurfaceArmorGeometry","ItHuSurfaceArmorGeometry","GermanSurfaceArmorGeometry","AmericanArmorGeometry","AmericanArmorGroups","GunArmorGeometry"}
        .SelectMany(VehicleGeometryStore.Roots).Distinct(StringComparer.Ordinal);
    private static Dictionary<string,Layout> LoadOne(string key)=>LoadMainEdition(key,false);
    private static Dictionary<string,Layout> LoadMainEdition(string key,bool revised)
    {
        var rows=VehicleGeometryStore.Read<Layout>("GroundArmorGeometry",key);
        // Fixed, offline-built port details share the hull's preflight, cached
        // meshes and warm-up. They never become vehicle contact colliders.
        var bowRows=VehicleGeometryStore.Read<Layout>("BowMGArmorGeometry",key);
        var bow=bowRows.ToDictionary(l=>GroundWeaponPolicy.Normalize(l.root));
        var surfaces=VehicleGeometryStore.Read<Layout>("SurfaceArmorGeometry",key).Concat(VehicleGeometryStore.Read<Layout>("T34VolumeLayout",key))
            .Concat(VehicleGeometryStore.Read<Layout>("USSurfaceArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("SovietSurfaceArmorGeometry",key))
            .Concat(VehicleGeometryStore.Read<Layout>(revised?"M45UpdatedArmorGeometry":"USAdditionalSurfaceArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("BritishSurfaceArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("JapaneseSurfaceArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("FrenchSurfaceArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("ItHuSurfaceArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("GermanSurfaceArmorGeometry",key)).GroupBy(l=>GroundWeaponPolicy.Normalize(l.root)).ToDictionary(g=>g.Key,g=>g.Last());
        var accepted=new Dictionary<string,Layout>();
        var originals=rows.Concat(VehicleGeometryStore.Read<Layout>("AmericanArmorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("AmericanArmorGroups",key)).ToArray();
        foreach(var original in originals.Concat(surfaces.Values.Where(r=>!originals.Any(o=>GroundWeaponPolicy.Normalize(o.root)==GroundWeaponPolicy.Normalize(r.root)))))
        {
            var l=surfaces.TryGetValue(GroundWeaponPolicy.Normalize(original.root),out var replacement)?replacement:original;
            if(l.root!="T34-85"&&l.ops.Any(o=>o.surface)&&l.ops.Any(o=>!o.surface||o.reuse||o.boxes.Length!=0||o.pieces.Length!=1))
                throw new InvalidDataException("Invalid exterior surface layout: "+l.root);
            ValidateSurfaceScope(l);
            if(l.ops.Any(o=>o.preserveNativeRules)&&(!(USArmorSurfaceScope.PreserveNativeRules(l.root)||GermanArmorSurfaceScope.PreserveNativeRules(l.root))||
                l.ops.Any(o=>o.mechanism is "cannon" or "machinegun"?o.preserveNativeRules:o.preserveNativeRules==false||o.layer||o.reuse||o.rulesPath==null||!o.inheritRules)))
                throw new InvalidDataException("Invalid collision-only native rules contract: "+l.root);
            if(l.ops.Any(o=>o.pieces.Length+o.boxes.Length>MaxCollidersPerRepair||o.hollow&&!o.stowage||
                            o.IsAccessory&&(!o.layer||o.reuse||o.pieces.Length==0||
                                        o.hollow&&o.pieces.Length!=1||o.boxes.Length!=0||
                                        o.guards.Any(g=>!g.visual)))||
                l.ops.Where(o=>!o.IsAccessory).Sum(o=>o.pieces.Length+o.boxes.Count(b=>b.native<0))>MaxAddedCollidersPerVehicle||
                l.ops.Where(o=>o.IsAccessory).Sum(o=>o.pieces.Length)>MaxAccessoriesPerVehicle)
            {
                Compatibility.Error("GroundArmorGeometry",l.root,
                    new InvalidDataException("Armor collision layout exceeds the per-vehicle limit; retaining stock collision."));
                continue;
            }
            if(!GermanArmorSurfaceScope.Contains(l.root)&&bow.TryGetValue(GroundWeaponPolicy.Normalize(l.root),out var port))
            {
                if(port.ops.Any(o=>o.reuse||o.IsAccessory||o.boxes.Length!=0||o.pieces.Length==0||
                                   o.pieces.Length>MaxCollidersPerRepair)||
                   port.ops.Sum(o=>o.pieces.Length)>MaxBowCollidersPerVehicle||
                   l.ops.Select(o=>o.id).Intersect(port.ops.Select(o=>o.id)).Any())
                {
                    Compatibility.Error("GroundArmorGeometry.bow",l.root,
                        new InvalidDataException("Invalid hull machine-gun armor layout."));
                    continue;
                }
                // These two surface rebuilds already contain the real gun/MG
                // ports; don't place the old broad repair shapes over them.
                if(l.root is not("T34-85" or "M5A1 1944 Stuart")&&!USArmorSurfaceScope.Contains(l.root)&&!SovietArmorSurfaceScope.Contains(l.root)&&!GermanArmorSurfaceScope.Contains(l.root))l.ops=l.ops.Concat(port.ops).ToArray();
                l.preflight=true;
            }
            accepted.Add(GroundWeaponPolicy.Normalize(l.root),l);
        }
        var gunRows=VehicleGeometryStore.Read<Layout>("GunArmorGeometry",key);
        foreach(var gun in gunRows)
        {
            string gunKey=GroundWeaponPolicy.Normalize(gun.root);
            // Full fixed mounts already include the moving barrel and breech.
            if(accepted.TryGetValue(gunKey,out var fieldGun)&&ArtilleryDamagePolicy.Protected(fieldGun.root)
                &&fieldGun.preflight&&fieldGun.ops.Any(o=>o.surface))continue;
            if(gun.ops.Length==0||gun.ops.Any(o=>o.reuse||o.IsAccessory||o.boxes.Length!=0||
                    o.pieces.Length==0||o.pieces.Length>MaxCollidersPerRepair)||
               gun.ops.Sum(o=>o.pieces.Length)>MaxGunCollidersPerVehicle)
            {
                Compatibility.Error("GroundArmorGeometry.gun",gun.root,
                    new InvalidDataException("Invalid gun armor layout."));
                continue;
            }
            if(accepted.TryGetValue(gunKey,out var hull))
            {
                if(USArmorSurfaceScope.Contains(hull.root)||GermanArmorSurfaceScope.Contains(hull.root))continue; // Actual gun-tube sheets are part of its preflight.
                if(hull.ops.Select(o=>o.id).Intersect(gun.ops.Select(o=>o.id)).Any())
                    throw new InvalidDataException("Duplicate gun armor operation: "+gun.root);
                hull.ops=hull.ops.Concat(gun.ops).ToArray();
                hull.preflight=true;
            }
            else
            {
                // Standalone artillery and otherwise unmodified carriers use
                // the same cached, query-only path as rebuilt tank armor.
                gun.preflight=true;
                accepted.Add(gunKey,gun);
            }
        }
        return accepted;
    }
    private static Vector3 V(float[] p)=>new(p[0],p[1],p[2]);
    private static string Tag(Op op)=>(op.hollow?HollowPrefix:op.layer?LayerPrefix:Prefix)+op.id;
    internal static Transform? DirectMarker(Transform parent,string name)
    {
        if(name is Prefix+GermanRoofHatch.PlateId or LayerPrefix+GermanRoofHatch.FittingId)
            return GermanRoofHatch.FindCarrier(parent)?.Find(name)??parent.Find(name);
        if(!name.Contains('/'))return parent.Find(name);
        // Authored labels contain literal slashes (component/chunk labels).
        // Transform.Find parses those as hierarchy separators, not names.
        for(int i=0;i<parent.childCount;i++)
        {var child=parent.GetChild(i);if(child.name==name)return child;}
        return null;
    }
    internal static Transform? Marker(Transform parent,string name)=>DirectMarker(parent,name)??VehicleMotionFrames.Find(parent,name)??
        (parent.Find(GroundArmorQueryBatch.RootName) is {} view?DirectMarker(view,name):null);
    // Generated armor may live in a kinematic query frame. Keep original
    // layout paths valid for backing plates, stowage and debris supports.
    internal static Transform? FindMarker(Transform root,string path)
    {
        var direct=root.Find(path);if(direct!=null)return direct;
        Transform? current=root;
        foreach(string step in path.Split('/'))
        {
            if(current==null)return null;
            current=step.StartsWith("ERRFO ",StringComparison.Ordinal)?Marker(current,step):current.Find(step);
        }
        return current;
    }
    private static bool Batch(PlannedOp op)=>!op.Data.surface&&GroundArmorQueryBatch.Ready&&GroundArmorQueryBatch.Target(op.MeshName)&&op.Data.pieces.Length>1
        &&!op.Data.reuse&&!op.Data.hollow&&!op.Data.trigger&&!op.Data.contact&&op.Data.boxes.Length==0
        &&!op.Data.id.Contains("lid",StringComparison.OrdinalIgnoreCase)&&!op.Data.id.Contains("hatch",StringComparison.OrdinalIgnoreCase)
        &&(op.Data.Indexable??=GroundArmorQueryGeometry.CanIndex(op.MeshName,op.Data.pieces.Select(p=>(p.v,p.t)).ToArray()));
    private static Mesh BatchMesh(PlannedOp op)=>GroundArmorQueryBatch.Mesh(op.MeshName,
        op.Data.pieces.Select(p=>(p.v,p.t)).ToArray());
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Plan BuildPlan(Layout layout)
    {
        var indices=new Dictionary<string,int>(StringComparer.Ordinal);
        var paths=new List<LayoutPath>();
        int Slot(string path)
        {
            if(indices.TryGetValue(path,out int index))return index;
            index=paths.Count;
            indices.Add(path,index);
            paths.Add(CompilePath(path));
            return index;
        }
        var ops=new PlannedOp[layout.ops.Length];
        if(layout.mechanismRegions.Length>16)throw new InvalidDataException("Exposed weapon finite interior region budget");
        foreach(var region in layout.mechanismRegions){Slot(region.path);GroundDamageRegion.Validate(region.planes);}
        var surfaceMarkers=new HashSet<(string,string)>();
        bool needsLayered=false;
        for(int i=0;i<ops.Length;i++)
        {
            var op=layout.ops[i];
            if(op.metalImpact&&(!(layout.root is "Type 2 Tank" or "Type 2 Boat Tank")||
                op.rulesPath!="Turrets/yAxis/Type2_turret"||!op.surface||op.reuse||op.preserveNativeRules))
                throw new InvalidDataException("Unexpected metal impact override: "+op.id);
            if(op.deckPorts.Length!=0)
            {
                if(!op.layer||!op.surface||op.volume!=""||op.mechanism!=null||op.pieces.Length!=1||
                    op.id is not ("Engine outer cover" or "Engine rear grille" or "Engine rear surround" or "Engine side baffles"))
                    throw new InvalidDataException("Invalid engine cover: "+op.id);
                RearDeckGate.Validate(layout.root,op.deckPorts);
            }
            if(op.mechanism!=null&&(op.pieces.Length<1||op.boxes.Length!=0||op.reuse||op.mechanism is not("cannon" or "machinegun" or "armor-entry")||op.preserveNativeRules||!op.surface&&op.mechanism!="cannon"))
                throw new InvalidDataException("Unregistered exposed weapon surface: "+op.id);
            if(op.damageRegion.Length>0||op.damageAssembly!=null)
            {
                bool window=op.id.StartsWith("Driver raised armored shutter",StringComparison.Ordinal)&&
                    (layout.root.StartsWith("Panzer iii",StringComparison.Ordinal)||layout.root.StartsWith("Panzer iv",StringComparison.Ordinal)||
                     GermanArmorSurfaceScope.Contains(layout.root)&&(layout.root.StartsWith("Stug iii",StringComparison.Ordinal)||layout.root=="Stuh 42"))&&
                    op.overlapEntryOnly&&op.overlapGroup=="driver-window-entry"&&op.volume.Length==0;
                bool cannon=op.damageAssembly!=null&&layout.root.StartsWith("Panzer iii",StringComparison.Ordinal)&&
                    op.damageAssembly=="turret"&&GermanArmorSurfaceScope.Volume(layout.root,op.volume)&&op.id.StartsWith("Conditional cannon",StringComparison.Ordinal)&&op.damageRegion.Length==0;
                if(op.layer&&!cannon||op.overlapEntity==null||op.damageRegionPath==null||layout.root!="Marder I"&&!window&&!cannon)
                    throw new InvalidDataException("Unregistered cannon damage-region scope: "+op.id);
                if(op.damageAssembly==null)GroundDamageRegion.Validate(op.damageRegion);
            }
            if(op.windowGlass&&(!op.surface||!op.preserveNativeRules||op.armor!=0||op.layer||op.rulesPath!="aroundArmor"))
                throw new InvalidDataException("Invalid unarmored glass: "+op.id);
            if(op.fixedSurface&&(!op.surface||op.volume.Length==0||op.armor<=0))
                throw new InvalidDataException("Invalid fixed armor / reference-support split: "+op.id);
            if(op.surface&&!surfaceMarkers.Add((op.path,Tag(op))))
                throw new InvalidDataException("Duplicate armor surface marker: "+layout.root+"/"+op.path+"/"+Tag(op));
            bool hexagon=GroundWeaponPolicy.Normalize(layout.root) is "T341943" or "T341943LATE";
            bool hexagonSource=hexagon&&(op.layer&&(op.path is "t34_1940_details1" or "t34_1940_details2" or "t34_1940_details3")||
                !op.layer&&op.path=="Turret/AxisY/AxisX/t34_1940_gun"&&op.id.StartsWith("Moving gun shield",StringComparison.Ordinal));
            bool germanSource=op.layer&&op.inheritRules&&op.rulesPath!=null&&GermanArmorSurfaceScope.Contains(layout.root);
            bool sovietAccessory=op.layer&&op.inheritRules&&op.rulesPath!=null&&
                SovietFitting(layout.root,op.path);
            bool shermanStorage=op.optional&&op.layer&&op.armor==1&&op.inheritRules&&
                layout.root.Contains("Sherman",StringComparison.Ordinal)&&USArmorSurfaceScope.Contains(layout.root)&&
                (op.path is "TurretData/TurretY/british stowage box" or "TurretData/TurretY/stowage v3" or "Hull/stowage v1");
            bool bedfordFrame=op.preserveNativeRules&&op.inheritRules&&!op.layer&&op.rulesPath=="aroundArmor"&&
                (layout.root is "Bedford MW" or "Bedford MW Cover")&&(op.path is "cage_front" or "cage_rear");
            bool britishSource=op.layer&&op.inheritRules&&op.rulesPath!=null&&USArmorSurfaceScope.Contains(layout.root)&&
                (layout.root=="Centaur MK4"&&(op.path is "Centaur_Skirt Variation 1" or "Centaur_Skirt Variation 2" or "Cromwell_Props")||
                (layout.root is "Humber MKII" or "Humber MKIV")&&(op.path is "spare_wheel" or "stowage")||
                (layout.root is "Bren Carrier" or "Bren Carrier 100rnd" or "Bren Carrier Boys" or "Bren Carrier Vickers" or "Bren Carrier Wasp")&&
                (op.path is "Bren_carrier_base/brencarrier_sideskirts_mk1" or "Bren_carrier_base/brencarrier_sideskirts_mk2" or
                 "Bren_carrier_base/brencarrier_accessories8" or "Bren_carrier_base/brencarrier_accessories9")||
                layout.root=="Comet"&&(op.path is "Comet_Skirt_Back_L" or "Comet_Skirt_Back_R" or "Comet_Skirt_Front_L" or "Comet_Skirt_Front_R"));
            // These fittings belong to switchable ER2 meshes. Preserve their source visibility.
            bool fittedAccessory=op.optional&&op.layer&&op.inheritRules&&op.guards.Length==1&&
                op.guards[0].visual&&op.guards[0].path==op.path&&(
                (layout.root is "Turan I" or "Turan I Skirts" or "Turan II" or "Turan II Skirts" or "Turan III" or "Turan III Skirts")&&
                    (op.armor==1||op.armor==5&&op.id.StartsWith("Spare wheel ",StringComparison.Ordinal))&&op.rulesPath=="ER2_Turan1"&&(op.path is "ER2_Turan1/ER2_Turan1_Rand1" or "ER2_Turan1/ER2_Turan1_Rand2" or "ER2_Turan1/ER2_Turan1_Rand3" or "ER2_Turan1/ER2_Turan1_Rand4")||
                (layout.root is "Zrinyi I" or "Zrinyi I Skirts" or "Zrinyi II" or "Zrinyi II Skirts")&&
                    (op.armor==1||op.armor==5&&op.id=="Spare wheel 2"||op.armor==7&&op.id.StartsWith("Carried track links ",StringComparison.Ordinal))&&op.rulesPath=="ER2_Zrinyi"&&(op.path is "ER2_Zrinyi/ER2_Zrinyi_Rand1" or "ER2_Zrinyi/ER2_Zrinyi_Rand2" or "ER2_Zrinyi/ER2_Zrinyi_Rand3" or "ER2_Zrinyi/ER2_Zrinyi_Rand4")||
                op.armor==1&&((layout.root is "T34" or "T34 1940" or "T34 1941" or "T34 1942 STZ" or "T34 1942 OT")&&
                    op.rulesPath=="aroundArmor"&&op.path=="t34_1940_details1"||
                (layout.root is "T34-85" or "T34-85 OT")&&op.rulesPath=="aroundArmor"&&
                    (op.path is "t34_1944_details1" or "t34_1944_details2" or "t34_1944_details3")||
                layout.root.Contains("Sherman",StringComparison.Ordinal)&&USArmorSurfaceScope.Contains(layout.root)&&
                    (op.rulesPath is "Hull" or "hull m4a1" or "hull m4a1.014" or "hull m4a2 erla")&&
                    (op.id=="Rear rack wooden block"&&op.path==op.rulesPath+"/stowage v1"||
                     (op.id=="Front stowage support"||op.id=="Front rack wooden block")&&op.path==op.rulesPath+"/stowage v2")));
            if(op.sourceHierarchy&&(!op.surface||!bedfordFrame&&!britishSource&&!hexagonSource&&!germanSource&&!sovietAccessory&&!shermanStorage&&!fittedAccessory))
                throw new InvalidDataException("Unreviewed native-source armor parent: "+op.id);
            int parent=Slot(op.path);
            var guards=new int[op.guards.Length];
            for(int g=0;g<guards.Length;g++)guards[g]=op.guards[g].path is {} path?Slot(path):parent;
            if((op.backingPath==null)!=(op.backingAxis==null)||op.layer&&op.backingPath!=null)
                throw new InvalidDataException("Invalid conditional backing: "+op.id);
            if(op.overlapEntity!=null)
            {
                if(op.overlapGroup==null||op.overlapAxis==null||op.overlapEntity.Length==0||!op.surface||op.pieces.Length!=1)
                    throw new InvalidDataException("Invalid oriented overlap: "+op.id);
                var p=op.pieces[0];GroundArmorOverlap.Shape(p.key,p.v,p.t,op.overlapCoordinateScale);
                if(op.overlapEntryDirection.Length!=0&&(op.overlapEntryDirection.Length!=3||
                    op.overlapEntryDirection.Any(x=>!float.IsFinite(x))||op.overlapEntryDirection.All(x=>x==0)))
                    throw new InvalidDataException("Invalid overlap closure direction: "+op.id);
            }
            ops[i]=new(op,parent,op.rulesPath is {} rules?Slot(rules):-1,
                op.backingPath is {} backing?Slot(backing):-1,op.backingAxis is {} axis?Slot(axis):-1,
                op.damageRegionPath is {} region?Slot(region):-1,
                guards,Tag(op),layout.root+"/"+op.id);
            needsLayered|=op.layer||op.backingPath!=null||op.overlapGroup!=null;
        }
        return new(paths.ToArray(),ops,needsLayered);
    }
    private static Plan PlanFor(Layout layout)=>layout.Compiled??=BuildPlan(layout);
    private static Layout Legacy(Layout layout,bool layered)=>layered
        ? layout.Legacy??=new Layout{root=layout.root+"/legacy",ops=layout.fallback}
        : layout.LegacyWithoutLayers??=new Layout{root=layout.root+"/legacy",ops=layout.fallback.Where(o=>!o.layer).ToArray()};
    private static Mesh Geometry(Piece p,string name,bool warm=false,bool surface=false)
    {
        if(surface)
        {
            if(p.SurfaceCached&&p.Mesh!=null)return p.Mesh;
            p.Mesh=GroundArmorQueryBatch.SurfaceMesh(name,p.key,p.v,p.t);p.SurfaceCached=true;return p.Mesh;
        }
        if(p.Mesh!=null)
        {
            if(warm)RoofMeshCache.Bake(p.Mesh);
            return p.Mesh;
        }
        string identity=ArmorGeometryIdentity.Key(p.key,p.v,p.t);
        if(shared.TryGetValue(identity,out var prior)&&prior!=null)
        {
            if(warm)RoofMeshCache.Bake(prior);
            p.SurfaceCached=false;return p.Mesh=prior;
        }
        var m=new Mesh{name=Prefix+name,vertices=p.v.Select(V).ToArray(),triangles=p.t.SelectMany(t=>t).ToArray()};
        m.RecalculateBounds();RoofMeshCache.Bake(m);shared[identity]=m;p.SurfaceCached=false;return p.Mesh=m;
    }
    private static readonly HashSet<string> loadedExterior=new(StringComparer.Ordinal),loadedDrums=new(StringComparer.Ordinal);
    private static bool SovietFitting(string root,string path)
    {
        bool shared=root is "SU-85" or "SU-85M" or "SU-100" or "SU-122" or "T34" or "T34 1940" or
            "T34 1941" or "T34 1942 STZ" or "T34 1942 OT" or "T34 1943" or "T34 1943 Late" or "T34-85" or "T34-85 OT";
        if(shared&&path is "t34_1940_skirt_L1" or "t34_1940_skirt_L3" or "t34_1940_skirt_R1" or "t34_1940_skirt_R3")return true;
        return root switch
        {
            "BT5"=>path=="bt5_hull_randomise",
            "T34-85" or "T34-85 OT"=>path is "t34_1944_details1" or "t34_1944_details2" or "t34_1944_details3" or "Turret/AxisY/t34_1944_details_turret",
            "SU-85"=>path is "ER2_SU85_Rand.1" or "ER2_SU85_Rand.2" or "ER2_SU85_Rand.3",
            "SU-85M" or "SU-100"=>path is "ER2_SU100_Rand.1" or "ER2_SU100_Rand.2" or "ER2_SU100_Rand.3",
            "SU-122"=>path is "ER2_SU122_Rand.1" or "ER2_SU122_Rand.2" or "ER2_SU122_Rand.3",
            "SU-76"=>path is "ER2_SU76M_Random" or "ER2_SU76M_Random1" or "ER2_SU76M_Random2" or "ER2_SU76M_Random3" or "ER2_SU76M_Random4",
            "IS-2" or "IS-2 1944" or "IS-2 1944 DSHK"=>path=="ER2_IS2_Rand.001",
            "ISU-122" or "ISU-122 DSHK" or "ISU-122S" or "ISU-122S DSHK" or "ISU-152" or "ISU-152 DSHK"=>path is "ER2_ISU_152_Rand.004" or "ER2_ISU_152_Rand.005" or "ER2_ISU_152_Rand.006" or "ER2_ISU_152_Rand.008" or "ER2_ISU_152_Rand.009",
            _=>shared&&(path is "t34_1940_details1" or "t34_1940_details2" or "t34_1940_details3" or
                "Turret/AxisY/t34_1940_details" or "Turret/AxisY/t34_1940_details3")
        };
    }
    private static Dictionary<string,Layout> LoadExterior(string root)
    {
        exterior??=new(StringComparer.Ordinal);string key=GroundWeaponPolicy.Normalize(root);
        if(loadedExterior.Contains(key))return exterior;
        var rows=LoadExteriorOne(key);foreach(var row in rows)exterior.Add(row.Key,row.Value);
        loadedExterior.Add(key);return exterior;
    }
    private static IEnumerable<string> ExteriorRoots()=>new[]{"ExteriorArmorGeometry","SurfaceExteriorGeometry","USSurfaceExteriorGeometry","SovietSurfaceExteriorGeometry","USAdditionalSurfaceExteriorGeometry","BritishSurfaceExteriorGeometry","JapaneseSurfaceExteriorGeometry","FrenchSurfaceExteriorGeometry","ItHuSurfaceExteriorGeometry","GermanSurfaceExteriorGeometry"}.SelectMany(VehicleGeometryStore.Roots).Distinct(StringComparer.Ordinal);
    private static Dictionary<string,Layout> LoadExterior(){foreach(var root in ExteriorRoots())LoadExterior(root);return exterior??=new(StringComparer.Ordinal);}
    private static Dictionary<string,Layout> LoadExternalDrums(){foreach(var root in VehicleGeometryStore.Roots("ExternalDrumGeometry"))LoadExternalDrums(root);return externalDrums??=new(StringComparer.Ordinal);}
    private static Dictionary<string,Layout> LoadExternalDrums(string root)
    {
        string key=GroundWeaponPolicy.Normalize(root);externalDrums??=new(StringComparer.Ordinal);
        if(loadedDrums.Contains(key))return externalDrums;
        var rows=VehicleGeometryStore.Read<Layout>("ExternalDrumGeometry",key);
        foreach(var row in rows.Where(l=>!SovietArmorSurfaceScope.ReplacesDrums(l.root)&&!GermanArmorSurfaceScope.Contains(l.root)))externalDrums.Add(GroundWeaponPolicy.Normalize(row.root),row);
        loadedDrums.Add(key);return externalDrums;
    }
    private static Dictionary<string,Layout> LoadExteriorOne(string root)=>LoadExteriorEdition(root,false);
    private static Dictionary<string,Layout> LoadExteriorEdition(string root,bool revised)
    {
        string key=GroundWeaponPolicy.Normalize(root);
        var rows=VehicleGeometryStore.Read<Layout>("ExteriorArmorGeometry",key);
        var accepted=new Dictionary<string,Layout>();
        var replacements=VehicleGeometryStore.Read<Layout>("SurfaceExteriorGeometry",key).Concat(VehicleGeometryStore.Read<Layout>("USSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("SovietSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>(revised?"M45UpdatedExteriorGeometry":"USAdditionalSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("BritishSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("JapaneseSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("FrenchSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("ItHuSurfaceExteriorGeometry",key)).Concat(VehicleGeometryStore.Read<Layout>("GermanSurfaceExteriorGeometry",key))
            .GroupBy(l=>GroundWeaponPolicy.Normalize(l.root)).ToDictionary(g=>g.Key,g=>g.Last());
        foreach(var original in rows.Concat(replacements.Values.Where(r=>!rows.Any(o=>o.root==r.root))))
        {
            var layout=replacements.GetValueOrDefault(GroundWeaponPolicy.Normalize(original.root))??original;
            if(layout.ops.Any(o=>o.preserveNativeRules)&&(!(USArmorSurfaceScope.PreserveNativeRules(layout.root)||GermanArmorSurfaceScope.PreserveNativeRules(layout.root))||
                layout.ops.Any(o=>o.preserveNativeRules?(o.layer||o.reuse||o.rulesPath==null||!o.inheritRules):
                    !(o.mechanism is "cannon" or "machinegun"&&o.layer))))
                throw new InvalidDataException("Invalid collision-only fitting rules contract: "+layout.root);
            if(layout.ops.Any(o=>o.reuse||o.pieces.Length==0||o.pieces.Length>MaxCollidersPerRepair||
                                 o.boxes.Length!=0||o.guards.Any(g=>!g.visual&&!o.preserveNativeRules))||
               layout.ops.Sum(o=>o.pieces.Length)>MaxExteriorCollidersPerVehicle)
            {
                Compatibility.Error("GroundArmorGeometry.exterior",layout.root,
                    new InvalidDataException("Invalid exterior armor layout."));
                continue;
            }
            accepted.Add(GroundWeaponPolicy.Normalize(layout.root),layout);
        }
        return accepted;
    }
    internal static IEnumerable<string> Roots=>MainRoots().Concat(ExteriorRoots()).Concat(VehicleGeometryStore.Roots("ExternalDrumGeometry")).Distinct(StringComparer.Ordinal);
    internal static bool Applies(string root)=>Load(root).ContainsKey(GroundWeaponPolicy.Normalize(root));
    internal static string LayoutRoot(Vehicle vehicle)=>Isu122Dshk.IsConverted(vehicle)?Isu122Dshk.Display:
        GermanRoofVariants.For(vehicle)?.root??vehicle.gameObject.name;
    internal static bool HasApplied(Vehicle vehicle)
    {
        if(!Load(LayoutRoot(vehicle)).TryGetValue(GroundWeaponPolicy.Normalize(LayoutRoot(vehicle)),out var layout)||!layout.preflight)
            return false;
        var first=PlanFor(layout).Operations[0];
        // Lee/Grant have siblings with identical names; the same ordinal path
        // resolver used by preflight must also be used to recognize success.
        try{return Marker(Resolve(vehicle.transform,PlanFor(layout).Paths[first.Parent]),first.Mark)?.gameObject.activeSelf==true;}
        catch(InvalidDataException){return false;}
    }
    internal static bool NeedsWarm(string root)
    {
        string key=GroundWeaponPolicy.Normalize(root);
        return Cold(Load(key),key)||Cold(LoadExternalDrums(key),key)||Cold(LoadExterior(key),key)||
            key=="ISU122SDSHK"&&Cold(Load("ISU122DSHK"),"ISU122DSHK");
    }
    private static bool Cold(Dictionary<string,Layout> table,string key)
        =>table.TryGetValue(key,out var layout)&&!layout.Warmed;
    internal static void Warm(string root)
    {
        string key=GroundWeaponPolicy.Normalize(root);
        void Cook(Dictionary<string,Layout> layouts,string id)
        {
            if(!layouts.TryGetValue(id,out var layout)||layout.Warmed)return;
            WarmPlan(layout);
            if(layout.fallback.Length>0)
            {
                WarmPlan(Legacy(layout,true));
                PlanFor(Legacy(layout,false));
            }
            layout.Warmed=true;
        }
        var main=Load(key);
        Cook(main,key);
        WarmSurfaceHatches(key);
        if(key=="T341942STZ")StzAppliqueVisual.Warm();
        if(key=="T3485"||USArmorSurfaceScope.VolumeCount(key)>0||SovietArmorSurfaceScope.VolumeCount(key)>0||GermanArmorSurfaceScope.VolumeCount(key)>0)T34VolumeArmor.Warm(root);
        Cook(LoadExternalDrums(key),key);
        Cook(LoadExterior(key),key);
        if(key=="ISU122SDSHK")Cook(Load("ISU122DSHK"),"ISU122DSHK");
    }
    private static void WarmPlan(Layout layout)
    {
        foreach(var op in PlanFor(layout).Operations)
            if(Batch(op))BatchMesh(op);
            else foreach(var piece in op.Data.pieces)Geometry(piece,op.MeshName,true,op.Data.surface);
    }
    private static bool NeedsBoundary(Op op)=>op.surface&&op.mechanism is not ("cannon" or "machinegun");
    // Schedule one immutable query tree per job. Only the actual instance can
    // resolve live transforms, damage owners and collider references.
    internal static IEnumerable<Action> BoundaryJobs(string root)
    {
        if(!GroundLayeredArmor.Available)yield break;
        string key=GroundWeaponPolicy.Normalize(root);
        foreach(var table in new[]{Load(key),LoadExterior(key)})
            if(table.TryGetValue(key,out var layout))
                foreach(var op in PlanFor(layout).Operations)
                    if(NeedsBoundary(op.Data))
                        foreach(var p in op.Data.pieces)
                            yield return ()=>GroundArmorOverlap.Shape(p.key,p.v,p.t,1);
    }
    internal static IEnumerable<Action> DebrisJobs(string root)
    {
        string key=GroundWeaponPolicy.Normalize(root);
        var routes=DebrisLandingPolicy.Layout(key,true)|DebrisLandingPolicy.Layout(key,false);
        if((routes&(DebrisLanding.HullTop|DebrisLanding.TurretTop))==0&&!key.StartsWith("GMCCCKW",StringComparison.Ordinal))yield break;
        var exterior=LoadExterior(key);
        foreach(var table in new[]{Load(key),LoadExternalDrums(key),exterior})
            if(table.TryGetValue(key,out var layout))
                foreach(var op in PlanFor(layout).Operations)
                {
                    var data=op.Data;
                    if(data.trigger||data.pieces.Length==0||(!data.layer&&!data.IsAccessory&&!ReferenceEquals(table,exterior)))continue;
                    if(Batch(op))
                    {
                        yield return ()=>
                        {
                            var supports=GroundArmorQueryBatch.ConvexSupports(BatchMesh(op));
                            if(supports==null||supports.Length!=data.pieces.Length)return;
                            for(int i=0;i<supports.Length;i++)
                            {
                                var p=data.pieces[i];
                                VehicleDebrisSurfaces.WarmTop(supports[i],p.v,p.t);
                            }
                        };
                        continue;
                    }
                    foreach(var p in data.pieces)
                        yield return ()=>
                        {
                            if(p.Mesh!=null)VehicleDebrisSurfaces.WarmTop(p.Mesh,p.v,p.t);
                        };
                }
    }
    internal static IEnumerable<Action> MotionTemplateJobs(string root)
    {
        string key=GroundWeaponPolicy.Normalize(root);
        // Mirror Apply's chronology, then combine across layout tables by
        // the actual source path, never the table-local Parent slot number.
        var operations=new List<PlannedOp>();
        foreach(var table in new[]{Load(key),LoadExternalDrums(key),LoadExterior(key)})
            if(table.TryGetValue(key,out var layout))
                operations.AddRange(PlanFor(layout).Operations.Where(p=>(p.Data.surface||Batch(p))&&!p.Data.reuse
                    &&p.Data.id is not (GermanRoofHatch.PlateId or GermanRoofHatch.FittingId)
                    &&!ArmorMotionBatch.IndependentLid(p.Mark)));
        foreach(var group in operations.GroupBy(p=>(p.Data.path,p.Data.trigger)))
        {
            var members=group.ToArray();
            if(members.Sum(p=>Batch(p)?1:p.Data.pieces.Length)<2)continue;
            string tag=ArmorMotionBatch.TemplateTag(root,group.Key.path,group.Key.trigger);
            yield return ()=>
            {
                var meshes=new List<Mesh>();
                foreach(var op in members)
                    if(Batch(op))meshes.Add(BatchMesh(op));
                    else foreach(var piece in op.Data.pieces)meshes.Add(Geometry(piece,op.MeshName,true,true));
                ArmorMotionBatch.PreloadMeshes(meshes,tag);
            };
        }
    }
    internal static void ResetWarmState()
    {
        if(layouts!=null)foreach(var layout in layouts.Values)layout.Warmed=false;
        if(externalDrums!=null)foreach(var layout in externalDrums.Values)layout.Warmed=false;
        if(exterior!=null)foreach(var layout in exterior.Values)layout.Warmed=false;
    }
    private static LayoutPath CompilePath(string path)
    {
        if(!path.Contains('#'))return new(path,null);
        var steps=path.Split('/');
        var result=new PathStep[steps.Length];
        for(int i=0;i<steps.Length;i++)
        {
            string segment=steps[i];
            int hash=segment.LastIndexOf('#');
            result[i]=hash>=0&&int.TryParse(segment.AsSpan(hash+1),out int ordinal)
                ?new(segment[..hash],ordinal):new(segment,null);
        }
        return new(path,result);
    }
    private static Transform Find(Transform root,string path)=>Resolve(root,CompilePath(path));
    private static Transform Resolve(Transform root,LayoutPath path)
    {
        if(path.Text.Length==0)return root;
        if(path.Steps==null)return FindMarker(root,path.Text)??throw new InvalidDataException("Missing armor path: "+path.Text);
        var current=root;
        foreach(var step in path.Steps)
        {
            if(step.Ordinal is not int ordinal)
            {
                current=(step.Name.StartsWith("ERRFO ",StringComparison.Ordinal)?Marker(current,step.Name):current.Find(step.Name))
                    ??throw new InvalidDataException("Missing armor path: "+path.Text);
                continue;
            }
            Transform? child=null;
            for(int i=0;i<current.childCount;i++)
            {
                var candidate=current.GetChild(i);
                if(candidate.name==step.Name&&ordinal--==0){child=candidate;break;}
            }
            current=child??throw new InvalidDataException("Missing armor path: "+path.Text);
        }
        return current;
    }
    private static Collider? MatchGuard(Node node,Guard guard)
    {
        var parent=node.Transform;
        if(guard.visual)
        {
            var mesh=guard.skinned?parent.GetComponent<SkinnedMeshRenderer>()?.sharedMesh:node.Mesh;
            if(mesh==null||mesh.name!=guard.mesh||
                !VisualMeshCount.Matches(mesh.vertexCount,guard.vertices,guard.alternateVertices))
                throw new InvalidDataException($"Visual plate changed: {guard.path??parent.name}; "+
                    $"expected {guard.mesh} ({guard.vertices}), got "+
                    (mesh==null?"no mesh":$"{mesh.name} ({mesh.vertexCount})"));
            if(guard.subMeshes>0)
            {
                var renderer=parent.GetComponent<MeshRenderer>();
                var materials=renderer?.sharedMaterials;
                if(mesh.subMeshCount!=guard.subMeshes||materials==null||materials.Length!=guard.materialSlots||materials.Any(m=>m==null))
                    throw new InvalidDataException("Rendered submesh contract changed: "+(guard.path??parent.name));
                Compatibility.Report("GroundArmorGeometry.renderSlots",mesh.name,"VALIDATED",
                    "submeshes="+mesh.subMeshCount+"; material slots="+materials.Length+"; authored queries use assigned submeshes only");
            }
            return null;
        }
        foreach(var collider in node.Colliders)
        {
            if(guard.box is {} box)
            {
                if(collider.TryCast<BoxCollider>() is {} native&&
                    (native.center-V(box.c)).sqrMagnitude<1e-6f&&(native.size-V(box.s)).sqrMagnitude<1e-6f)
                    return collider;
                continue;
            }
            if(guard.center is {} center)
            {
                if(guard.capsuleAxis>=0)
                {
                    if(collider.TryCast<CapsuleCollider>() is {} capsule&&capsule.direction==guard.capsuleAxis&&
                        (capsule.center-V(center)).sqrMagnitude<1e-6f&&Math.Abs(capsule.radius-guard.radius)<.001f&&
                        Math.Abs(capsule.height-guard.capsuleHeight)<.001f)return collider;
                }
                else if(collider.TryCast<SphereCollider>() is {} sphere&&
                    (sphere.center-V(center)).sqrMagnitude<1e-6f&&Math.Abs(sphere.radius-guard.radius)<.001f)
                    return collider;
                continue;
            }
            if(collider.TryCast<MeshCollider>()?.sharedMesh is {} nativeMesh&&
                nativeMesh.name==guard.mesh&&nativeMesh.vertexCount==guard.vertices)return collider;
        }
        throw new InvalidDataException("Native armor changed: "+parent.name+"/"+guard.mesh);
    }
    // The new M45 changed its mesh scale and pivot colliders. Select both
    // plans per instance. Preserve all old guards and reject mixed revisions.
    private static Layout? updatedM45Main,updatedM45Exterior;
    private static bool RevisedQuadmount(Vehicle vehicle)
    {
        var hull=vehicle.transform.Find("M45Quadmount/AxisY/Hull");
        if(hull==null)return false;
        var mesh=new Node(hull).Mesh;
        return mesh!=null&&mesh.name=="M45_Cockpit-Mount"&&mesh.vertexCount==3757;
    }
    internal static void Apply(Vehicle v)
    {
        string name=LayoutRoot(v);
        string key=GroundWeaponPolicy.Normalize(name);
        if(key=="M7PRIEST"&&GroundModelCompatibility.LegacyPriest(v))
        {
            Compatibility.Report("GroundArmorGeometry.model","M7 Priest","NATIVE_RETAINED",
                "audited legacy Priest model; rebuilt-model surface layout unavailable; original armor/contact retained");
            return;
        }
        Dictionary<int,int>? matrix=null;
        try
        {
        StagedLayout? mainStage=null,exteriorStage=null;
        bool american=USArmorSurfaceScope.Contains(key);
        bool stagedSurface=american||key=="T3485"||SovietArmorSurfaceScope.Contains(key)||GermanArmorSurfaceScope.Contains(key);
        Load(key).TryGetValue(key,out var core);
        LoadExterior(key).TryGetValue(key,out var fittings);
        if(key=="M3HALFTRACKM45QUADMOUNT"&&RevisedQuadmount(v))
        {
            core=updatedM45Main??=LoadMainEdition(key,true)[key];
            fittings=updatedM45Exterior??=LoadExteriorEdition(key,true)[key];
        }
        if(stagedSurface&&core is {} stagedMain&&fittings is {} stagedExterior&&!HasApplied(v))
        {
            // Validate the complete assembly before retiring a stock cheek or
            // hull. An accessory mismatch must not silently remove that armor.
            if(!GroundArmorQueryBatch.Ready||!GroundLayeredArmor.Available)return;
            ValidateOverlapPlan(stagedMain,stagedExterior);
            StagedLayout? Stage(Layout data)
            {
                var plan=PlanFor(data);var lookup=new InstanceLookup(v.transform,plan.Paths);var rows=new Prepared[plan.Operations.Length];
                foreach(var binding in OverlapBindings(data))Resolve(v.transform,binding.Axis);
                return Preflight(data,plan,lookup,rows)?new(plan,lookup,rows):null;
            }
            mainStage=Stage(stagedMain);if(mainStage==null)return;
            exteriorStage=Stage(stagedExterior);if(exteriorStage==null)return;
        }
        // Validate both display distances before installing the matching shutter queries.
        var cab=mainStage!=null && (key=="M7PRIEST" || core!.ops.Any(o=>o.overlapGroup=="Cab window"))
            ? HalfTrackCab.Prepare(v,key) : null;
        var refs=new SpawnRefs();
        if(core is {} layout)
        {
            bool applied=false;
            try{applied=ApplyLayout(v,layout,ref matrix,mainStage,refs);}
            catch(Exception e){Compatibility.Error("GroundArmorGeometry",name,e);}
            if(applied&&ArtilleryDamagePolicy.Protected(layout.root))
            {
                var plan=PlanFor(layout);
                var lookup=new InstanceLookup(v.transform,plan.Paths);
                FixedGunWreck.Bind(v,plan.Operations.Select(o=>refs.Wreck(o,lookup)));
            }
            if(stagedSurface&&!applied)return;
            if(!applied&&layout.fallback.Length>0)
            {
                // These are the earlier, separately guarded repairs. Keep
                // them usable if a full replacement rejects a changed asset.
                if(ApplyLayout(v,Legacy(layout,GroundLayeredArmor.Available),ref matrix))
                    Compatibility.Report("GroundArmorGeometry",layout.root,"LEGACY_APPLIED","guarded earlier armor repairs");
            }
        }
        if(GroundLayeredArmor.Available&&!USArmorSurfaceScope.Contains(key)&&!GermanArmorSurfaceScope.Contains(key)&&LoadExternalDrums(key).TryGetValue(key,out var drums))
            ApplyLayout(v,drums,ref matrix);
        if(GroundLayeredArmor.Available&&fittings is {} accessories)
            if(ApplyLayout(v,accessories,ref matrix,exteriorStage,refs)&&american&&SurfaceApplied(v))StuartRearStowage.RetireReplacedSurfaceHardware(v);
        if(GroundLayeredArmor.Available){RegisterOverlaps(v,core,fittings,refs);RegisterMechanisms(v,core,fittings,refs);}
        cab?.Commit(v,key);
        if(key=="T341942STZ")StzAppliqueVisual.Apply(v);
        if(key is "SU85" or "SU85M" or "SU100" or "SU122")BindRandomSheets(v);
        }
        finally{GroundArmorQueryBatch.Finish(v);}
    }

    // The four native curved sheets are separate randomized objects. Leave each
    // original renderer on its own object, under the same activation as its query.
    // Remove its duplicated LOD ownership, including the near level. No camera
    // visibility flag should be allowed to turn ballistic collision on or off.
    private static void BindRandomSheets(Vehicle vehicle)
    {
        try
        {
            var sheets=VehicleMotionFrames.ArmorBindings(vehicle)
                .Where(b=>b.MudguardMesh!=null && b.SheetOwner!=null && b.FittingRenderer!=null).ToArray();
            if(sheets.Length==0)return;
            var group=vehicle.GetComponent<LODGroup>();
            if(group!=null)
            {
                var ids=sheets.Select(b=>b.FittingRenderer!.Pointer).ToHashSet();
                var levels=group.GetLODs();
                bool changed=false;
                for(int i=0;i<levels.Length;i++)
                {
                    var level=levels[i];
                    var original=level.renderers;
                    if(original==null)continue;
                    var kept=original.Where(r=>r==null||!ids.Contains(r.Pointer)).ToArray();
                    if(kept.Length==original.Length)continue;
                    level.renderers=new Il2CppReferenceArray<Renderer>(kept);
                    levels[i]=level;changed=true;
                }
                if(changed)group.SetLODs(levels);
            }
            foreach(var binding in sheets)
            {
                var renderer=binding.FittingRenderer!;
                // Preserve native enabled state, camouflage and shadow policy.
                renderer.allowOcclusionWhenDynamic=false;
                if(binding.SheetFilter?.sharedMesh is {} mesh && mesh!=null)
                    renderer.localBounds=mesh.bounds;
                binding.RefreshSheet();
            }
        }
        catch(Exception e){Compatibility.Error("SU mudguard binding",vehicle.name,e);}
    }

    private static OverlapBinding[] OverlapBindings(Layout? layout)=>layout==null?Array.Empty<OverlapBinding>():
        layout.Overlaps??=layout.ops.Where(o=>o.overlapGroup!=null).Select(o=>
            new OverlapBinding(o,CompilePath(o.path),CompilePath(o.overlapAxis??""),Tag(o))).ToArray();
    private static void ValidateOverlapPlan(Layout core,Layout exterior)
    {
        if(core.OverlapValidated)return;
        foreach(var group in OverlapBindings(core).Concat(OverlapBindings(exterior)).GroupBy(b=>b.Op.overlapGroup))
        {
            var ops=group.Select(b=>b.Op).ToArray();
            bool entryOnly=ops.All(o=>o.overlapEntryOnly&&o.overlapRole==0&&o.overlapEntity!=null)&&ops.Select(o=>o.overlapEntity).Distinct().Count()==1;
            if(ops.Length>32||!ops.Any(o=>o.overlapRole==0)||!entryOnly&&!ops.Any(o=>o.overlapRole==1)||
                !entryOnly&&ops.Any(o=>o.overlapEntryOnly)||
                ops.Any(o=>o.overlapRole is <0 or >2)||
                ops.Any(o=>o.overlapEntity!=null)&&ops.Any(o=>string.IsNullOrEmpty(o.overlapEntity)))
                throw new InvalidDataException("Incomplete overlap plan: "+group.Key);
        }
        core.OverlapValidated=true;
    }
    // Local to one Apply call, including reentrant vehicle spawns. No references
    // are put on the shared Plan. Native reuse and old markers keep the original
    // collider enumeration, since they may include non-generated components.
    private sealed class SpawnRefs
    {
        private readonly Dictionary<Op,(Transform Parent,GameObject Marker,VehicleDamagablePart Part)> parts=new();
        internal readonly Dictionary<VehicleDamagablePart,Collider[]> Shapes=new(ReferenceEqualityComparer.Instance);
        internal void Add(Op op,Transform parent,GameObject marker,VehicleDamagablePart part,List<Collider>? added=null)
        {
            if(op.reuse)return;
            parts[op]=(parent,marker,part);
            if(added is {Count:>0}&&op.surface)Shapes[part]=added.ToArray();
        }
        internal void Discard(Op op)
        {
            if(parts.Remove(op,out var row))Shapes.Remove(row.Part);
        }
        internal bool Try(Op op,out (Transform Parent,GameObject Marker,VehicleDamagablePart Part) row)
            =>parts.TryGetValue(op,out row)&&row.Part!=null&&row.Parent!=null;
        internal (Transform Source,string Name,GameObject? Marker) Wreck(PlannedOp op,InstanceLookup lookup)
            =>Try(op.Data,out var row)?(row.Parent,op.Mark,row.Marker):(lookup.At(op.Parent).Transform,op.Mark,null);
    }
    private static void RegisterMechanisms(Vehicle vehicle,Layout? core,Layout? exterior,SpawnRefs refs)
    {
        var weapons=new List<VehicleDamagablePart>();
        var boundaries=new List<(VehicleDamagablePart,Transform,GroundArmorOverlap.EntryShape,string,bool)>();
        List<(VehicleDamagablePart Part,float[][] Ports)>? covers=null;
        VehicleDamagablePart? deck=null;
        foreach(var layout in new[]{core,exterior})
        {
            if(layout==null)continue;
            var plan=PlanFor(layout);
            InstanceLookup? lookup=null;
            foreach(var op in plan.Operations)
            {
                var data=op.Data;
                bool boundary=NeedsBoundary(data);
                if(!boundary&&data.mechanism==null)continue;
                var known=refs.Try(data,out var row);
                var frame=known?row.Parent:(lookup??=new InstanceLookup(vehicle.transform,plan.Paths)).At(op.Parent).Transform;
                var part=known?row.Part:Marker(frame,op.Mark)?.GetComponent<VehicleDamagablePart>();
                if(part==null)throw new InvalidDataException("Missing exposed weapon owner or boundary: "+data.id);
                if(data.mechanism!=null)weapons.Add(part);
                if(!boundary)continue;
                if(!data.layer&&data.id=="Engine deck and louvers")deck=part;
                if(data.deckPorts.Length!=0)(covers??=new()).Add((part,data.deckPorts));
                foreach(var p in data.pieces)boundaries.Add((part,frame,GroundArmorOverlap.Shape(p.key,p.v,p.t,1),data.overlapEntity??(data.layer?op.Mark:"casing"),data.layer));
            }
        }
        var air=core?.mechanismRegions.Select(r=>(Resolve(vehicle.transform,CompilePath(r.path)),r.planes))??Enumerable.Empty<(Transform,float[][])>();
        if(boundaries.Count>0)GroundMechanismEntry.Install(vehicle,boundaries,weapons,air,deck,covers,refs.Shapes);
    }
    private static void RegisterOverlaps(Vehicle vehicle,Layout? core,Layout? exterior,SpawnRefs refs)
    {
        var first=OverlapBindings(core);var second=OverlapBindings(exterior);
        // The vast majority of vehicles have no conditional SPG assembly.
        // Cache that fact too, without allocating a list on every spawn.
        if(first.Length+second.Length==0)return;
        var rows=new List<(string,VehicleDamagablePart,Transform,int,bool,GroundArmorOverlap.EntryShape?,string,Transform,Vector3,bool,Transform?)>();
        foreach(var bindings in new[]{first,second})
        {
            foreach(var b in bindings)
            {
                var known=refs.Try(b.Op,out var row);
                var parent=known?row.Parent:Resolve(vehicle.transform,b.Parent);
                var part=known?row.Part:Marker(parent,b.Mark)?.GetComponent<VehicleDamagablePart>();
                if(part==null)throw new InvalidDataException("Missing overlap armor: "+b.Op.id);
                var shape=b.Op.overlapEntity==null?null:GroundArmorOverlap.Shape(b.Op.pieces[0].key,b.Op.pieces[0].v,b.Op.pieces[0].t,b.Op.overlapCoordinateScale);
                var gate=b.Op.overlapEntryDirection;var direction=gate.Length==3?new Vector3(gate[0],gate[1],gate[2]):Vector3.zero;
                // Only these two moving 75 mm shield meshes include the projecting collar.
                var turret=b.Op.overlapRole==1&&b.Op.pieces.Length==1&&
                    b.Op.pieces[0].key is "fix78-0330fe7a2c8ed96dcf121885" or "fix78-8ddb939f4cdf49805c54cbd0"
                    ?Resolve(vehicle.transform,CompilePath(b.Op.rulesPath!)):null;
                rows.Add((b.Op.overlapGroup!,part,Resolve(vehicle.transform,b.Axis),b.Op.overlapRole,b.Op.overlapFrontOnly,shape,b.Op.overlapEntity??"",parent,direction,b.Op.overlapEntryOnly,turret));
            }
        }
        if(rows.Count>0)GroundArmorOverlap.Install(vehicle,rows,refs.Shapes);
        List<(VehicleDamagablePart,Transform,float[][],string?)>? regions=null;
        foreach(var list in new[]{first,second})foreach(var b in list)
        {
            if(b.Op.damageRegion.Length==0&&b.Op.damageAssembly==null)continue;
            var part=refs.Try(b.Op,out var row)?row.Part:Marker(Resolve(vehicle.transform,b.Parent),b.Mark)?.GetComponent<VehicleDamagablePart>();
            if(part==null)throw new InvalidDataException("Missing cannon region part: "+b.Op.id);
            (regions??=new()).Add((part,Resolve(vehicle.transform,CompilePath(b.Op.damageRegionPath!)),b.Op.damageRegion,b.Op.damageAssembly));
        }
        if(regions!=null)GroundDamageRegion.Install(vehicle,regions);
        else GroundDamageRegion.Forget(vehicle);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Prepared CheckOperation(InstanceLookup lookup,PlannedOp plan,bool strict)
    {
        var op=plan.Data;
        var node=lookup.At(plan.Parent);
        if(plan.Region>=0)_=lookup.At(plan.Region);
        if(strict&&op.reuse&&node.Part==null)
            throw new InvalidDataException("Native damage owner missing: "+op.path);
        var guards=op.guards.Length==0?Array.Empty<Collider?>():new Collider?[op.guards.Length];
        for(int i=0;i<guards.Length;i++)
        {
            var source=lookup.At(plan.GuardPaths[i]);var guard=op.guards[i];
            guards[i]=MatchGuard(source,guard);
            if(guard.relative is {} expected)
            {
                if(!guard.visual||expected.Length!=16)throw new InvalidDataException("Invalid surface source transform: "+op.id);
                var relative=SurfaceSourceRelative(node.Transform,source.Transform);
                for(int col=0;col<4;col++)for(int row=0;row<4;row++)
                    if(!float.IsFinite(relative.get_Item(row,col))||Math.Abs(relative.get_Item(row,col)-expected[row+4*col])>.0005f)
                        throw new InvalidDataException("Visible armor source moved: "+guard.path);
            }
        }
        if(strict)
        {
            if(Batch(plan))BatchMesh(plan);
            else foreach(var piece in op.pieces)Geometry(piece,plan.MeshName,surface:op.surface);
        }
        var rules=plan.Rules>=0?lookup.At(plan.Rules).Part:null;
        if(plan.Rules>=0&&rules==null)
            throw new InvalidDataException("Native armor rules missing: "+op.rulesPath);
        if(op.preserveNativeRules&&(rules==null||rules.TryCast<VehicleDamageableTrackPart>()!=null||
            rules.TryCast<VehicleDamageableWheelPart>()!=null||!float.IsFinite(rules.armorThickness)))
            throw new InvalidDataException("Collision-only native rules owner changed: "+op.id);
        return new(guards,rules);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool Preflight(Layout layout,Plan plan,InstanceLookup lookup,Prepared[] prepared)
    {
        // Check the current instance before changing any original collider.
        for(int i=0;i<prepared.Length;i++)
        {
            var op=plan.Operations[i];
            try{prepared[i]=CheckOperation(lookup,op,true);}
            catch(Exception e)
            {
                Compatibility.Error("GroundArmorGeometry.preflight",layout.root+"/"+op.Data.id,e);
                return false;
            }
        }
        return true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void BindArmor(Vehicle v,Node node,PlannedOp plan,VehicleDamagablePart? rules,
        PhysicMaterial? material,List<Collider> added,ref GameObject? marker,ref VehicleDamagablePart? part,ref float oldArmor)
    {
        var op=plan.Data;
        var parent=node.Transform;
        // Both swivel sheets travel together on one kinematic carrier.
        bool swivel=op.id is GermanRoofHatch.PlateId or GermanRoofHatch.FittingId;
        bool sheet=op.sourceHierarchy&&op.id.StartsWith("SU mudguard ",StringComparison.Ordinal);
        var holder=sheet?VehicleMotionFrames.ParentOnSheet(v,parent,GroundArmorQueryBatch.RootName,op.guards[0].mesh,op.guards[0].vertices).View:
            swivel?GermanRoofHatch.SwivelParent(parent):op.sourceHierarchy
            ?VehicleMotionFrames.ParentOnSource(v,parent,GroundArmorQueryBatch.RootName).View
            :op.surface||Batch(plan)?GroundArmorQueryBatch.Parent(v,parent):parent;
        MeshCollider? spare=null;
        if(op.surface&&!swivel&&!sheet&&!op.reuse&&op.pieces.Length==1&&op.boxes.Length==0)
            marker=ArmorNodePool.Rent(plan.Mark,holder,out spare);
        marker??=M4SplitHatch.Child(plan.Mark,holder);
        marker.SetActive(false);
        marker.layer=parent.gameObject.layer;
        var target=op.reuse?parent.gameObject:marker;
        if(op.reuse)
        {
            part=node.Part;
            if(part==null)throw new InvalidDataException("Native damage owner missing: "+op.path);
            oldArmor=part.armorThickness;
            if(op.pieces.Length+op.boxes.Length>0)node.InvalidateColliders();
        }
        else
        {
            var original=rules??node.Inherited;
            part=RoofGunArmor.Armor(v,target,op.preserveNativeRules?op.NativeThickness(original!):Math.Max(0,op.armor),false);
            if(original!=null)
            {
                RoofGunArmor.CopyImpactRules(part,original);
                if(op.inheritRules)
                {
                    // A stock sphere/box may disable angle calculation. Its
                    // replacement is an actual plate sheet with a real normal.
                    part.considerAngledArmor=op.preserveNativeRules?original.considerAngledArmor:op.surface||original.considerAngledArmor;
                    part.damagePlayerOnCollision=original.damagePlayerOnCollision;
                    part.damageHullOnGettingRammed=original.damageHullOnGettingRammed;
                }
            }
            // Both Ka-Mi prefabs specify generic on the turret. Override only
            // the material, before the new marker wakes and creates its tags.
            if(op.metalImpact)part.impactType=ImpactType.metal;
            if(op.noRicochet)part.canRicochet=false;
        }
        var filter=op.reuse&&op.pieces.Length>0?node.Filter:null;
        if(Batch(plan))
        {
            var c=RoofMeshCache.AddCollisionWithFilter(target,BatchMesh(plan),material,null);
            GroundArmorQueryBatch.RegisterCollider(v,c,op.path);
            added.Add(c);
        }
        else foreach(var p in op.pieces)
        {
            var c=RoofMeshCache.AddCollisionWithFilter(target,Geometry(p,plan.MeshName,surface:op.surface),material,filter,spare);
            added.Add(c);
            if(op.surface&&!swivel)GroundArmorQueryBatch.RegisterCollider(v,c,op.path);
            c.isTrigger=op.trigger;
        }
        foreach(var b in op.boxes)
        {
            if(b.native>=0)continue;
            var c=target.AddComponent<BoxCollider>();
            added.Add(c);
            c.center=V(b.c);c.size=V(b.s);c.isTrigger=op.trigger;
            c.sharedMaterial=material;ArmorCollision.QueryOnly(c);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ActivateArmor(Op op,GameObject marker,VehicleDamagablePart part,List<Collider>? retired,
        ref (Collider collider,bool enabled)[]? retiredStates)
    {
        if(op.armor>=0&&!op.preserveNativeRules)part.armorThickness=op.armor;
        marker.SetActive(true);
        // Retire only after all replacements have been prepared successfully.
        if(retired is not { Count:>0 })return;
        retiredStates=new (Collider collider,bool enabled)[retired.Count];
        for(int i=0;i<retired.Count;i++)
        {
            var collider=retired[i];
            retiredStates[i]=(collider,collider.enabled);
        }
        foreach(var collider in retired)collider.enabled=false;
    }
    private static void RegisterBacking(Vehicle v,InstanceLookup lookup,PlannedOp op,VehicleDamagablePart part)
    {
        if(op.Backing<0)return;
        var backing=lookup.At(op.Backing).Transform.GetComponent<VehicleDamagablePart>();
        if(backing==null||backing.rootVeh==null||backing.rootVeh.Pointer!=v.Pointer)
            throw new InvalidDataException("Missing conditional backing: "+op.Data.id);
        GroundLayeredArmor.AddConditional(v,part,backing,lookup.At(op.Axis).Transform);
    }

    private static bool ApplyLayout(Vehicle v,Layout layout,ref Dictionary<int,int>? matrix,StagedLayout? staged=null,SpawnRefs? refs=null)
    {
        // Resolve every original collider before changing a split hull.
        // Guard paths may point at sibling armour or a moving gun pivot.
        var plan=staged?.Plan??PlanFor(layout);
        // Collision-only vehicles can have no separate fittings batch. An
        // empty, validated stage is a successful no-op, not operations[0].
        if(plan.Operations.Length==0)return true;
        var lookup=staged?.Lookup??new InstanceLookup(v.transform,plan.Paths);
        Prepared[]? prepared=staged?.Rows;
        if(layout.preflight)
        {
            if(layout.ops.Any(o=>o.surface)&&!GroundArmorQueryBatch.Ready)
            {
                Compatibility.Report("SurfaceArmor",layout.root,"NATIVE_RETAINED","kinematic query hooks unavailable");
                return false;
            }
            if(plan.NeedsLayeredArmor&&!GroundLayeredArmor.Available)
            {
                Compatibility.Report("GroundArmorGeometry",layout.root,"DEPENDENCY_BLOCKED","layered armor hooks unavailable");
                return false;
            }
            if(layout.ops.Any(o=>o.volume.Length>0))T34VolumeArmor.Warm();
            var first=plan.Operations[0];
            if(Marker(lookup.At(first.Parent).Transform,first.Mark)?.gameObject.activeSelf==true)
            {
                foreach(var op in plan.Operations)
                {
                    if(op.Backing<0&&op.Data.volume.Length==0&&op.Data.maxEffective<=0)continue;
                    var parent=lookup.At(op.Parent).Transform;
                    var existing=Marker(parent,op.Mark)!;
                    var existingPart=existing.GetComponent<VehicleDamagablePart>();
                    refs?.Add(op.Data,parent,existing.gameObject,existingPart);
                    if(op.Backing>=0)RegisterBacking(v,lookup,op,existingPart);
                    if(op.Data.volume.Length>0)T34VolumeArmor.Bind(v,existingPart,lookup.At(op.Parent).Transform,op.Data.volume,op.Data.fixedSurface);
                    if(op.Data.maxEffective>0)ArmorGeometryLimits.Add(v,existingPart,op.Data.maxEffective);
                }
                return true;
            }
            if(prepared==null)
            {
                prepared=new Prepared[plan.Operations.Length];
                if(!Preflight(layout,plan,lookup,prepared))return false;
            }
        }
        bool changed=false;
        var contactMatrix=matrix;
        var rollback=layout.preflight?new Stack<Action>():null;
        var layers=layout.preflight?new List<(VehicleDamagablePart part,bool contact)>():null;
        for(int i=0;i<plan.Operations.Length;i++)
        {
            var operation=plan.Operations[i];
            var op=operation.Data;
            List<Collider>? added=null;GameObject? marker=null;VehicleDamagablePart? part=null;
            List<GameObject>? contactHulls=null;
            HashSet<IntPtr>? omittedContacts=null;
            List<(BoxCollider collider,Vector3 center,Vector3 size,bool trigger,ArmorCollision.Filter filter)>? edited=null;
            (Collider collider,bool enabled)[]? retiredStates=null;
            float oldArmor=0;
            void PreserveContact(Collider collider)
            {
                if(omittedContacts?.Contains(collider.Pointer)==true)return;
                if(!collider.enabled||collider.isTrigger||ArmorCollision.IsQueryOnly(collider))return;
                (contactHulls??=new()).Add(ArmorCollision.CopyContactCore(collider,contactMatrix??=new()));
            }
            void Restore()
            {
                refs?.Discard(op);
                if(added!=null)foreach(var c in added){GroundArmorQueryBatch.RemoveCollider(v,c);c.enabled=false;UnityEngine.Object.Destroy(c);}
                if(contactHulls!=null)foreach(var hull in contactHulls){hull.SetActive(false);UnityEngine.Object.Destroy(hull);}
                if(retiredStates!=null)foreach(var state in retiredStates)state.collider.enabled=state.enabled;
                if(edited!=null)foreach(var edit in edited)
                {
                    edit.collider.center=edit.center;edit.collider.size=edit.size;edit.collider.isTrigger=edit.trigger;
                    edit.filter.Apply(edit.collider);
                }
                if(part!=null&&op.volume.Length>0)T34VolumeArmor.Remove(part);
                if(part!=null)ArmorViewerQueries.Remove(part);
                if(part!=null&&op.maxEffective>0)ArmorGeometryLimits.Remove(part);
                if(op.reuse&&part!=null)part.armorThickness=oldArmor;
                if(marker!=null){marker.SetActive(false);UnityEngine.Object.Destroy(marker);}
            }
            try
            {
                var node=lookup.At(operation.Parent);
                if(Marker(node.Transform,operation.Mark) is {} existing&&existing.gameObject.activeSelf)
                {
                    var existingPart=existing.GetComponent<VehicleDamagablePart>()??throw new InvalidDataException("Armor marker has no damage owner: "+op.id);
                    if(op.preserveNativeRules)
                    {
                        var native=lookup.At(operation.Rules).Part??throw new InvalidDataException("Pooled native rules owner missing: "+op.id);
                        existingPart.armorThickness=op.NativeThickness(native);RoofGunArmor.CopyImpactRules(existingPart,native);
                        existingPart.considerAngledArmor=native.considerAngledArmor;
                        existingPart.damagePlayerOnCollision=native.damagePlayerOnCollision;
                        existingPart.damageHullOnGettingRammed=native.damageHullOnGettingRammed;
                    }
                    if(op.metalImpact)existingPart.impactType=ImpactType.metal;
                    ArmorViewerQueries.Register(v,existingPart,op.layer,op.displayArmor);
                    RegisterBacking(v,lookup,operation,existingPart);
                    if(op.volume.Length>0)T34VolumeArmor.Bind(v,existingPart,lookup.At(operation.Parent).Transform,op.volume,op.fixedSurface);
                    if(op.maxEffective>0)ArmorGeometryLimits.Add(v,existingPart,op.maxEffective);
                    refs?.Add(op,node.Transform,existing.gameObject,existingPart);
                    changed=true;continue;
                }
                List<Collider>? retired=null;
                var row=prepared!=null?prepared[i]:CheckOperation(lookup,operation,false);
                var guarded=row.Guards;
                for(int guardIndex=0;guardIndex<op.guards.Length;guardIndex++)
                    if(op.guards[guardIndex].noContact&&guarded[guardIndex] is {} omitted)
                        (omittedContacts??=new()).Add(omitted.Pointer);
                VehicleDamagablePart? backing=null;Transform? backingAxis=null;
                if(operation.Backing>=0)
                {
                    backing=lookup.At(operation.Backing).Transform.GetComponent<VehicleDamagablePart>();
                    backingAxis=lookup.At(operation.Axis).Transform;
                    if(backing==null||backing.rootVeh==null||backing.rootVeh.Pointer!=v.Pointer)
                        throw new InvalidDataException("Missing conditional backing: "+op.id);
                }
                for(int index=0;index<op.guards.Length;index++)
                {
                    var guard=op.guards[index];
                    var collider=guarded[index];
                    if(guard.remove&&collider!=null)(retired??=new()).Add(collider);
                }
                // Validate all in-place edits before changing any collider. An
                // edit must stay on the original damage owner and be unique.
                HashSet<int>? editIndices=null;
                foreach(var b in op.boxes)
                {
                    int index=b.native;
                    if(index<0)continue;
                    if(!op.reuse||index>=guarded.Length||guarded[index]?.TryCast<BoxCollider>()==null
                        ||!(editIndices??=new()).Add(index))
                        throw new InvalidDataException("Invalid native box edit: "+op.path);
                }
                added=new List<Collider>(op.pieces.Length+op.boxes.Length);
                var material=retired==null?null:retired[0].sharedMaterial;
                BindArmor(v,node,operation,row.Rules,material,added,ref marker,ref part,ref oldArmor);
                foreach(var b in op.boxes)
                {
                    if(b.native<0)continue;
                    var c=guarded[b.native]!.Cast<BoxCollider>();
                    PreserveContact(c);
                    (edited??=new()).Add((c,c.center,c.size,c.isTrigger,ArmorCollision.Filter.Read(c)));
                    c.center=V(b.c);c.size=V(b.s);c.isTrigger=op.trigger;
                    ArmorCollision.QueryOnly(c);
                    retired?.RemoveAll(r=>r.Pointer==c.Pointer);
                }
                if(retired!=null)foreach(var collider in retired)PreserveContact(collider);
                if(op.volume.Length>0)T34VolumeArmor.Bind(v,part!,node.Transform,op.volume,op.fixedSurface);
                if(op.maxEffective>0)ArmorGeometryLimits.Add(v,part!,op.maxEffective);
                ActivateArmor(op,marker!,part!,retired,ref retiredStates);
                ArmorViewerQueries.Register(v,part!,op.layer,op.displayArmor);
                if(backing!=null)GroundLayeredArmor.AddConditional(v,part!,backing,backingAxis!);
                if(op.layer)
                {
                    if(layers==null)GroundLayeredArmor.Add(v,part!,op.contact);
                    else layers.Add((part!,op.contact));
                }
                refs?.Add(op,node.Transform,marker!,part!,added);
                rollback?.Push(Restore);
                changed=true;
            }
            catch(Exception e)
            {
                Restore();
                if(rollback!=null)
                    while(rollback.TryPop(out var restore))restore();
                Compatibility.Error("GroundArmorGeometry",layout.root+"/"+op.id,e);
                if(layout.preflight){matrix=contactMatrix;return false;}
            }
        }
        if(layers!=null)
            foreach(var layer in layers)GroundLayeredArmor.Add(v,layer.part,layer.contact);
        matrix=contactMatrix;
        if(changed&&layout.ops.Any(o=>o.surface))
            Compatibility.Report("SurfaceArmor",layout.root,"APPLIED",
                $"visible-model exterior sheets; core groups={layout.ops.Count(o=>o.surface)}; no convex caps; native vehicle contacts preserved");
        return changed;
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static partial class GroundArmorGeometrySpawn
{
    [HarmonyPriority(Priority.First)]
    private static void Postfix(Vehicle __instance)
    {
        try
        {
            if(GermanRoofVariants.Requested!=null)GermanRoofVariants.Capture(__instance);
            GroundArmorGeometry.Apply(__instance);
        }
        catch(Exception e){Compatibility.Error("GroundArmorGeometry",__instance.gameObject.name,e);}
    }
}
