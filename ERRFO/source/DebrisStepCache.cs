using UnityEngine;

namespace ERRFO;

// Snapshots live only inside one uninterrupted central fixed-step callback.
// Never reuse by frameCount/fixedTime: other scripts may move a turret between
// callbacks carrying the same timestamp. Piece positions are never cached.
internal static class DebrisStepCache
{
    private sealed class Frame
    {
        internal Matrix4x4 World,Local;
        internal Quaternion Rotation;
        internal Vector3 Position;
        internal bool HasWorld,HasLocal,HasRotation;
        internal void Reset()=>HasWorld=HasLocal=HasRotation=false;
    }
    private readonly struct Motion
    {
        internal readonly Vector3 Velocity,Angular,Centre;
        internal Motion(Rigidbody body)
        {Velocity=body.velocity;Angular=body.angularVelocity;Centre=body.worldCenterOfMass;}
        internal Vector3 At(Vector3 p)
        {
            float x=p.x-Centre.x,y=p.y-Centre.y,z=p.z-Centre.z;
            return PhysicsValueMath.V(Velocity.x+Angular.y*z-Angular.z*y,
                Velocity.y+Angular.z*x-Angular.x*z,Velocity.z+Angular.x*y-Angular.y*x);
        }
    }
    // The same retained component is reused by many pieces in one callback.
    // Distinct wrappers are safe cache misses. No GC handle or Unity equality
    // query on a hit. All references are released by the outermost scope.
    private static readonly Dictionary<Transform,Frame> frames=new(ReferenceEqualityComparer.Instance);
    private static readonly List<Frame> pool=new();
    private static readonly Dictionary<Rigidbody,Motion> motions=new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<Collider,bool> supports=new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<(IntPtr,IntPtr),DebrisRestPolicy.AnchorPose> relativePoses=new();
    private static int depth,used;
    internal readonly struct Scope:IDisposable
    {
        private readonly bool entered;
        internal Scope(bool entered)=>this.entered=entered;
        public void Dispose(){if(entered)End();}
    }
    internal static Scope Begin()
    {
        if(depth++==0){used=0;}
        return new(true);
    }
    private static void End()
    {
        if(--depth!=0)return;
        frames.Clear();motions.Clear();supports.Clear();relativePoses.Clear();
    }
    private static Frame Get(Transform source)
    {
        if(frames.TryGetValue(source,out var old)){return old;}
        if(used==pool.Count)pool.Add(new());
        var entry=pool[used++];entry.Reset();frames.Add(source,entry);return entry;
    }
    internal static Vector3 LocalPoint(Transform frame,Vector3 point)
    {
        if(depth==0)return frame.InverseTransformPoint(point);
        var entry=Get(frame);
        if(!entry.HasLocal){entry.Local=frame.worldToLocalMatrix;entry.HasLocal=true;}
        return PhysicsValueMath.Point(entry.Local,point);
    }
    internal static Vector3 WorldPoint(Transform frame,Vector3 point)
    {
        if(depth==0)return frame.TransformPoint(point);
        var entry=Get(frame);
        if(!entry.HasWorld){entry.World=frame.localToWorldMatrix;entry.HasWorld=true;}
        return PhysicsValueMath.Point(entry.World,point);
    }
    internal static Vector3 Direction(Transform frame,Vector3 direction,bool inverse=false)
    {
        if(depth==0)return inverse?frame.InverseTransformDirection(direction):frame.TransformDirection(direction);
        var entry=Get(frame);
        ReadPose(frame,entry);
        var q=entry.Rotation;
        // TransformDirection ignores scale, including mirrored parents.
        if(inverse)q=new(){x=-q.x,y=-q.y,z=-q.z,w=q.w};
        return PhysicsValueMath.Rotate(q,direction);
    }
    private static void ReadPose(Transform frame,Frame entry)
    {
        if(entry.HasRotation)return;
        frame.GetPositionAndRotation(out entry.Position,out entry.Rotation);entry.HasRotation=true;    }
    internal static DebrisRestPolicy.AnchorPose RelativePose(Transform frame,Transform root)
    {
        var frameId=frame.Pointer;var rootId=root.Pointer;
        if(frameId==rootId)return new(default,new(){w=1});
        var key=(frameId,rootId);
        if(depth>0&&relativePoses.TryGetValue(key,out var old)){return old;}
        Vector3 position;Quaternion rotation,rootRotation;
        if(depth>0){var a=Get(frame);var b=Get(root);ReadPose(frame,a);ReadPose(root,b);position=a.Position;rotation=a.Rotation;rootRotation=b.Rotation;}
        else{frame.GetPositionAndRotation(out position,out rotation);rootRotation=root.rotation;}
        var inverse=new Quaternion{x=-rootRotation.x,y=-rootRotation.y,z=-rootRotation.z,w=rootRotation.w};
        var result=new DebrisRestPolicy.AnchorPose(LocalPoint(root,position),DebrisRestPolicy.Multiply(inverse,rotation));
        if(depth>0){relativePoses.Add(key,result);}return result;
    }
    internal static Vector3 WorldVector(Transform frame,Vector3 vector)
    {
        Matrix4x4 m;
        if(depth==0)m=frame.localToWorldMatrix;
        else{var entry=Get(frame);if(!entry.HasWorld){entry.World=frame.localToWorldMatrix;entry.HasWorld=true;}m=entry.World;}
        return PhysicsValueMath.V(m.m00*vector.x+m.m01*vector.y+m.m02*vector.z,
            m.m10*vector.x+m.m11*vector.y+m.m12*vector.z,m.m20*vector.x+m.m21*vector.y+m.m22*vector.z);
    }
    internal static Vector3 AngularVelocity(Rigidbody body)
    {
        if(depth==0)return body.angularVelocity;
        if(!motions.TryGetValue(body,out var motion)){motion=new(body);motions.Add(body,motion);}        return motion.Angular;
    }
    internal static Vector3 PointVelocity(Rigidbody body,Vector3 point)
    {
        if(depth==0)return body.GetPointVelocity(point);
        if(!motions.TryGetValue(body,out var motion))
        {motion=new(body);motions.Add(body,motion);}
        return motion.At(point);
    }
    internal static bool ValidSupport(Collider support)
    {
        if(depth==0)return support!=null&&support.enabled&&support.gameObject.activeInHierarchy;
        var id=support;
        if(supports.TryGetValue(id,out bool old)){return old;}
        bool valid=support!=null&&support.enabled&&support.gameObject.activeInHierarchy;
        supports.Add(id,valid);return valid;
    }
    
}

