using NVector = System.Numerics.Vector3;
namespace ERRFO;

// Pure managed geometry. Ray parameters remain WORLD metres: callers transform
// the vector without renormalising it after a non-uniform object transform.
internal static class SteelVolumeMath
{
    internal readonly record struct Span(float A,float B);
    private readonly record struct DVector(double X,double Y,double Z)
    {
        internal DVector(NVector v):this(v.X,v.Y,v.Z){}
        public static DVector operator -(DVector a,DVector b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static DVector operator -(DVector a)=>new(-a.X,-a.Y,-a.Z);
        public static DVector operator /(DVector a,double d)=>new(a.X/d,a.Y/d,a.Z/d);
        internal static DVector Cross(DVector a,DVector b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        internal static double Dot(DVector a,DVector b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
        internal double Length()=>Math.Sqrt(Dot(this,this));
    }
    internal readonly record struct Plane(double X,double Y,double Z,double D);
    internal readonly record struct Crossing(float T,int Delta);
    internal sealed class CavityMesh
    {
        private sealed record Face(DVector A,DVector AB,DVector AC,double Area,NVector Min,NVector Max);
        private sealed record Node(NVector Min,NVector Max,int Start,int Count,Node? Left,Node? Right);
        private readonly Face[] faces;
        private readonly Node root;
        internal CavityMesh(float[][] vertices,int[][] indices):this(vertices,indices,false){}
        internal CavityMesh(float[][] vertices,int[][] indices,bool open)
        {
            if(indices.Length<(open?1:4)||indices.Length>5000)throw new InvalidDataException("Crew cavity face budget");
            var v=vertices.Select(p=>p.Length==3&&p.All(float.IsFinite)?new NVector(p[0],p[1],p[2]):throw new InvalidDataException("Crew cavity vertex")).ToArray();
            faces=indices.Select(t=>
            {
                if(t.Length!=3||t.Any(i=>i<0||i>=v.Length))throw new InvalidDataException("Crew cavity index");
                var a=v[t[0]];var b=v[t[1]];var c=v[t[2]];
                var da=new DVector(a);var ab=new DVector(b)-da;var ac=new DVector(c)-da;
                return new Face(da,ab,ac,DVector.Cross(ab,ac).Length(),NVector.Min(a,NVector.Min(b,c)),NVector.Max(a,NVector.Max(b,c)));
            }).ToArray();
            root=Build(0,faces.Length);
        }
        private Node Build(int start,int count)
        {
            var min=faces[start].Min;var max=faces[start].Max;
            for(int i=start+1;i<start+count;i++){min=NVector.Min(min,faces[i].Min);max=NVector.Max(max,faces[i].Max);}
            if(count<=8)return new(min,max,start,count,null,null);
            var extent=max-min;int axis=extent.X>=extent.Y&&extent.X>=extent.Z?0:extent.Y>=extent.Z?1:2;
            Array.Sort(faces,start,count,Comparer<Face>.Create((a,b)=>Component(a.Min+a.Max,axis).CompareTo(Component(b.Min+b.Max,axis))));
            int half=count/2;return new(min,max,0,0,Build(start,half),Build(start+half,count-half));
        }
        internal void Trace(NVector origin,NVector direction,List<Crossing> events,List<Span> result)
        {
            events.Clear();Walk(root,origin,direction,events);
            events.Sort(static(a,b)=>a.T.CompareTo(b.T));int winding=0;float start=0;
            for(int i=0;i<events.Count;)
            {
                float t=events[i].T;int delta=0;
                do{delta+=events[i++].Delta;}while(i<events.Count&&Math.Abs(events[i].T-t)<2e-6f);
                int before=winding;winding+=Math.Sign(delta);
                if(before<=0&&winding>0)start=t;
                else if(before>0&&winding<=0&&t>Math.Max(start,0))result.Add(new(Math.Max(start,0),t));
            }
        }
        // This mesh is an outward query skin, not a closed solid. A front-facing
        // skin entry identifies a near-side barrier even if a moving mantlet
        // protrudes behind the casting's air boundary. The opposite exterior
        // wall is an EXIT and cannot become a mandatory second hull wall.
        internal float EntryEnd(NVector origin,NVector direction,List<Crossing> events,List<Span> steel)
            =>EntryGate(origin,direction,events,steel,float.PositiveInfinity,out _);
        internal float EntryGate(NVector origin,NVector direction,List<Crossing> events,List<Span> steel,float anchorLimit,out float first)
            =>Entries(origin,direction,events,steel,anchorLimit,out first,false);
        internal float EntryGateBounded(NVector origin,NVector direction,List<Crossing> events,List<Span> steel,float anchorLimit,out float first)
            =>Entries(origin,direction,events,steel,anchorLimit,out first,true);
        // Explicit single near-side casing entry. The reference transmission
        // shell includes a rear wall; it is not another prerequisite after
        // the ray has already entered that casing's vehicle interior.
        internal float NearestEntryGate(NVector origin,NVector direction,List<Crossing> events,List<Span> steel,float anchorLimit,out float first)
        {
            events.Clear();Walk(root,origin,direction,events);
            first=float.PositiveInfinity;float at=float.PositiveInfinity,end=0;
            foreach(var e in events)
                if(e.Delta>0&&e.T>=-.0001f&&e.T<=anchorLimit&&e.T<at)
                    foreach(var s in steel)
                        if(e.T>=s.A-.00005f&&e.T<=s.B+.00005f)
                        {at=e.T;first=s.A;end=s.B;break;}
            return end;
        }
        private float Entries(NVector origin,NVector direction,List<Crossing> events,List<Span> steel,float anchorLimit,out float first,bool bounded)
        {
            events.Clear();Walk(root,origin,direction,events);float end=0;first=float.PositiveInfinity;
            foreach(var e in events)
                if(e.Delta>0&&e.T>=-.0001f&&(!bounded||e.T<=anchorLimit))
                    foreach(var s in steel)
                        if(e.T>=s.A-.00005f&&e.T<=s.B+.00005f)
                        {end=Math.Max(end,s.B);if(e.T<=anchorLimit)first=Math.Min(first,s.A);}
            return end;
        }
        internal bool FirstHit(NVector origin,NVector direction,out float distance,out float cosine)
        {distance=1000;cosine=0;return First(root,origin,direction,ref distance,ref cosine);}
        // Retain the real triangle normal for material-entry deflection. Keep
        // the established FirstHit contract unchanged for existing callers.
        internal bool FirstSurface(NVector origin,NVector direction,float limit,out float distance,out NVector normal)
            =>FirstSurface(origin,direction,limit,out distance,out _,out normal);
        internal bool FirstSurface(NVector origin,NVector direction,float limit,out float distance,out float cosine,out NVector normal)
        {distance=limit;normal=default;cosine=0;return FirstSurface(root,origin,direction,ref distance,ref cosine,ref normal);}

        // A moving mask may have advanced between the physics hit and damage.
        // The nearest crossing backwards must be an entry on the incoming ray,
        // and the next crossing ahead an exit. Never search through a gap.
        internal bool MaskEntryNormal(NVector point,NVector direction,out NVector normal)
        {
            normal=default;
            if(!FirstSurface(point,-direction,.032f,out float back,out float facing,out var n)
                || facing>=-.0001f || back*Math.Abs(facing)>.012f)return false;
            if(!FirstSurface(point,direction,.45f,out _,out float exit,out _) || exit>=-.0001f)return false;
            normal=n;
            return true;
        }

        // Rare edge miss: find the closest point on an actual finite capture
        // triangle, within 2 world mm. Never project onto an infinite plane.
        internal bool NearSurface(NVector point,System.Numerics.Matrix4x4 worldToMesh,NVector incoming,out NVector normal)
        {
            normal=default;
            const float limit=.002f;
            worldToMesh.Translation=default;
            if(!System.Numerics.Matrix4x4.Invert(worldToMesh,out var toWorld))return false;
            var m=System.Numerics.Matrix4x4.Transpose(worldToMesh);
            var extent=limit*new NVector(NVector.TransformNormal(NVector.UnitX,m).Length(),
                NVector.TransformNormal(NVector.UnitY,m).Length(),NVector.TransformNormal(NVector.UnitZ,m).Length());
            float best=limit*limit,facing=float.NegativeInfinity;
            Near(root,point,extent,toWorld,m,incoming,ref best,ref facing,ref normal);
            return normal!=default;
        }
        private static NVector Vec(DVector v)=>new((float)v.X,(float)v.Y,(float)v.Z);
        private static float EdgeDistance2(NVector a,NVector edge)
        {
            float t=Math.Clamp(-NVector.Dot(a,edge)/edge.LengthSquared(),0,1);
            return (a+t*edge).LengthSquared();
        }
        private void Near(Node node,NVector point,NVector extent,System.Numerics.Matrix4x4 toWorld,
            System.Numerics.Matrix4x4 normalMatrix,NVector incoming,ref float best,ref float facing,ref NVector normal)
        {
            var lo=point-extent;var hi=point+extent;
            if(lo.X>node.Max.X||lo.Y>node.Max.Y||lo.Z>node.Max.Z||hi.X<node.Min.X||hi.Y<node.Min.Y||hi.Z<node.Min.Z)return;
            if(node.Count==0)
            {
                Near(node.Left!,point,extent,toWorld,normalMatrix,incoming,ref best,ref facing,ref normal);
                Near(node.Right!,point,extent,toWorld,normalMatrix,incoming,ref best,ref facing,ref normal);
                return;
            }
            for(int i=node.Start;i<node.Start+node.Count;i++)
            {
                var f=faces[i];if(f.Area<=1e-16)continue;
                var a=NVector.TransformNormal(Vec(f.A)-point,toWorld);
                var ab=NVector.TransformNormal(Vec(f.AB),toWorld);var ac=NVector.TransformNormal(Vec(f.AC),toWorld);
                var b=a+ab;var c=a+ac;var n=NVector.Cross(ab,ac);
                float n2=n.LengthSquared();if(!(n2>0))continue;
                float d=NVector.Dot(n,a);
                float dist=NVector.Dot(NVector.Cross(ab,-a),n)>=0&&NVector.Dot(NVector.Cross(c-b,-b),n)>=0&&
                    NVector.Dot(NVector.Cross(-ac,-c),n)>=0 ? d*d/n2 :
                    Math.Min(EdgeDistance2(a,ab),Math.Min(EdgeDistance2(a,ac),EdgeDistance2(b,c-b)));
                if(!(dist<=best))continue;
                var candidate=NVector.Normalize(NVector.TransformNormal(Vec(DVector.Cross(f.AB,f.AC)/f.Area),normalMatrix));
                float score=-NVector.Dot(candidate,incoming);
                if(!float.IsFinite(score)||dist==best&&score<=facing)continue;
                best=dist;facing=score;normal=candidate;
            }
        }
        private bool FirstSurface(Node node,NVector o,NVector d,ref float nearest,ref float cosine,ref NVector normal)
        {
            if(!Box(node.Min,node.Max,o,d,0,nearest))return false;
            if(node.Count==0)
            {
                bool a=FirstSurface(node.Left!,o,d,ref nearest,ref cosine,ref normal);
                return FirstSurface(node.Right!,o,d,ref nearest,ref cosine,ref normal)||a;
            }
            bool found=false;
            for(int i=node.Start;i<node.Start+node.Count;i++)
            {
                if(!Intersect(faces[i],o,d,out float t,out float facing)||t<0||t>nearest)continue;
                if(Math.Abs(t-nearest)<1e-6f&&cosine>0&&facing<0)continue;
                var n=DVector.Cross(faces[i].AB,faces[i].AC);n/=n.Length();
                normal=new((float)n.X,(float)n.Y,(float)n.Z);nearest=t;cosine=facing;found=true;
            }
            return found;
        }
        internal bool FirstEntry(NVector origin,NVector direction,float limit,out float distance)
        {distance=limit;float cosine=0;return First(root,origin,direction,ref distance,ref cosine,true);}
        private bool First(Node node,NVector o,NVector d,ref float nearest,ref float cosine,bool entryOnly=false)
        {
            if(!Box(node.Min,node.Max,o,d,0,nearest))return false;
            if(node.Count==0){bool a=First(node.Left!,o,d,ref nearest,ref cosine,entryOnly);return First(node.Right!,o,d,ref nearest,ref cosine,entryOnly)||a;}
            bool found=false;
            for(int i=node.Start;i<node.Start+node.Count;i++)
            {
                if(!Intersect(faces[i],o,d,out float t,out float facing)||t<0||t>nearest)continue;
                if(entryOnly&&facing<=0)continue;
                if(Math.Abs(t-nearest)<1e-6f&&cosine>0&&facing<0)continue;
                nearest=t;cosine=facing;found=true;
            }
            return found;
        }
        private void Walk(Node node,NVector o,NVector d,List<Crossing> result)
        {
            if(!Box(node.Min,node.Max,o,d,-100,100))return;
            if(node.Count==0){Walk(node.Left!,o,d,result);Walk(node.Right!,o,d,result);return;}
            for(int i=node.Start;i<node.Start+node.Count;i++)
            {
                if(Intersect(faces[i],o,d,out float t,out float facing))result.Add(new(t,facing>0?1:-1));
            }
        }
        private static bool Intersect(Face f,NVector origin,NVector direction,out float t,out float facing)
        {
            t=facing=0;var d=new DVector(direction);var p=DVector.Cross(d,f.AC);double det=DVector.Dot(f.AB,p);
            if(Math.Abs(det)<1e-14)return false;
            var q=new DVector(origin)-f.A;double u=DVector.Dot(q,p)/det;if(u<-.000001||u>1.000001)return false;
            var r=DVector.Cross(q,f.AB);double v=DVector.Dot(d,r)/det;if(v<-.000001||u+v>1.000001)return false;
            t=(float)(DVector.Dot(f.AC,r)/det);facing=(float)(det/Math.Max(1e-20,f.Area*d.Length()));return true;
        }
    }
    internal sealed class Cell
    {
        internal readonly NVector Min,Max,Center;
        internal readonly Plane[] Planes;
        internal Cell(float[][] points)
        {
            if(points.Length!=4||points.Any(p=>p.Length!=3||p.Any(x=>!float.IsFinite(x))))throw new InvalidDataException("Invalid steel cell");
            var v=points.Select(p=>new NVector(p[0],p[1],p[2])).ToArray();
            Min=Max=v[0];foreach(var p in v){Min=NVector.Min(Min,p);Max=NVector.Max(Max,p);}Center=(Min+Max)*.5f;
            Planes=new Plane[4];
            for(int i=0;i<4;i++)
            {
                var a=new DVector(v[(i+1)%4]);var n=DVector.Cross(new DVector(v[(i+2)%4])-a,new DVector(v[(i+3)%4])-a);double length=n.Length();
                if(length<1e-10f)throw new InvalidDataException("Degenerate steel cell");
                n/=length;double d=-DVector.Dot(n,a);if(DVector.Dot(n,new DVector(v[i]))+d>0){n=-n;d=-d;}Planes[i]=new(n.X,n.Y,n.Z,d);
            }
        }
    }
    internal sealed class Mesh
    {
        private sealed record Node(NVector Min,NVector Max,int Start,int Count,Node? Left,Node? Right);
        private readonly Cell[] cells;
        private readonly Node root;
        internal Mesh(float[][][] data)
        {
            if(data.Length is <1 or >5000)throw new InvalidDataException("Steel cell budget");
            cells=data.Select(p=>new Cell(p)).ToArray();root=Build(0,cells.Length);
        }
        private Node Build(int start,int count)
        {
            var min=cells[start].Min;var max=cells[start].Max;
            for(int i=start+1;i<start+count;i++){min=NVector.Min(min,cells[i].Min);max=NVector.Max(max,cells[i].Max);}
            if(count<=8)return new(min,max,start,count,null,null);
            var extent=max-min;int axis=extent.X>=extent.Y&&extent.X>=extent.Z?0:extent.Y>=extent.Z?1:2;
            Array.Sort(cells,start,count,Comparer<Cell>.Create((a,b)=>Component(a.Center,axis).CompareTo(Component(b.Center,axis))));
            int half=count/2;return new(min,max,0,0,Build(start,half),Build(start+half,count-half));
        }
        internal void Trace(NVector origin,NVector direction,float near,float far,List<Span> result)
            =>Walk(root,origin,direction,near,far,result);
        private void Walk(Node node,NVector o,NVector d,float near,float far,List<Span> result)
        {
            if(!Box(node.Min,node.Max,o,d,near,far))return;
            if(node.Count==0){Walk(node.Left!,o,d,near,far,result);Walk(node.Right!,o,d,near,far,result);return;}
            for(int i=node.Start;i<node.Start+node.Count;i++)
                if(Clip(cells[i].Planes,o,d,near,far,out var hit)&&hit.B-hit.A>1e-7f)result.Add(hit);
        }
    }
    private static float Component(NVector v,int axis)=>axis==0?v.X:axis==1?v.Y:v.Z;
    private static bool Box(NVector min,NVector max,NVector o,NVector d,float lo,float hi)
    {
        for(int i=0;i<3;i++)
        {
            float x=Component(o,i),v=Component(d,i),a=Component(min,i),b=Component(max,i);
            if(MathF.Abs(v)<1e-12f){if(x<a-1e-6f||x>b+1e-6f)return false;continue;}
            float t=(a-x)/v,u=(b-x)/v;if(t>u)(t,u)=(u,t);lo=Math.Max(lo,t);hi=Math.Min(hi,u);if(hi<lo)return false;
        }
        return true;
    }
    internal static bool Clip(Plane[] planes,NVector o,NVector d,float lo,float hi,out Span hit)
    {
        double low=lo,high=hi;
        foreach(var p in planes)
        {
            double a=p.X*o.X+p.Y*o.Y+p.Z*o.Z+p.D,b=p.X*d.X+p.Y*d.Y+p.Z*d.Z;
            if(Math.Abs(b)<1e-12){if(a>1e-6){hit=default;return false;}continue;}
            double t=-a/b;if(b<0)low=Math.Max(low,t);else high=Math.Min(high,t);
            if(high<low){hit=default;return false;}
        }
        hit=new((float)low,(float)high);return true;
    }
    internal static void Union(List<Span> spans)
    {
        spans.Sort(static(a,b)=>a.A.CompareTo(b.A));int count=0;
        for(int i=0;i<spans.Count;i++)
        {
            var s=spans[i];
            // Keep genuine sub-micron edge skims now that cached planes and
            // triangle intersections use double precision. No minimum armor.
            if(s.B-s.A<=1e-7f)continue;
            if(count>0&&s.A<=spans[count-1].B+1e-5f){var prior=spans[count-1];spans[count-1]=new(prior.A,Math.Max(prior.B,s.B));}
            else spans[count++]=s;
        }
        if(count<spans.Count)spans.RemoveRange(count,spans.Count-count);
    }
    // Inputs have already been unioned within each entity. Separate plates can
    // occupy overlapping intervals and still both contribute their thickness.
    // Steel is already unioned. Paid and overlapping layers occupy space once,
    // but only the new individual costs consume the incoming body allowance.
    internal static float UnchargedAir(List<Span> steel,List<Span> costs,float start,float end,float body)
    {
        float cursor=start,free=0;
        foreach(var s in steel)
        {
            if(s.B<=cursor)continue;
            float stop=Math.Min(s.A,end);
            if(stop>cursor)
            {
                if(LayerCost(costs,stop)+.00001f>=body)break;
                free+=stop-cursor;
            }
            cursor=s.B;
            if(cursor>=end)break;
        }
        if(cursor<end&&LayerCost(costs,end)+.00001f<body)free+=end-cursor;
        return free*1000;
    }
    internal static float LayerCost(List<Span> layers,float end)
    {
        float metres=0;
        foreach(var s in layers)metres+=Math.Max(0,Math.Min(end,s.B)-Math.Max(0,s.A));
        return metres*1000;
    }
    // Preserve the native nominal early gate and final virtual comparison while
    // charging the actual steel path; no shared armor field is overwritten.
    internal static float NativePenetration(float available,float required,float nominal)
        =>available>required?nominal+(available-required):0;
    // Stop at the first AIR position that is genuinely inside the crew cavity.
    // A mantlet/cheek overlap can require several intervals. The opposite wall
    // lies beyond this stop and is not a prerequisite for entering the tank.
    internal static bool Barrier(List<Span> steel,List<Span> cavities,out float millimetres,out float end)
        =>BarrierTo(steel,cavities,0,out millimetres,out end);
    internal static bool BarrierTo(List<Span> steel,List<Span> cavities,float requiredEnd,out float millimetres,out float end)
    {
        Union(steel);Union(cavities);end=float.PositiveInfinity;
        foreach(var c in cavities)
        {
            float candidate=Math.Max(requiredEnd,Math.Max(0,c.A));
            foreach(var s in steel)
            {
                if(s.B<=candidate+1e-7f)continue;
                if(s.A>candidate+2e-6f)break;
                candidate=Math.Max(candidate,s.B);
            }
            if(candidate<c.B-2e-6f)end=Math.Min(end,candidate);
        }
        bool internalHit=float.IsFinite(end);
        if(!internalHit)
        {
            // The reference entry can begin after an earlier, disconnected
            // steel fragment. Shifted intervals behind the anchor must not
            // become a negative stopping distance for the current barrier.
            end=0;
            foreach(var s in steel)if(s.B>1e-7f){end=s.B;break;}
        }
        float length=0,occupiedEnd=0;
        foreach(var s in steel)
        {
            float a=Math.Max(0,s.A),b=Math.Min(end,s.B);
            if(b>a){length+=b-a;occupiedEnd=Math.Max(occupiedEnd,b);}
        }
        // Closing an open cavity mouth is a damage gate, not extra HEAT flight
        // distance. Charge only air BETWEEN steel intervals, never trailing air.
        end=occupiedEnd;
        millimetres=length*1000;return internalHit&&length>1e-7f;
    }
}
