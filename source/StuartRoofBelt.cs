using UnityEngine;

namespace ERRFO;

internal sealed class StuartRoofBelt
{
    private const int Capacity=StuartRoofHardware.Capacity,Exposed=18,PerRow=15;
    private const float Link=.0138f;
    private static Mesh? detailed,exposed;
    private readonly Transform parent;
    private readonly Material material;
    private readonly int layer;
    private readonly bool late;
    private readonly Feed far;
    private Feed? near;
    private int count,previous;
    private float changeTime,nextDraw,nextRange;
    private bool close,show;
    private static readonly Pose[][] earlyPaths=new Pose[Capacity+1][],latePaths=new Pose[Capacity+1][];
    private readonly record struct Pose(Vector3 Point,Quaternion Rotation);

    private sealed class Feed
    {
        internal readonly SkinnedMeshRenderer Renderer;
        internal readonly Transform[] Links;
        internal int Last=-1;
        internal Feed(Transform parent,Material material,int layer,Mesh mesh,int size)
        {
            var root=M4SplitHatch.Child("ERRFO M1919 linked ammunition",parent);
            root.layer=layer;Links=new Transform[size];
            for(int i=0;i<size;i++)Links[i]=M4SplitHatch.Child("Link",root.transform).transform;
            Renderer=root.AddComponent<SkinnedMeshRenderer>();
            Renderer.sharedMesh=mesh;Renderer.sharedMaterial=material;Renderer.bones=Links;
            Renderer.rootBone=root.transform;Renderer.localBounds=mesh.bounds;Renderer.quality=SkinQuality.Bone1;
            Renderer.updateWhenOffscreen=false;Renderer.forceRenderingOff=true;
        }
    }