// Unity's generated value-type operators cross the IL2CPP boundary too. Keep
// hot arithmetic managed; the authoritative transforms/velocities stay native.
internal static class PhysicsValueMath
{
    internal static Vector3 V(float x,float y,float z)=>new(){x=x,y=y,z=z};
    internal static Vector3 Add(Vector3 a,Vector3 b)=>V(a.x+b.x,a.y+b.y,a.z+b.z);
    internal static Vector3 Sub(Vector3 a,Vector3 b)=>V(a.x-b.x,a.y-b.y,a.z-b.z);
    internal static Vector3 Scale(Vector3 a,float k)=>V(a.x*k,a.y*k,a.z*k);
    internal static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    internal static float Square(Vector3 a)=>Dot(a,a);
    internal static Vector3 Unit(Vector3 a)
    {float length=MathF.Sqrt(Square(a));return length>1e-5f?Scale(a,1/length):default;}
    internal static Vector3 Point(Matrix4x4 m,Vector3 p)=>V(
        m.m00*p.x+m.m01*p.y+m.m02*p.z+m.m03,
        m.m10*p.x+m.m11*p.y+m.m12*p.z+m.m13,
        m.m20*p.x+m.m21*p.y+m.m22*p.z+m.m23);
    internal static Vector3 Rotate(Quaternion q,Vector3 p)
    {
        float x=q.x*2,y=q.y*2,z=q.z*2;
        float xx=q.x*x,yy=q.y*y,zz=q.z*z,xy=q.x*y,xz=q.x*z,yz=q.y*z,wx=q.w*x,wy=q.w*y,wz=q.w*z;
        return V((1-yy-zz)*p.x+(xy-wz)*p.y+(xz+wy)*p.z,
            (xy+wz)*p.x+(1-xx-zz)*p.y+(yz-wx)*p.z,
            (xz-wy)*p.x+(yz+wx)*p.y+(1-xx-yy)*p.z);
    }
    internal static bool SamePosition(Vector3 a,Vector3 b)=>Square(Sub(a,b))<1e-12f;
    internal static bool ExactRotation(Quaternion a,Quaternion b)
        => (a.x==b.x&&a.y==b.y&&a.z==b.z&&a.w==b.w)||(a.x==-b.x&&a.y==-b.y&&a.z==-b.z&&a.w==-b.w);
    internal static bool SameRotation(Quaternion a,Quaternion b)=>ExactRotation(a,b)||MathF.Abs(a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w)>=1f-1e-7f;
}
