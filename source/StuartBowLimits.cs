using System.Text.Json;
using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Cold, native limits fitted to the actual fenders over the complete pitch
// range. No runtime raycasts, extra slew controller or per-frame lookup.
internal static class StuartBowLimits
{
    private sealed class Guard
    {
        public string path{get;set;}="";public string mesh{get;set;}="";public int count{get;set;}
        public float[] matrix{get;set;}=Array.Empty<float>();
    }
    private sealed class Muzzle
    {
        public string path{get;set;}="";public float[] position{get;set;}=Array.Empty<float>();
        public float[] direction{get;set;}=Array.Empty<float>();
    }
    private sealed class Row
    {
        public string root{get;set;}="";public string path{get;set;}="";public string axisPath{get;set;}="";
        public string weapon{get;set;}="";public float[] pivot{get;set;}=Array.Empty<float>();
        public float[] scale{get;set;}=Array.Empty<float>();
        public int oldYaw{get;set;}public int oldUp{get;set;}public int oldDown{get;set;}
        public int yaw{get;set;}public int down{get;set;}
        public Muzzle[] muzzles{get;set;}=Array.Empty<Muzzle>();public Guard[] guards{get;set;}=Array.Empty<Guard>();
    }
    private sealed record Saved(TurretGun Gun,int OldYaw,int OldDown,int Yaw,int Down);
    private static readonly Dictionary<string,Row[]> rules=new(StringComparer.Ordinal);
    private static readonly Dictionary<IntPtr,Saved[]> applied=new();
    internal static void Initialize()
    {
        if(!Compatibility.HasHook(nameof(StuartBowStart))||!Compatibility.HasHook(nameof(StuartBowDestroy)))
            throw new MissingMethodException("Stuart bow-limit lifecycle hooks");
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.StuartBowLimits.json")
            ??throw new InvalidDataException("Missing Stuart bow limits");
        var rows=JsonSerializer.Deserialize<Row[]>(stream)??throw new InvalidDataException("Empty Stuart bow limits");
        foreach(var r in rows)
            if(r.root.Length==0||r.path.Length==0||r.axisPath.Length==0||r.weapon.Length==0||r.pivot.Length!=3||r.scale.Length!=3||
                r.yaw<0||r.yaw>r.oldYaw||r.down<0||r.down>r.oldDown||r.guards.Length==0||r.muzzles.Length is <1 or >2||
                r.pivot.Concat(r.scale).Any(v=>!float.IsFinite(v))||r.scale.Any(v=>v<=0)||
                r.guards.Any(g=>g.path.Length==0||g.mesh.Length==0||g.count<=0||g.matrix.Length!=16||g.matrix.Any(v=>!float.IsFinite(v)))||
                r.muzzles.Any(m=>m.path.Length==0||m.position.Length!=3||m.direction.Length!=3||m.position.Concat(m.direction).Any(v=>!float.IsFinite(v))))
                throw new InvalidDataException("Invalid Stuart bow profile: "+r.root);
        foreach(var g in rows.GroupBy(r=>GroundWeaponPolicy.Normalize(r.root)))rules.Add(g.Key,g.ToArray());
    }
    private static Matrix4x4 Relative(Transform root,Transform child)
    {
        var result=Matrix4x4.identity;Transform? t=child;
        for(int i=0;i<64&&t!=null;i++,t=t.parent)
        {
            if(t.Pointer==root.Pointer)return result;
            result=MotionFrameMath.Multiply(Matrix4x4.TRS(t.localPosition,t.localRotation,t.localScale),result);
        }
        throw new InvalidDataException("Stuart source is outside the expected frame");
    }
    private static bool Near(float a,float b)=>float.IsFinite(a)&&Math.Abs(a-b)<.0005f;
    internal static void Apply(Vehicle vehicle)
    {
        if(rules.Count==0||applied.ContainsKey(vehicle.Pointer)||
            !rules.TryGetValue(GroundWeaponPolicy.Normalize(GroundArmorGeometry.LayoutRoot(vehicle)),out var rows))return;
        var root=vehicle.transform;var staged=new List<Saved>(rows.Length);
        // Validate every affected mount before writing any native limit.
        foreach(var row in rows)
        {
            var gun=root.Find(row.path)?.GetComponent<TurretGun>();var axis=root.Find(row.axisPath);
            if(gun==null||axis==null||gun.yAxis?.transform?.Pointer!=axis.Pointer||gun.xAxis?.transform?.Pointer!=axis.Pointer||
                gun.yAxisBond!=row.oldYaw||gun.xAxisBond!=row.oldUp||gun.xAxisBondDown!=row.oldDown||
                gun.weapons?.Length!=1||gun.weapons[0]?.data?.name!=row.weapon||gun.weapons[0]?.firePosMulti?.Length!=row.muzzles.Length)
                throw new InvalidDataException("Stuart bow mount contract changed: "+row.root+"/"+row.path);
            var pose=Relative(root,axis);
            if(!Near(pose.m03,row.pivot[0])||!Near(pose.m13,row.pivot[1])||!Near(pose.m23,row.pivot[2]))
                throw new InvalidDataException("Stuart bow pivot changed: "+row.root);
            for(int c=0;c<3;c++)
            {
                float x=pose.get_Item(0,c),y=pose.get_Item(1,c),z=pose.get_Item(2,c);
                if(!Near(MathF.Sqrt(x*x+y*y+z*z),row.scale[c]))throw new InvalidDataException("Stuart bow scale changed");
            }
            for(int i=0;i<row.muzzles.Length;i++)
            {
                var expected=row.muzzles[i];var muzzle=root.Find(expected.path);
                if(muzzle==null||gun.weapons[0].firePosMulti[i]?.Pointer!=muzzle.Pointer)throw new InvalidDataException("Stuart muzzle identity changed");
                var m=Relative(axis,muzzle);float length=MathF.Sqrt(m.m02*m.m02+m.m12*m.m12+m.m22*m.m22);
                if(length<=0||!Near(m.m03,expected.position[0])||!Near(m.m13,expected.position[1])||!Near(m.m23,expected.position[2])||
                    !Near(m.m02/length,expected.direction[0])||!Near(m.m12/length,expected.direction[1])||!Near(m.m22/length,expected.direction[2]))
                    throw new InvalidDataException("Stuart muzzle pose changed: "+row.root);
            }
            foreach(var g in row.guards)
            {
                var source=root.Find(g.path);var mesh=source?.GetComponent<MeshFilter>()?.sharedMesh;
                if(source==null||mesh==null||mesh.name!=g.mesh||mesh.vertexCount!=g.count)throw new InvalidDataException("Stuart fender mesh changed: "+g.path);
                var relative=Relative(root,source);
                for(int r=0;r<4;r++)for(int c=0;c<4;c++)if(!Near(relative.get_Item(r,c),g.matrix[r*4+c]))
                    throw new InvalidDataException("Stuart fender pose changed: "+g.path);
            }
            staged.Add(new(gun,gun.yAxisBond,gun.xAxisBondDown,row.yaw,row.down));
        }
        try
        {
            foreach(var s in staged){s.Gun.yAxisBond=s.Yaw;s.Gun.xAxisBondDown=s.Down;}
            applied.Add(vehicle.Pointer,staged.ToArray());
        }
        catch{foreach(var s in staged){s.Gun.yAxisBond=s.OldYaw;s.Gun.xAxisBondDown=s.OldDown;}throw;}
        Compatibility.Report("StuartBowLimits",GroundArmorGeometry.LayoutRoot(vehicle),"APPLIED",
            "actual fender clearance; native traverse/elevation and AI bounds; "+string.Join(";",staged.Select(s=>$"{s.Gun.name}:yaw=+/-{s.Yaw};down={s.Down}")));
    }
    internal static void Forget(Vehicle vehicle)
    {
        if(!applied.Remove(vehicle.Pointer,out var saved))return;
        foreach(var s in saved)if(s.Gun!=null)
        {if(s.Gun.yAxisBond==s.Yaw)s.Gun.yAxisBond=s.OldYaw;if(s.Gun.xAxisBondDown==s.Down)s.Gun.xAxisBondDown=s.OldDown;}
    }
    internal static void Clear()
    {
        foreach(var saved in applied.Values)foreach(var s in saved)if(s.Gun!=null)
        {if(s.Gun.yAxisBond==s.Yaw)s.Gun.yAxisBond=s.OldYaw;if(s.Gun.xAxisBondDown==s.Down)s.Gun.xAxisBondDown=s.OldDown;}
        applied.Clear();rules.Clear();
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class StuartBowStart
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Vehicle __instance)
    {try{StuartBowLimits.Apply(__instance);}catch(Exception e){Compatibility.Error("StuartBowLimits",__instance.name_id,e);}}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class StuartBowDestroy
{private static void Prefix(Vehicle __instance)=>StuartBowLimits.Forget(__instance);}