    internal static void Warm()
    {
        if(detailed!=null&&exposed!=null)return;
        using var reader=RoofMeshCache.Open("ERRFO.StuartBeltRound");
        var round=M4SplitHatch.ReadMesh(reader,1,"Native M1919 link");
        var v=round.vertices.ToArray();var n=round.normals.ToArray();
        var u=round.uv.ToArray();var t=round.triangles.ToArray();
        Mesh Make(int size)
        {
            var vertices=new Vector3[v.Length*size];var normals=new Vector3[vertices.Length];
            var uv=new Vector2[vertices.Length];var weights=new BoneWeight[vertices.Length];
            var indices=new int[t.Length*size];var bind=new Matrix4x4[size];
            for(int b=0;b<size;b++)
            {
                int offset=b*v.Length;
                Array.Copy(v,0,vertices,offset,v.Length);Array.Copy(n,0,normals,offset,v.Length);Array.Copy(u,0,uv,offset,v.Length);
                for(int i=offset;i<offset+v.Length;i++)weights[i]=new(){boneIndex0=b,weight0=1};
                for(int i=0;i<t.Length;i++)indices[b*t.Length+i]=t[i]+offset;
                bind[b]=Matrix4x4.identity;
            }
            var mesh=new Mesh{name="ERRFO M1919 "+size+" linked rounds"};
            if(vertices.Length>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices=vertices;mesh.normals=normals;mesh.uv=uv;mesh.triangles=indices;
            mesh.bindposes=bind;mesh.boneWeights=weights;mesh.RecalculateTangents();
            mesh.bounds=new Bounds(new(-.16f,-.09f,-.053f),new(.42f,.42f,.15f));
            RoofMeshCache.Keep(mesh);return mesh;
        }
        exposed=Make(Exposed);detailed=Make(Capacity);UnityEngine.Object.Destroy(round);
    }

    internal StuartRoofBelt(Transform parent,Material material,int layer,bool late)
    {
        Warm();this.parent=parent;this.material=material;this.layer=layer;this.late=late;
        far=new Feed(parent,material,layer,exposed!,Exposed);
    }

    private const float FeedZ=-.0542f;
    private static Pose[] Route(int count,bool late)
    {
        if(count==0)return Array.Empty<Pose>();
        var cache=late?latePaths:earlyPaths;
        if(cache[count] is {} previous)return previous;
        float bottom=late?-.108f:-.105f;
        float right=late?-.050f:-.057f;
        Vector3 Fold(int index)
        {
            int row=index/PerRow,col=index%PerRow;
            bool reverse=(row&1)!=0;
            return new(right-((reverse?PerRow-1-col:col)+(reverse?.5f:0))*Link,bottom+row*.0085f,FeedZ);
        }
        var port=new Vector3(-.0163f,.0557f,FeedZ);
        const float radius=.022f;
        var turn=port+new Vector3(-radius,-radius,0);
        const float earlyInboardClearance=.0127f;
        const int feedSegments=12,segments=36;
        var arc=new Vector3[segments+1];var lengths=new float[arc.Length];
        int loose=0;
        float best=float.MaxValue;
        Vector3 Pickup(int amount)=>amount>0?Fold(amount-1):new(right,bottom,FeedZ);
        static Vector3 Curve(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t)
        {
            float u=1-t;
            return u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
        }
        // The late box mouth is already under the native feed. On the early
        // box only, skim the receiver-side rim before dropping inside it.
        const float lateRimLift=.0028f;
        arc[0]=late?port+Vector3.up*lateRimLift:port;
        var leavePort=port+new Vector3(-.014f,0,0);
        var skirtRim=new Vector3(turn.x-earlyInboardClearance,.084f,FeedZ);
        var inside=turn-Vector3.right*earlyInboardClearance;
        for(int i=1;i<=feedSegments;i++)
        {
            float t=(float)i/feedSegments;
            float a=t*Mathf.PI*.5f;
            arc[i]=late?port+new Vector3(-radius*Mathf.Sin(a),-radius*(1-Mathf.Cos(a))+lateRimLift*(1-Mathf.SmoothStep(0,1,t)),0)
                :Curve(port,leavePort,skirtRim,inside,t);
            lengths[i]=lengths[i-1]+Vector3.Distance(arc[i-1],arc[i]);
        }
        void Cable(int amount)
        {
            var pickup=Pickup(amount);
            float drop=turn.y-pickup.y;
            var head=turn-Vector3.up*(drop*.42f);
            bool reverse=amount>0&&((amount-1)/PerRow&1)!=0;
            var tail=pickup+new Vector3(reverse?.020f:-.020f,drop*.28f,0);
            for(int i=feedSegments+1;i<arc.Length;i++)
            {
                float t=(float)(i-feedSegments)/(segments-feedSegments);
                arc[i]=Curve(turn,head,tail,pickup,t);
                if(!late)arc[i].x-=earlyInboardClearance*(1-Mathf.SmoothStep(0,1,t/.30f));
                lengths[i]=lengths[i-1]+Vector3.Distance(arc[i-1],arc[i]);
            }
        }
        for(int candidate=Math.Min(3,count);candidate<=Math.Min(count,28);candidate++)
        {
            Cable(count-candidate);
            float residual=Mathf.Abs(lengths[^1]-candidate*Link);
            if(residual<best){best=residual;loose=candidate;}
        }
        Cable(count-loose);
        var result=new Pose[count];int segment=1;
        for(int i=0;i<count;i++)
        {
            Vector3 point;float angle;
            if(i>=loose)
            {
                int index=count-1-i,row=index/PerRow,col=index%PerRow;
                point=Fold(index);angle=(row&1)==0?180:0;
                // Round the reversal at either wall without growing the box.
                float phase=(col+.5f)/PerRow;
                if(row>0&&phase<.10f)angle+=((row&1)==0?-1:1)*(1-phase/.10f)*55;
                else if(phase>.90f)angle+=((row&1)==0?1:-1)*((phase-.90f)/.10f)*55;
            }
            else
            {
                float distance=Mathf.Min(lengths[^1],i*Link);
                while(segment<segments&&lengths[segment]<distance)segment++;
                var a=arc[segment-1];var b=arc[segment];
                point=Vector3.Lerp(a,b,Mathf.InverseLerp(lengths[segment-1],lengths[segment],distance));
                angle=Mathf.Atan2(a.y-b.y,a.x-b.x)*Mathf.Rad2Deg;
            }
            result[i]=new(point,Quaternion.Euler(0,0,angle));
        }
        return cache[count]=result;
    }

    private void Draw(Feed feed,float progress)
    {
        var route=Route(count,late);
        var initial=progress<1&&previous>count?Route(previous,late):null;
        for(int i=0;i<feed.Links.Length;i++)
        {
            var link=feed.Links[i];
            if(i>=count){if(feed.Last<0||i<feed.Last)link.localScale=Vector3.zero;continue;}
            if(feed.Last<0||i>=feed.Last)link.localScale=Vector3.one;
            var (point,rotation)=route[i];
            if(initial!=null)
            {
                var (start,angle)=initial[i+previous-count];
                point=Vector3.Lerp(start,point,progress);rotation=Quaternion.Slerp(angle,rotation,progress);
            }
            link.SetLocalPositionAndRotation(point,rotation);
        }
        feed.Last=count;
    }

    internal void Hide()
    {
        far.Renderer.forceRenderingOff=true;
        if(near!=null)near.Renderer.forceRenderingOff=true;
    }

    internal void Tick(int loaded,bool visible)
    {
        loaded=Math.Clamp(loaded,0,Capacity);
        float now=Time.unscaledTime;
        if(loaded!=count){previous=count;count=loaded;changeTime=now;}
        bool display=visible&&count>0;
        if(show!=display){show=display;far.Renderer.forceRenderingOff=!show||close;if(near!=null)near.Renderer.forceRenderingOff=!show||!close;}
        if(!show)return;
        if(now>=nextRange)
        {
            nextRange=now+.50f;
            var camera=ResourcesManager.mainCamera;
            bool within=camera!=null&&(camera.transform.position-parent.position).sqrMagnitude<=(close?196:100);
            if(within&&!close&&far.Renderer.isVisible)near??=new Feed(parent,material,layer,detailed!,Capacity);
            bool next=within&&near!=null;
            if(next!=close)
            {
                close=next;far.Renderer.forceRenderingOff=close;
                if(near!=null)near.Renderer.forceRenderingOff=!close;
                (close?near!:far).Last=-1;nextDraw=0;
            }
        }
        var feed=close?near!:far;
        if(now<nextDraw||!feed.Renderer.isVisible&&feed.Last>=0)return;
        nextDraw=now+(close?1f/30:.45f);
        float progress=close&&previous>count&&previous-count<=4?Mathf.Clamp01((now-changeTime)/.065f):1;
        if(feed.Last!=count||previous!=count)Draw(feed,progress);
        if(progress>=1)previous=count;
    }
}
