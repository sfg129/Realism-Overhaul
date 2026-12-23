using System.Numerics;
namespace ERRFO;

// Immutable geometry, independent of Unity and damage logic. One nearest hit
// per ORIGINAL collider, not one hit per merged shape. Pure numerical tests
// exercise this exact production implementation without loading the engine.
internal sealed class ArmorBatchTree
{
    internal readonly record struct Triangle(Vector3 A,Vector3 B,Vector3 C,int Owner,int Face);
    internal readonly record struct Contact(float Distance,float U,float V,int Triangle);
    private readonly struct Node
    {
        internal readonly Vector3 Min,Max;internal readonly int Begin,Count,Left,Right,Owner;
        internal Node(Vector3 min,Vector3 max,int begin,int count,int left,int right,int owner)
        {Min=min;Max=max;Begin=begin;Count=count;Left=left;Right=right;Owner=owner;}
    }
    internal readonly Triangle[] Triangles;
    private readonly int[] order;
    private readonly Node[] nodes;
    private sealed class AxisComparer:IComparer<int>
    {
        private readonly Triangle[] triangles;private readonly int axis;
        internal AxisComparer(Triangle[] triangles,int axis){this.triangles=triangles;this.axis=axis;}
        private float Center(int i){var t=triangles[i];return axis==0?t.A.X+t.B.X+t.C.X:axis==1?t.A.Y+t.B.Y+t.C.Y:t.A.Z+t.B.Z+t.C.Z;}
        public int Compare(int a,int b){int c=Center(a).CompareTo(Center(b));return c!=0?c:a.CompareTo(b);}
    }
    private readonly IComparer<int>[] comparers;
    internal int NodeCount=>nodes.Length;
    internal bool MayRay(Vector3 origin,Vector3 direction,float max)=>BoxRay(nodes[0].Min,nodes[0].Max,origin,direction,max);
    internal ArmorBatchTree(Triangle[] triangles)
    {
        if(triangles.Length==0)throw new InvalidDataException("Empty armor batch");
        Triangles=triangles;order=new int[triangles.Length];for(int i=0;i<order.Length;i++)order[i]=i;
        comparers=new IComparer<int>[]{new AxisComparer(triangles,0),new AxisComparer(triangles,1),new AxisComparer(triangles,2)};
        var build=new List<Node>(Math.Min(triangles.Length,checked(((triangles.Length+7)/8)*4)));Build(build,0,order.Length);nodes=build.ToArray();
    }
    private int Build(List<Node> result,int begin,int count)
    {
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        for(int i=begin;i<begin+count;i++){var t=Triangles[order[i]];min=Vector3.Min(min,Vector3.Min(t.A,Vector3.Min(t.B,t.C)));max=Vector3.Max(max,Vector3.Max(t.A,Vector3.Max(t.B,t.C)));}
        int index=result.Count;result.Add(default);
        if(count<=8)
        {
            int owner=Triangles[order[begin]].Owner;
            for(int i=begin+1;i<begin+count;i++)
                if(Triangles[order[i]].Owner!=owner){owner=-1;break;}
            result[index]=new(min,max,begin,count,-1,-1,owner);return index;
        }
        var span=max-min;int axis=span.X>=span.Y&&span.X>=span.Z?0:span.Y>=span.Z?1:2;
        Array.Sort(order,begin,count,comparers[axis]);
        int half=count/2;int left=Build(result,begin,half),right=Build(result,begin+half,count-half);
        result[index]=new(min,max,begin,0,left,right,result[left].Owner==result[right].Owner?result[left].Owner:-1);return index;
    }
    internal void Ray(Vector3 origin,Vector3 direction,float maximum,bool backfaces,Contact[] contacts,int owner=-1)
    {
        Array.Fill(contacts,new Contact(float.PositiveInfinity,0,0,-1));
        RayNode(0,origin,direction,maximum,backfaces,contacts,owner);
    }
    // The direct Collider.Raycast caller reads only this owner's slot.
    // Other callers continue to clear the full contact buffer.
    internal void RayMember(Vector3 origin,Vector3 direction,float maximum,bool backfaces,Contact[] contacts,int owner)
    {
        contacts[owner]=new Contact(float.PositiveInfinity,0,0,-1);
        RayNode(0,origin,direction,maximum,backfaces,contacts,owner);
    }
    private void RayNode(int index,Vector3 o,Vector3 d,float max,bool backfaces,Contact[] hits,int owner)
    {
        ref readonly var node=ref nodes[index];
        if(owner>=0&&node.Owner>=0&&node.Owner!=owner)return;
        if(!BoxRay(node.Min,node.Max,o,d,max))return;
        if(node.Count==0){RayNode(node.Left,o,d,max,backfaces,hits,owner);RayNode(node.Right,o,d,max,backfaces,hits,owner);return;}
        for(int i=node.Begin;i<node.Begin+node.Count;i++)
        {
            int id=order[i];var t=Triangles[id];if(owner>=0&&t.Owner!=owner)continue;
            if(Intersect(t,o,d,Math.Min(max,hits[t.Owner].Distance),backfaces,out var hit))hits[t.Owner]=hit with{Triangle=id};
        }
    }
    // Bounded contact neighborhood, no nearest-per-owner reduction. This
    // also admits edge neighbors missed by a rounded ray for ambiguity checks.
    internal int Window(Vector3 center,Vector3 extent,Span<int> ids)
    {
        int count=0;
        return Collect(0,center-extent,center+extent,ids,ref count)?count:-1;
    }
    private bool Collect(int index,Vector3 min,Vector3 max,Span<int> ids,ref int count)
    {
        ref readonly var node=ref nodes[index];
        if(min.X>node.Max.X||min.Y>node.Max.Y||min.Z>node.Max.Z||max.X<node.Min.X||max.Y<node.Min.Y||max.Z<node.Min.Z)return true;
        if(node.Count==0)return Collect(node.Left,min,max,ids,ref count)&&Collect(node.Right,min,max,ids,ref count);
        for(int i=node.Begin;i<node.Begin+node.Count;i++)
        {
            int id=order[i];var t=Triangles[id];
            var lo=Vector3.Min(Vector3.Min(t.A,t.B),t.C);var hi=Vector3.Max(Vector3.Max(t.A,t.B),t.C);
            if(min.X>hi.X||min.Y>hi.Y||min.Z>hi.Z||max.X<lo.X||max.Y<lo.Y||max.Z<lo.Z)continue;
            if(count>=ids.Length)return false;
            ids[count++]=id;
        }
        return true;
    }
    internal static bool Intersect(Triangle t,Vector3 o,Vector3 d,float max,bool backfaces,out Contact hit)
    {
        hit=default;var e1=t.B-t.A;var e2=t.C-t.A;var p=Vector3.Cross(d,e2);double det=Vector3.Dot(e1,p);
        // Relative determinant tolerance, so tiny valid triangles remain valid.
        double eps=1e-10*Math.Sqrt((double)e1.LengthSquared()*e2.LengthSquared()*d.LengthSquared());
        if(backfaces?Math.Abs(det)<=eps:det<=eps)return false;
        var s=o-t.A;double u=Vector3.Dot(s,p)/det;if(u< -1e-6||u>1.000001)return false;
        var q=Vector3.Cross(s,e1);double v=Vector3.Dot(d,q)/det;if(v< -1e-6||u+v>1.000001)return false;
        double length=Vector3.Dot(e2,q)/det;if(length<0||length>max||!double.IsFinite(length))return false;
        hit=new((float)length,(float)u,(float)v,-1);return true;
    }
    private static bool BoxRay(Vector3 min,Vector3 max,Vector3 o,Vector3 d,float limit)
    {
        double lo=0,hi=limit;
        for(int axis=0;axis<3;axis++)
        {
            double p=axis==0?o.X:axis==1?o.Y:o.Z,v=axis==0?d.X:axis==1?d.Y:d.Z;
            double a=axis==0?min.X:axis==1?min.Y:min.Z,b=axis==0?max.X:axis==1?max.Y:max.Z;
            if(Math.Abs(v)<1e-30){if(p<a-1e-6||p>b+1e-6)return false;continue;}
            double x=(a-p)/v,y=(b-p)/v;if(x>y)(x,y)=(y,x);lo=Math.Max(lo,x);hi=Math.Min(hi,y);if(lo>hi+1e-6)return false;
        }
        return true;
    }
    internal void Sphere(Vector3 world,float radius,Matrix4x4 matrix,Matrix4x4 inverse,bool[] owners)
    {
        Array.Clear(owners,0,owners.Length);
        var local=Vector3.Transform(world,inverse);
        // Sphere's local AABB under the full inverse, including nonuniform scale.
        var extent=radius*new Vector3(new Vector3(inverse.M11,inverse.M21,inverse.M31).Length(),new Vector3(inverse.M12,inverse.M22,inverse.M32).Length(),new Vector3(inverse.M13,inverse.M23,inverse.M33).Length());
        SphereNode(0,local-extent,local+extent,world,radius*radius,matrix,owners);
    }
    private void SphereNode(int index,Vector3 min,Vector3 max,Vector3 p,float r2,Matrix4x4 m,bool[] hit)
    {
        ref readonly var node=ref nodes[index];
        if(node.Owner>=0&&hit[node.Owner])return;
        if(min.X>node.Max.X||min.Y>node.Max.Y||min.Z>node.Max.Z||max.X<node.Min.X||max.Y<node.Min.Y||max.Z<node.Min.Z)return;
        if(node.Count==0){SphereNode(node.Left,min,max,p,r2,m,hit);SphereNode(node.Right,min,max,p,r2,m,hit);return;}
        for(int i=node.Begin;i<node.Begin+node.Count;i++)
        {
            var t=Triangles[order[i]];if(hit[t.Owner])continue;
            if(DistanceSquared(p,Vector3.Transform(t.A,m),Vector3.Transform(t.B,m),Vector3.Transform(t.C,m))<=r2+1e-10f)hit[t.Owner]=true;
        }
    }
    internal void Capsule(Vector3 worldA,Vector3 worldB,float radius,Matrix4x4 matrix,Matrix4x4 inverse,bool[] owners)
    {
        if(!float.IsFinite(radius)||radius<0||!Finite(worldA)||!Finite(worldB))throw new InvalidDataException("Invalid armor capsule query");
        Array.Clear(owners,0,owners.Length);
        // Work relative to the capsule, avoiding cancellation from repeatedly
        // transforming small triangles to large absolute world coordinates.
        var delta=worldB-worldA;
        var localA=Vector3.TransformNormal(worldA-matrix.Translation,inverse);
        var localB=localA+Vector3.TransformNormal(delta,inverse);
        var extent=radius*new Vector3(new Vector3(inverse.M11,inverse.M21,inverse.M31).Length(),new Vector3(inverse.M12,inverse.M22,inverse.M32).Length(),new Vector3(inverse.M13,inverse.M23,inverse.M33).Length());
        var relative=matrix;relative.Translation-=worldA;
        CapsuleNode(0,Vector3.Min(localA,localB)-extent,Vector3.Max(localA,localB)+extent,delta,radius*radius,relative,owners);
    }
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private void CapsuleNode(int index,Vector3 min,Vector3 max,Vector3 end,float radiusSquared,Matrix4x4 relative,bool[] owners)
    {
        ref readonly var node=ref nodes[index];
        if(node.Owner>=0&&owners[node.Owner])return;
        const float epsilon=1e-5f;
        if(min.X>node.Max.X+epsilon||min.Y>node.Max.Y+epsilon||min.Z>node.Max.Z+epsilon||max.X<node.Min.X-epsilon||max.Y<node.Min.Y-epsilon||max.Z<node.Min.Z-epsilon)return;
        if(node.Count==0){CapsuleNode(node.Left,min,max,end,radiusSquared,relative,owners);CapsuleNode(node.Right,min,max,end,radiusSquared,relative,owners);return;}
        for(int i=node.Begin;i<node.Begin+node.Count;i++)
        {
            var t=Triangles[order[i]];if(owners[t.Owner])continue;
            // Leaf boxes can span a large area. Discard separated triangles
            // before testing the segment against every edge and vertex.
            var a=Vector3.Transform(t.A,relative);var b=Vector3.Transform(t.B,relative);var c=Vector3.Transform(t.C,relative);
            var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
            var gap=Vector3.Max(Vector3.Zero,Vector3.Max(lo-Vector3.Max(end,Vector3.Zero),Vector3.Min(end,Vector3.Zero)-hi));
            if(gap.LengthSquared()>radiusSquared*1.00001f+1e-8f)continue;
            if(SegmentTriangleSquared(Vector3.Zero,end,a,b,c)<=radiusSquared+1e-10f)owners[t.Owner]=true;
        }
    }
    private static double Dot(Vector3 a,Vector3 b)=>(double)a.X*b.X+(double)a.Y*b.Y+(double)a.Z*b.Z;
    internal static float SegmentTriangleSquared(Vector3 p,Vector3 q,Vector3 a,Vector3 b,Vector3 c)
    {
        var ab=b-a;var ac=c-a;var direction=q-p;var normal=Vector3.Cross(ab,ac);
        double denominator=Dot(normal,direction);
        if(denominator!=0)
        {
            double fraction=Dot(normal,a-p)/denominator;
            if(fraction>=0&&fraction<=1)
            {
                var point=p+(float)fraction*direction-a;
                double aa=Dot(ab,ab),bb=Dot(ab,ac),cc=Dot(ac,ac),d=Dot(ab,point),e=Dot(ac,point),det=aa*cc-bb*bb;
                if(det>0)
                {
                    double u=(cc*d-bb*e)/det,v=(aa*e-bb*d)/det;
                    if(u>=0&&v>=0&&u+v<=1)return 0;
                }
            }
        }
        double best=SegmentSquared(p,q,a,b);
        best=Math.Min(best,SegmentSquared(p,q,b,c));best=Math.Min(best,SegmentSquared(p,q,c,a));
        float first=DistanceSquared(p,a,b,c),last=DistanceSquared(q,a,b,c);
        if(float.IsFinite(first))best=Math.Min(best,first);
        if(float.IsFinite(last))best=Math.Min(best,last);
        return (float)Math.Max(0,best);
    }
    private static double SegmentSquared(Vector3 p,Vector3 q,Vector3 a,Vector3 b)
    {
        var d=q-p;var e=b-a;var r=p-a;
        double dd=Dot(d,d),ee=Dot(e,e),er=Dot(e,r),dr=Dot(d,r),de=Dot(d,e),s,t;
        if(dd<=1e-30){s=0;t=ee<=1e-30?0:Math.Clamp(er/ee,0,1);}
        else if(ee<=1e-30){t=0;s=Math.Clamp(-dr/dd,0,1);}
        else
        {
            double det=dd*ee-de*de;s=det>0?Math.Clamp((de*er-dr*ee)/det,0,1):0;
            t=(de*s+er)/ee;
            if(t<0){t=0;s=Math.Clamp(-dr/dd,0,1);}
            else if(t>1){t=1;s=Math.Clamp((de-dr)/dd,0,1);}
        }
        double x=r.X+s*d.X-t*e.X,y=r.Y+s*d.Y-t*e.Y,z=r.Z+s*d.Z-t*e.Z;
        return x*x+y*y+z*z;
    }
    // Work in doubles from the original float coordinates. Gram determinant
    // subtraction in float is ill-conditioned on long, millimetre-wide faces.
    // Test the projected point using oriented cross products; otherwise the
    // nearest point lies on a finite edge. Degenerate faces reduce to edges.
    internal static float DistanceSquared(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
    {
        double ax=(double)a.X-p.X,ay=(double)a.Y-p.Y,az=(double)a.Z-p.Z;
        double bx=(double)b.X-p.X,by=(double)b.Y-p.Y,bz=(double)b.Z-p.Z;
        double cx=(double)c.X-p.X,cy=(double)c.Y-p.Y,cz=(double)c.Z-p.Z;
        double ux=bx-ax,uy=by-ay,uz=bz-az,vx=cx-ax,vy=cy-ay,vz=cz-az;
        double nx=uy*vz-uz*vy,ny=uz*vx-ux*vz,nz=ux*vy-uy*vx;
        double area=nx*nx+ny*ny+nz*nz;
        if(area>0&&double.IsFinite(area))
        {
            // Barycentric signed sub-areas of the origin's projection. The
            // component along n vanishes in every dot with edge-cross-n.
            double wa=((by*cz-bz*cy)*nx+(bz*cx-bx*cz)*ny+(bx*cy-by*cx)*nz);
            double wb=((cy*az-cz*ay)*nx+(cz*ax-cx*az)*ny+(cx*ay-cy*ax)*nz);
            double wc=((ay*bz-az*by)*nx+(az*bx-ax*bz)*ny+(ax*by-ay*bx)*nz);
            if(wa>=0&&wb>=0&&wc>=0)
            {double plane=ax*nx+ay*ny+az*nz;return (float)Math.Max(0,plane*plane/area);}
        }
        return (float)Math.Min(Edge(ax,ay,az,bx,by,bz),Math.Min(Edge(bx,by,bz,cx,cy,cz),Edge(cx,cy,cz,ax,ay,az)));
    }
    private static double Edge(double ax,double ay,double az,double bx,double by,double bz)
    {
        double dx=bx-ax,dy=by-ay,dz=bz-az,dd=dx*dx+dy*dy+dz*dz;
        double t=dd>0?Math.Clamp(-(ax*dx+ay*dy+az*dz)/dd,0,1):0;
        double x=ax+t*dx,y=ay+t*dy,z=az+t*dz;return x*x+y*y+z*z;
    }
}
