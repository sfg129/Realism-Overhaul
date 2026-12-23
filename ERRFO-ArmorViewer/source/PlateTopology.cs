using V=System.Numerics.Vector3;

namespace ERRFOArmorViewer;

// Complete-edge welding alone misses T-junctions, unequal tessellation and
// overlapping collider patches on the same plate. Also join coplanar touching
// patches. All submitted points are in the same vehicle-local space.
internal sealed class PlateTopology
{
    private const float Tolerance=.002f,PlaneTolerance=.0002f,CellSize=.25f;
    private readonly record struct Key(int Thickness,long X,long Y,long Z);
    private readonly record struct Scope(int Thickness);
    private readonly record struct Cell(int X,int Y,int Z);
    private readonly record struct Face(V A,V B,V C,V Normal,V Min,V Max);
    private sealed class Spatial
    {
        internal readonly Dictionary<Cell,List<int>> Cells=new();
        internal readonly List<int> Wide=new(),All=new();
    }
    private readonly Dictionary<Key,List<(V P,int Id)>> vertices=new();
    private readonly Dictionary<Scope,Spatial> spatial=new();
    private readonly List<Face> faces=new();
    private readonly HashSet<int> candidates=new();
    private readonly List<int> parents=new();
    private readonly Dictionary<int,int> firstAtVertex=new();
    private int next;
    private int Find(int i){while(parents[i]!=i){parents[i]=parents[parents[i]];i=parents[i];}return i;}
    private int Weld(int thickness,V p)
    {
        var q=new Key(thickness,(long)MathF.Floor(p.X/Tolerance),(long)MathF.Floor(p.Y/Tolerance),(long)MathF.Floor(p.Z/Tolerance));
        for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)
            if(vertices.TryGetValue(q with{X=q.X+x,Y=q.Y+y,Z=q.Z+z},out var candidates))
                foreach(var value in candidates)if((value.P-p).LengthSquared()<=Tolerance*Tolerance)return value.Id;
        if(!vertices.TryGetValue(q,out var list))vertices[q]=list=new();int id=next++;list.Add((p,id));return id;
    }
    internal int Add(int thickness,V a,V b,V c)
    {
        int index=parents.Count;parents.Add(index);
        int va=Weld(thickness,a),vb=Weld(thickness,b),vc=Weld(thickness,c);
        var cross=V.Cross(b-a,c-a);
        var normal=cross.LengthSquared()>1e-16f?V.Normalize(cross):V.Zero;
        var face=new Face(a,b,c,normal,V.Min(a,V.Min(b,c)),V.Max(a,V.Max(b,c)));
        faces.Add(face);
        Connect(index,va);Connect(index,vb);Connect(index,vc);
        JoinCoplanar(new(thickness),index,face);
        return index;
    }
    private void Connect(int index,int vertex)
    {
        if(firstAtVertex.TryGetValue(vertex,out var other))parents[Find(other)]=Find(index);
        else firstAtVertex.Add(vertex,index);
    }
    private void JoinCoplanar(Scope scope,int index,Face face)
    {
        if(face.Normal==V.Zero)return;
        if(!spatial.TryGetValue(scope,out var store))spatial[scope]=store=new();
        var margin=new V(Tolerance);
        var min=Grid(face.Min-margin);var max=Grid(face.Max+margin);
        // Large armor faces must not allocate thousands of grid cells. They
        // use a per-scope fallback; ordinary small facets use local candidates.
        bool wide=(long)(max.X-min.X+1)*(max.Y-min.Y+1)*(max.Z-min.Z+1)>256;
        candidates.Clear();
        if(wide)candidates.UnionWith(store.All);
        else
        {
            candidates.UnionWith(store.Wide);
            for(int x=min.X;x<=max.X;x++)for(int y=min.Y;y<=max.Y;y++)for(int z=min.Z;z<=max.Z;z++)
                if(store.Cells.TryGetValue(new(x,y,z),out var values))candidates.UnionWith(values);
        }
        foreach(int other in candidates)
        {
            if(Find(index)==Find(other))continue;
            var f=faces[other];
            if(V.Min(face.Max,f.Max).X<V.Max(face.Min,f.Min).X-Tolerance
                ||V.Min(face.Max,f.Max).Y<V.Max(face.Min,f.Min).Y-Tolerance
                ||V.Min(face.Max,f.Max).Z<V.Max(face.Min,f.Min).Z-Tolerance)continue;
            if(CoplanarConnected(face,f))parents[Find(other)]=Find(index);
        }
        store.All.Add(index);
        if(wide)store.Wide.Add(index);
        else for(int x=min.X;x<=max.X;x++)for(int y=min.Y;y<=max.Y;y++)for(int z=min.Z;z<=max.Z;z++)
        {
            var cell=new Cell(x,y,z);
            if(!store.Cells.TryGetValue(cell,out var values))store.Cells[cell]=values=new();
            values.Add(index);
        }
    }
    private static Cell Grid(V p)=>new((int)MathF.Floor(p.X/CellSize),(int)MathF.Floor(p.Y/CellSize),(int)MathF.Floor(p.Z/CellSize));
    private static bool TouchesEdge(V p,V a,V b)
    {
        var edge=b-a;float length2=edge.LengthSquared();
        if(length2<=1e-14f)return false;
        float t=V.Dot(p-a,edge)/length2;
        return t>=0&&t<=1&&(p-a-edge*t).LengthSquared()<=Tolerance*Tolerance;
    }
    private static bool CoplanarConnected(Face a,Face b)
    {
        for(int i=0;i<3;i++)for(int j=0;j<3;j++)
            if(TouchesEdge(Point(a,i),Point(b,j),Point(b,(j+1)%3))||
               TouchesEdge(Point(b,j),Point(a,i),Point(a,(i+1)%3)))return true;
        if(MathF.Abs(V.Dot(a.Normal,b.Normal))<.99999f
            ||MathF.Abs(V.Dot(a.Normal,b.A-a.A))>PlaneTolerance
            ||MathF.Abs(V.Dot(a.Normal,b.B-a.A))>PlaneTolerance
            ||MathF.Abs(V.Dot(a.Normal,b.C-a.A))>PlaneTolerance
            ||MathF.Abs(V.Dot(b.Normal,a.A-b.A))>PlaneTolerance
            ||MathF.Abs(V.Dot(b.Normal,a.B-b.A))>PlaneTolerance
            ||MathF.Abs(V.Dot(b.Normal,a.C-b.A))>PlaneTolerance)return false;
        // Positive-area overlap, including a small patch wholly inside a
        // larger triangle. Strict overlap excludes a point-only contact.
        return InteriorAxes(a,b,a)&&InteriorAxes(a,b,b);
    }
    private static V Point(Face f,int i)=>i==0?f.A:i==1?f.B:f.C;
    private static bool InteriorAxes(Face a,Face b,Face axes)
    {
        for(int i=0;i<3;i++)
        {
            var edge=Point(axes,(i+1)%3)-Point(axes,i);
            if(edge.LengthSquared()<1e-14f)continue;
            var axis=V.Normalize(V.Cross(axes.Normal,edge));
            float a0=V.Dot(a.A,axis),a1=V.Dot(a.B,axis),a2=V.Dot(a.C,axis);
            float b0=V.Dot(b.A,axis),b1=V.Dot(b.B,axis),b2=V.Dot(b.C,axis);
            float overlap=MathF.Min(MathF.Max(a0,MathF.Max(a1,a2)),MathF.Max(b0,MathF.Max(b1,b2)))
                -MathF.Max(MathF.Min(a0,MathF.Min(a1,a2)),MathF.Min(b0,MathF.Min(b1,b2)));
            if(overlap<=.000001f)return false;
        }
        return true;
    }
    internal int[] Finish()
    {
        var ids=new Dictionary<int,int>();var output=new int[parents.Count];
        for(int i=0;i<output.Length;i++){int root=Find(i);if(!ids.TryGetValue(root,out int id))ids[root]=id=ids.Count+1;output[i]=id;}
        return output;
    }
}
