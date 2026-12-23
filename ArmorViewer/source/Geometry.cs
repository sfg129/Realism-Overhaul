using UnityEngine;
using Vector3 = System.Numerics.Vector3;

namespace ERRFOArmorViewer;

internal static class Geometry
{
    internal sealed record Data(Vector3[] Vertices,int[] Triangles);
    internal static Data WithoutCaptureGuards(Data mesh,float[] guards)
    {
        if(guards.Length==0)return mesh;
        if(guards.Length%9!=0)throw new InvalidDataException("Invalid capture-only display metadata");
        static Vector3 Key(Vector3 p)=>new(MathF.Round(p.X*1e6f),MathF.Round(p.Y*1e6f),MathF.Round(p.Z*1e6f));
        static int Compare(Vector3 a,Vector3 b)
        {int c=a.X.CompareTo(b.X);if(c==0)c=a.Y.CompareTo(b.Y);return c==0?a.Z.CompareTo(b.Z):c;}
        static (Vector3,Vector3,Vector3) Face(Vector3 a,Vector3 b,Vector3 c)
        {
            a=Key(a);b=Key(b);c=Key(c);
            if(Compare(a,b)>0)(a,b)=(b,a);if(Compare(b,c)>0)(b,c)=(c,b);if(Compare(a,b)>0)(a,b)=(b,a);
            return(a,b,c);
        }
        var hidden=new HashSet<(Vector3,Vector3,Vector3)>();
        for(int i=0;i<guards.Length;i+=9)hidden.Add(Face(new(guards[i],guards[i+1],guards[i+2]),new(guards[i+3],guards[i+4],guards[i+5]),new(guards[i+6],guards[i+7],guards[i+8])));
        var visible=new List<int>(mesh.Triangles.Length);
        for(int i=0;i<mesh.Triangles.Length;i+=3)
        {
            int a=mesh.Triangles[i],b=mesh.Triangles[i+1],c=mesh.Triangles[i+2];
            if(!hidden.Contains(Face(mesh.Vertices[a],mesh.Vertices[b],mesh.Vertices[c])))
            {visible.Add(a);visible.Add(b);visible.Add(c);}
        }
        return visible.Count==mesh.Triangles.Length?mesh:new(mesh.Vertices,visible.ToArray());
    }
    internal static Data? Read(Collider collider)
    {
        if(collider.TryCast<MeshCollider>() is {} mesh&&mesh.sharedMesh is {} asset)
        {
            if(!asset.isReadable)return null;
            var v=asset.vertices.Select(v=>new Vector3(v.x,v.y,v.z)).ToArray();var t=asset.triangles.ToArray();
            return mesh.convex?(Hull(v)??new(v,t)):new(v,t);
        }
        if(collider.TryCast<BoxCollider>() is {} box)
        {
            var e=PoseMath.From(box.size)*.5f;var c=PoseMath.From(box.center);
            var v=new[]{c+new Vector3(-e.X,-e.Y,-e.Z),c+new Vector3(e.X,-e.Y,-e.Z),c+new Vector3(e.X,e.Y,-e.Z),c+new Vector3(-e.X,e.Y,-e.Z),
                c+new Vector3(-e.X,-e.Y,e.Z),c+new Vector3(e.X,-e.Y,e.Z),c+new Vector3(e.X,e.Y,e.Z),c+new Vector3(-e.X,e.Y,e.Z)};
            return new(v,new[]{0,2,1,0,3,2,4,5,6,4,6,7,0,4,7,0,7,3,1,2,6,1,6,5,0,1,5,0,5,4,3,7,6,3,6,2});
        }
        if(collider.TryCast<SphereCollider>() is {} sphere)return Round(PoseMath.From(sphere.center),sphere.radius,0,1);
        if(collider.TryCast<CapsuleCollider>() is {} cap)return Round(PoseMath.From(cap.center),cap.radius,MathF.Max(0,cap.height*.5f-cap.radius),cap.direction);
        return null;
    }
    private static Data Round(Vector3 center,float radius,float half,int axis)
    {
        var vertices=new List<Vector3>();var triangles=new List<int>();const int sides=16,rings=8;
        for(int r=0;r<=rings;r++)for(int s=0;s<sides;s++)
        {
            float a=MathF.PI*r/rings,b=MathF.PI*2*s/sides;
            var p=new Vector3(MathF.Sin(a)*MathF.Cos(b)*radius,MathF.Cos(a)*radius,MathF.Sin(a)*MathF.Sin(b)*radius);
            float offset=r<=rings/2?half:-half;
            p.Y+=offset;
            var oriented=axis==0?new Vector3(p.Y,p.X,p.Z):axis==2?new Vector3(p.X,p.Z,p.Y):p;
            vertices.Add(center+oriented);
            if(r==rings/2&&half>0)
            {
                p.Y-=2*half;
                oriented=axis==0?new Vector3(p.Y,p.X,p.Z):axis==2?new Vector3(p.X,p.Z,p.Y):p;
                vertices.Add(center+oriented);
            }
        }
        for(int r=0;r<rings;r++)for(int s=0;s<sides;s++)
        {int a=r*sides+s,b=r*sides+(s+1)%sides;triangles.AddRange(new[]{a,b,a+sides,b,b+sides,a+sides});}
        return Hull(vertices.ToArray())??new(vertices.ToArray(),triangles.ToArray());
    }
    private readonly record struct D3(double X,double Y,double Z)
    {
        internal static D3 From(Vector3 p)=>new(p.X,p.Y,p.Z);
        public static D3 operator +(D3 a,D3 b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static D3 operator -(D3 a,D3 b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static D3 operator -(D3 a)=>new(-a.X,-a.Y,-a.Z);
        public static D3 operator *(D3 a,double n)=>new(a.X*n,a.Y*n,a.Z*n);
        internal double LengthSquared()=>X*X+Y*Y+Z*Z;
        internal D3 Unit()=>this*(1/Math.Sqrt(LengthSquared()));
        internal static D3 Cross(D3 a,D3 b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        internal static double Dot(D3 a,D3 b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    }
    private readonly record struct Face(int A,int B,int C,D3 Normal,double D);
    // Incremental convex hull: shows the cooked convex shape, not the possibly
    // concave input mesh. This is cold work, once per mesh while the viewer opens.
    internal static Data? Hull(Vector3[] input)
    {
        var unique=new Dictionary<(long,long,long),Vector3>();
        foreach(var v in input)unique.TryAdd(((long)MathF.Round(v.X*100000),(long)MathF.Round(v.Y*100000),(long)MathF.Round(v.Z*100000)),v);
        var vertices=unique.Values.ToArray();var points=vertices.Select(D3.From).ToArray();if(points.Length<4)return null;
        int a=0,b=1,c=-1,d=-1;double best=0;
        for(int i=1;i<points.Length;i++){double q=(points[i]-points[a]).LengthSquared();if(q>best){best=q;b=i;}}
        best=0;
        for(int i=0;i<points.Length;i++){double q=D3.Cross(points[b]-points[a],points[i]-points[a]).LengthSquared();if(q>best){best=q;c=i;}}
        if(c<0||best<1e-16f)return null;
        var normal=D3.Cross(points[b]-points[a],points[c]-points[a]).Unit();best=0;
        for(int i=0;i<points.Length;i++){double q=Math.Abs(D3.Dot(normal,points[i]-points[a]));if(q>best){best=q;d=i;}}
        if(d<0||best<1e-6f)return null;
        var inside=(points[a]+points[b]+points[c]+points[d])*.25f;
        Face Make(int x,int y,int z)
        {
            var n=D3.Cross(points[y]-points[x],points[z]-points[x]).Unit();
            if(D3.Dot(n,inside-points[x])>0){(y,z)=(z,y);n=-n;}
            return new(x,y,z,n,D3.Dot(n,points[x]));
        }
        var faces=new List<Face>{Make(a,b,c),Make(a,d,b),Make(a,c,d),Make(b,d,c)};
        for(int i=0;i<points.Length;i++)
        {
            if(i==a||i==b||i==c||i==d)continue;
            var edges=new Dictionary<(int,int),(int A,int B,int Count)>();bool any=false;
            for(int j=faces.Count-1;j>=0;j--)
            {
                var f=faces[j];if(D3.Dot(f.Normal,points[i])-f.D<=1e-10)continue;
                any=true;faces.RemoveAt(j);
                foreach(var edge in new[]{(f.A,f.B),(f.B,f.C),(f.C,f.A)})
                {var key=edge.Item1<edge.Item2?edge:(edge.Item2,edge.Item1);if(edges.TryGetValue(key,out var old))edges[key]=(old.A,old.B,old.Count+1);else edges[key]=(edge.Item1,edge.Item2,1);}
            }
            if(any)foreach(var edge in edges.Values)if(edge.Count==1)faces.Add(Make(edge.A,edge.B,i));
        }
        return new(vertices,faces.SelectMany(f=>new[]{f.A,f.B,f.C}).ToArray());
    }
    internal static bool Hit(Vector3 origin,Vector3 direction,Vector3 a,Vector3 b,Vector3 c,out float distance,out Vector3 normal)
    {
        distance=0;var edge=b-a;var other=c-a;normal=Vector3.Cross(edge,other);
        var p=Vector3.Cross(direction,other);float det=Vector3.Dot(edge,p);
        // Physics colliders can carry either winding, including single-sided
        // native panels and negative-scale instances. Pick the nearest surface.
        if(MathF.Abs(det)<1e-9f)return false;
        var t=origin-a;float u=Vector3.Dot(t,p)/det;if(u<0||u>1)return false;
        var q=Vector3.Cross(t,edge);float v=Vector3.Dot(direction,q)/det;if(v<0||u+v>1)return false;
        distance=Vector3.Dot(other,q)/det;return distance>=0;
    }
    private static float At(Vector3 v,int i)=>i==0?v.X:i==1?v.Y:v.Z;
    internal static bool RayBounds(Vector3 origin,Vector3 dir,Vector3 min,Vector3 max,float limit)
    {
        float near=0,far=limit;
        for(int axis=0;axis<3;axis++)
        {
            float o=At(origin,axis),d=At(dir,axis);
            if(MathF.Abs(d)<1e-9f){if(o<At(min,axis)||o>At(max,axis))return false;continue;}
            float a=(At(min,axis)-o)/d,b=(At(max,axis)-o)/d;if(a>b)(a,b)=(b,a);
            near=MathF.Max(near,a);far=MathF.Min(far,b);if(near>far)return false;
        }
        return true;
    }
}
