using System.Diagnostics;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using static ERRFO.PhysicsValueMath;

namespace ERRFO;

// Read the same native buffer used by Physics.ContactEvent, once per physics
// scene. Copy only IDs/points; never alter physics or retain native pointers in
// the callback. Unity's own contact dispatch remains untouched.
internal static class DebrisContactBatch
{
    [StructLayout(LayoutKind.Explicit,Size=40)]
    internal struct Header
    {
        [FieldOffset(0)]internal int Body;
        [FieldOffset(4)]internal int OtherBody;
        [FieldOffset(8)]internal IntPtr Pairs;
        [FieldOffset(16)]internal uint Count;
        [FieldOffset(20)]internal ushort Flags;
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]
    internal struct Pair
    {
        [FieldOffset(0)]internal int Collider;
        [FieldOffset(4)]internal int OtherCollider;
        [FieldOffset(8)]internal IntPtr Points;
        [FieldOffset(16)]internal uint Count;
        [FieldOffset(20)]internal ushort Flags;
        [FieldOffset(22)]internal ushort Events;
    }
    [StructLayout(LayoutKind.Explicit,Size=48)]
    internal struct Point
    {
        [FieldOffset(0)]internal Vector3 Position;
        [FieldOffset(16)]internal Vector3 Normal;
    }
    internal sealed class BodyState
    {
        internal readonly Rigidbody Body;
        internal readonly Collider Collider;
        internal readonly Transform Transform;
        internal readonly int BodyId;
        internal readonly IntPtr BodyPointer,ColliderPointer;
        internal readonly bool Link;
        internal int Index=-1,Revision=-1,CarrierId,SupportId,LastSeen=-100,ObservationStep=-100;
        internal Rigidbody? Carrier;
        internal Collider? Support;
        internal Transform? SupportTransform;
        internal MachineGunDebrisSpace? Space;
        internal Action? Retire;
        internal Vector3 Previous,SweepPrevious,Point,Normal,LocalNormal,LastVelocity;
        internal float Due,StableSince,LastSupportTime,ReholdAfter,MotionTime;
        internal Vector3 MotionVelocity,LastSpin,LastLocalPosition;
        internal DebrisRestPolicy.AnchorPose RestPose,MotionPose;
        internal bool StableCandidate,HasMotionSample;
        internal float LastContactTime=float.NegativeInfinity;
        internal bool Simulating,Held;
        internal BodyState(Rigidbody body,Collider collider,bool link)
        {Body=body;Collider=collider;BodyPointer=body.Pointer;ColliderPointer=collider.Pointer;Transform=body.transform;BodyId=body.GetInstanceID();Link=link;}
    }
    private static readonly Dictionary<int,BodyState> byBody=new();
    private static readonly List<BodyState> active=new();
    private static readonly Dictionary<int,Collider> supports=new();
    private static readonly HashSet<IntPtr> scanned=new();
    private static readonly Dictionary<IntPtr,List<int>> supportOwners=new();
    private static readonly Il2CppStructArray<RaycastHit> groundHits=new(64);
    private static readonly Il2CppStructArray<RaycastHit> groundOverflow=new(256);
    private static Harmony? patch;
    private static int step;
    internal static bool Ready {get;private set;}

    internal static void Initialize()
    {
        if(Ready)return;
        var pointType=typeof(ContactPair).Assembly.GetType("UnityEngine.ContactPairPoint");
        if(!Application.unityVersion.StartsWith("2022.3.",StringComparison.Ordinal)
            ||Marshal.SizeOf<ContactPairHeader>()!=40||Marshal.SizeOf<ContactPair>()!=40
            ||(pointType!=null&&(Marshal.SizeOf(pointType)!=48
                ||Marshal.OffsetOf(pointType,"m_Position").ToInt32()!=0
                ||Marshal.OffsetOf(pointType,"m_Normal").ToInt32()!=16))
            ||IntPtr.Size!=8
            ||Marshal.OffsetOf<ContactPairHeader>("m_BodyID").ToInt32()!=0
            ||Marshal.OffsetOf<ContactPairHeader>("m_OtherBodyID").ToInt32()!=4
            ||Marshal.OffsetOf<ContactPairHeader>("m_StartPtr").ToInt32()!=8
            ||Marshal.OffsetOf<ContactPairHeader>("m_NbPairs").ToInt32()!=16
            ||Marshal.OffsetOf<ContactPairHeader>("m_Flags").ToInt32()!=20
            ||Marshal.OffsetOf<ContactPair>("m_ColliderID").ToInt32()!=0
            ||Marshal.OffsetOf<ContactPair>("m_OtherColliderID").ToInt32()!=4
            ||Marshal.OffsetOf<ContactPair>("m_StartPtr").ToInt32()!=8
            ||Marshal.OffsetOf<ContactPair>("m_NbPoints").ToInt32()!=16
            ||Marshal.OffsetOf<ContactPair>("m_Flags").ToInt32()!=20
            ||Marshal.OffsetOf<ContactPair>(nameof(ContactPair.m_Events)).ToInt32()!=22)
            throw new NotSupportedException("Native contact buffer layout changed");
        var method=AccessTools.DeclaredMethod(typeof(Physics),"OnSceneContact",new[]{typeof(PhysicsScene),typeof(IntPtr),typeof(int)})
            ??throw new MissingMethodException("Physics.OnSceneContact");
        patch=new(Plugin.Id+".debriscontacts");
        patch.Patch(method,prefix:new HarmonyMethod(typeof(DebrisContactBatch),nameof(BeforeContacts)));
        Ready=true;
        Compatibility.Report("DebrisContactBatch","native-buffer","APPLIED","central Physics.ContactEvent buffer reader; stock callbacks unchanged; no per-piece OnCollisionStay or contacts arrays");
    }
    internal static BodyState Create(Rigidbody body,Collider collider,bool link)=>new(body,collider,link);
    internal static void Start(BodyState state,MachineGunDebrisSpace? space,Action retire,bool simulate=true)
    {
        Release(state);state.Space=space;state.Carrier=space?.CarrierBody;
        state.CarrierId=state.Carrier!=null?state.Carrier.GetInstanceID():0;state.Retire=retire;
        state.Held=false;state.Support=null;state.SupportTransform=null;state.SupportId=0;state.LastSeen=state.ObservationStep=-100;
state.ReholdAfter=0;state.MotionTime=0;        state.StableCandidate=state.HasMotionSample=false;state.MotionVelocity=state.LastSpin=state.LastLocalPosition=default;
        state.RestPose=state.MotionPose=default;
        state.LastContactTime=float.NegativeInfinity;
        state.Previous=state.Body.position;state.Simulating=simulate||!DebrisSettings.Physics;state.Due=0;state.Revision=-1;
        bool first=active.Count==0;
        state.Index=active.Count;active.Add(state);byBody[state.BodyId]=state;
        if(space!=null)RegisterSpace(space);
        Apply(state);
        // Ejection can occur after the central FixedUpdate, before simulation.
        if(first&&DebrisSettings.Physics&&Time.inFixedTimeStep)
        {
            VehicleMotionFrames.SyncAll(VehicleMotionFrames.Role.Debris);
        }
    }
    internal static void RegisterSpace(MachineGunDebrisSpace space)
    {
        if(!scanned.Add(space.Owner.Pointer))return;
        var ids=new List<int>();
        foreach(var collider in space.Owner.GetComponentsInChildren<Collider>(true))
            if(collider!=null){int id=collider.GetInstanceID();supports[id]=collider;ids.Add(id);}
        foreach(var collider in VehicleMotionFrames.SupportColliders(space.Owner))
            if(collider!=null){int id=collider.GetInstanceID();supports[id]=collider;if(!ids.Contains(id))ids.Add(id);}
        supportOwners[space.Owner.Pointer]=ids;
    }
    internal static int RegisterSupport(Vehicle owner,Collider collider)
    {
        int id=collider.GetInstanceID();supports[id]=collider;
        if(!supportOwners.TryGetValue(owner.Pointer,out var list))supportOwners[owner.Pointer]=list=new();
        if(!list.Contains(id))list.Add(id);
        return id;
    }
    internal static void UnregisterSupport(IntPtr owner,int id)
    {
        supports.Remove(id);
        if(supportOwners.TryGetValue(owner,out var ids))ids.Remove(id);
    }
    internal static void ActiveOwners(HashSet<IntPtr> result)
    {
        result.Clear();
        foreach(var state in active)
            if(state.Simulating&&!state.Held&&state.Space?.Owner is {} owner&&owner!=null)result.Add(owner.Pointer);
    }
    internal static void ForgetSpace(IntPtr owner)
    {
        if(supportOwners.Remove(owner,out var ids))foreach(int id in ids)supports.Remove(id);
        scanned.Remove(owner);DebrisSurfaceSweep.Forget(owner);
    }
    internal static void Release(BodyState state)
    {
        if(state.Index<0)return;
        int last=active.Count-1,index=state.Index;
        if(index!=last){var moved=active[last];active[index]=moved;moved.Index=index;}
        active.RemoveAt(last);byBody.Remove(state.BodyId);state.Index=-1;state.Retire=null;state.Space=null;state.Carrier=null;
        if(state.Transform!=null&&(state.Held||state.Transform.parent!=null))state.Transform.SetParent(null,true);
        state.Held=false;state.Support=null;state.SupportTransform=null;
    }
    internal static void SetSimulating(BodyState state,bool value)
    {
        bool next=value||!DebrisSettings.Physics;
        if(state.Simulating!=next)
        {
            DebrisSurfaceSweep.Seed(state.Body,state.Space,ref state.SweepPrevious);
            ResetCandidate(state);state.LastContactTime=float.NegativeInfinity;
        }
        state.Simulating=next;
    }
    private static void Apply(BodyState state)
    {
        state.Revision=DebrisSettings.Revision;
        if(state.Held&&DebrisSettings.Mutual)Wake(state);
        MachineGunDebrisBudget.ConfigureCollision(state.Collider);
        bool physics=DebrisSettings.Physics;
        if(state.Collider.providesContacts!=physics)state.Collider.providesContacts=physics;
        if(state.Collider.enabled!=physics)state.Collider.enabled=physics;
        if(!DebrisSettings.Physics)
        {
            if(state.Held){Wake(state);}
            state.Simulating=true;state.Body.detectCollisions=false;state.Body.isKinematic=false;
            state.Body.collisionDetectionMode=CollisionDetectionMode.Discrete;
            state.Previous=state.Body.position;
        }
        else if(!state.Held&&state.Simulating)
        {
            if(state.Body.isKinematic)state.Body.isKinematic=false;
            if(!state.Body.detectCollisions)state.Body.detectCollisions=true;
            var mode=state.Carrier!=null?CollisionDetectionMode.ContinuousSpeculative:CollisionDetectionMode.Discrete;
            if(state.Body.collisionDetectionMode!=mode)state.Body.collisionDetectionMode=mode;
        }
        DebrisSurfaceSweep.Seed(state.Body,state.Space,ref state.SweepPrevious);
    }
    private static void BeforeContacts(IntPtr __1,int __2)
    {
        if(!Ready||!DebrisSettings.Physics||DebrisSettings.Mutual||active.Count==0||__1==IntPtr.Zero||__2<=0)return;
        try{Read(__1,__2);}
        catch(Exception e){Compatibility.Error("DebrisContactBatch","contact buffer",e);}
    }
    internal static unsafe void Read(IntPtr buffer,int count)
    {
        if(count<0||count>1048576)throw new InvalidDataException("Unexpected contact header count");
        var data=(Header*)buffer;
        for(int i=0;i<count;i++)
        {
            ref var header=ref data[i];if((header.Flags&3)!=0)continue;
            byBody.TryGetValue(header.Body,out var first);byBody.TryGetValue(header.OtherBody,out var second);
            bool a=Eligible(first)&&Matches(first!,header.OtherBody);
            bool b=Eligible(second)&&Matches(second!,header.Body);
            if(!a&&!b)continue;
            if(header.Count>65536||header.Pairs==IntPtr.Zero)continue;
            var list=(Pair*)header.Pairs;
            for(int j=0;j<header.Count;j++)
            {
                ref var pair=ref list[j];
                // providesContacts can supply points without legacy message
                // notification bits when no per-piece callback is installed.
                if((pair.Flags&3)!=0||((pair.Events&16)!=0&&(pair.Events&12)==0)||pair.Count>65536||pair.Points==IntPtr.Zero)continue;                var contacts=(Point*)pair.Points;
                for(int k=0;k<pair.Count;k++)
                {
                    var point=contacts[k];                    bool flip=(pair.Flags&32)!=0;
                    if(a)Observe(first!,header.OtherBody,pair.OtherCollider,point.Position,flip?Scale(point.Normal,-1):point.Normal);
                    if(b)Observe(second!,header.Body,pair.Collider,point.Position,flip?point.Normal:Scale(point.Normal,-1));
                }
            }
        }
    }
    private static bool Eligible(BodyState? state)=>state is {Simulating:true,Held:false}&&state.CarrierId!=0;
    private static bool Matches(BodyState state,int body)=>state.CarrierId==body||state.Space is {} space&&VehicleMotionFrames.BelongsTo(body,space.Owner.Pointer);
    private static void Observe(BodyState state,int otherBody,int collider,Vector3 point,Vector3 normal)
    {
        // Read already verified this header's actor/owner association once;
        // do not repeat a dictionary lookup for every individual contact point.
        if(state.ObservationStep==step&&Math.Abs(normal.y)<=Math.Abs(state.Normal.y))return;
        state.ObservationStep=step;state.SupportId=collider;state.Point=point;state.Normal=normal;
    }
    internal static void UpdateWithinFixedStep()
    {
        step++;
        if(active.Count==0||!DebrisSettings.Physics)
        {
            VehicleMotionFrames.PruneExpired();
        }
        else
        {
            VehicleMotionFrames.SyncAll(VehicleMotionFrames.Role.Debris);
        }
        if(active.Count==0)return;
        float now=Time.fixedTime;
        try
        {
            for(int i=active.Count-1;i>=0;i--)
            {
                var state=active[i];if(!MotionObjectLife.Live(state.Body,state.BodyPointer)||!MotionObjectLife.Live(state.Collider,state.ColliderPointer)){Release(state);continue;}
                if(state.Revision!=DebrisSettings.Revision)Apply(state);
                if(!state.Simulating)continue;
                if(!DebrisSettings.Physics){CheckGround(state);continue;}
                if(state.Held){CheckSupport(state,now);continue;}
                if(state.Space is {} space&&space.Owner!=null)
                {
                    if(state.ObservationStep!=step-1)DebrisSurfaceSweep.Recover(state.Body,state.Collider,space,ref state.SweepPrevious);
                    else{DebrisSurfaceSweep.Seed(state.Body,space,ref state.SweepPrevious);}
                }
                // Mutual contacts require live rigidbodies. Let native sleep keep
                // resting pieces cheap, instead of detaching their colliders.
                if(DebrisSettings.Mutual)continue;
                if(state.ObservationStep!=step-1){ResetCandidate(state);continue;}
                if(now<state.Due)continue;
                state.Due=now+DebrisRestPolicy.SampleSeconds;
                if(now<state.ReholdAfter)
                {ResetCandidate(state);continue;}
                TryHold(state,now);
            }
        }
        catch(Exception e){Compatibility.Error("DebrisContactBatch","central update",e);}
    }
    private static void ResetCandidate(BodyState state)
    {state.StableCandidate=state.HasMotionSample=false;state.LastSeen=-100;}
    private static bool InOpening(BodyState state,Vector3 position)
    {
        if(state.Space?.VehicleSurfaces.Hatch is not {} hatch||hatch.Frame==null||hatch.IsOpen?.Invoke()==false)return false;
        var local=DebrisStepCache.LocalPoint(hatch.Frame,position);
        return hatch.Contains(local)&&Math.Abs(local.y-hatch.Centre.y)<.15f;
    }
    private static void TryHold(BodyState state,float now)
    {
        var root=state.Space?.OwnerTransform;
        if(state.Carrier==null||root==null||!supports.TryGetValue(state.SupportId,out var support)||!DebrisStepCache.ValidSupport(support))
        {ResetCandidate(state);return;}
        if(state.Support!=support||now-state.LastContactTime>.24f)
        {state.Support=support;state.SupportTransform=VehicleMotionFrames.SupportFrame(support);ResetCandidate(state);}
        state.LastContactTime=now;state.LastSeen=step;
        var frame=state.SupportTransform!;var position=state.Body.position;
        var normal=Unit(state.Normal);if(Dot(normal,Sub(position,state.Point))<0)normal=Scale(normal,-1);
        var velocity=DebrisStepCache.PointVelocity(state.Carrier,position);
        var spin=state.Body.angularVelocity;
        float relativeSquared=Square(Sub(state.Body.velocity,velocity));
        float spinSquared=Square(Sub(spin,DebrisStepCache.AngularVelocity(state.Carrier)));
        var pose=DebrisStepCache.RelativePose(frame,root);
        float elapsed=now-state.MotionTime;
        var acceleration=state.HasMotionSample&&elapsed>0?Scale(Sub(velocity,state.MotionVelocity),1/elapsed):default;
        state.MotionVelocity=velocity;state.MotionTime=now;state.HasMotionSample=true;
        string? reject=null;
        if(!pose.Valid||state.StableCandidate&&!state.RestPose.Near(pose)){reject="support-motion";}
        else if(InOpening(state,position)){reject="opening";}
        else if(!DebrisRestPolicy.Quiet(relativeSquared,spinSquared)){reject="speed-spin";}
        else if(!DebrisRestPolicy.Supported(normal,acceleration,true,out _,out _)){reject="force";}
        if(reject!=null){state.StableCandidate=false;return;}
        if(!state.StableCandidate){state.StableCandidate=true;state.StableSince=now;state.RestPose=pose;}
        if(now-state.StableSince<DebrisRestPolicy.StableSeconds)return;
        state.Body.detectCollisions=false;state.Body.interpolation=RigidbodyInterpolation.None;state.Body.isKinematic=true;
        state.Transform.SetParent(frame,true);state.LocalNormal=DebrisStepCache.Direction(frame,normal,true);
        state.LastVelocity=velocity;state.LastSpin=spin;state.LastSupportTime=now;
        state.LastLocalPosition=DebrisStepCache.LocalPoint(root,state.Transform.position);state.MotionPose=pose;
state.StableCandidate=false;
        state.Held=true;    }
    private static void CheckSupport(BodyState state,float now)
    {
        var root=state.Space?.OwnerTransform;
        if(state.Support is not {} support||!DebrisStepCache.ValidSupport(support)||state.SupportTransform==null||state.Carrier==null||root==null)
        {Wake(state,"missing-support");return;}
        var normal=Unit(DebrisStepCache.Direction(state.SupportTransform,state.LocalNormal));
        var position=state.Transform.position;var local=DebrisStepCache.LocalPoint(root,position);
        var pose=DebrisStepCache.RelativePose(state.SupportTransform,root);
        bool moved=!state.RestPose.Near(pose);
        var velocity=DebrisStepCache.PointVelocity(state.Carrier,position);
        var spin=DebrisStepCache.AngularVelocity(state.Carrier);
        float elapsed=now-state.LastSupportTime;
        // Owner-relative displacement cancels hull translation/rotation. Only a
        // genuinely moving turret/hatch supplies this extra release velocity.
        if(moved&&pose.Valid&&state.MotionPose.Valid&&elapsed>0)
        {
            var displacement=DebrisStepCache.WorldVector(root,Sub(local,state.LastLocalPosition));
            var angular=DebrisRestPolicy.AngularDelta(state.MotionPose.Rotation,pose.Rotation,elapsed);
            if(DebrisRestPolicy.TransferMotion(displacement,angular,elapsed))
            {
                velocity=Add(velocity,Scale(displacement,1/elapsed));
                spin=Add(spin,DebrisStepCache.Direction(root,angular));
            }
        }
        var acceleration=elapsed>0?Scale(Sub(velocity,state.LastVelocity),1/elapsed):default;
        if(DebrisRestPolicy.Finite(velocity))state.LastVelocity=velocity;
        if(DebrisRestPolicy.Finite(spin))state.LastSpin=spin;
        state.LastSupportTime=now;state.LastLocalPosition=local;state.MotionPose=pose;
        bool supported=DebrisRestPolicy.Supported(normal,acceleration,false,out float load,out float tangentSquared);
        bool opening=InOpening(state,position);
        if(opening||moved||!supported)
        {
            Wake(state,opening?"opening":moved?"support-motion":load<=.1f?"no-load":"tilt-acceleration",acceleration,normal.y,load,tangentSquared);
        }
    }
    private static void Wake(BodyState state,string reason="settings",Vector3 acceleration=default,float normalY=1,float load=0,float tangentSquared=0)
    {
        state.Transform.SetParent(null,true);state.Body.isKinematic=false;state.Body.detectCollisions=DebrisSettings.Physics;
        state.Body.interpolation=RigidbodyInterpolation.Interpolate;state.Body.velocity=state.LastVelocity;
        state.Body.angularVelocity=state.LastSpin;state.Body.WakeUp();
        state.ReholdAfter=Time.fixedTime+DebrisRestPolicy.ReholdDelay;state.Due=0;ResetCandidate(state);
        state.Held=false;state.LastSeen=-100;state.LastContactTime=float.NegativeInfinity;        DebrisSurfaceSweep.Seed(state.Body,state.Space,ref state.SweepPrevious);
    }
    private static void CheckGround(BodyState state)
    {
        var current=state.Body.position;var delta=Sub(current,state.Previous);var start=Add(state.Previous,V(0,.006f,0));
        var end=Sub(current,V(0,.006f,0));state.Previous=current;
        if(Square(delta)<1e-10f)return;var travel=Sub(end,start);float length=MathF.Sqrt(Square(travel));var ray=new Ray(start,Scale(travel,1/length));
var buffer=groundHits;int count=Physics.RaycastNonAlloc(ray,buffer,length,Physics.DefaultRaycastLayers&~(1<<MachineGunDebrisBudget.Layer),QueryTriggerInteraction.Ignore);
        if(count==buffer.Length){buffer=groundOverflow;count=Physics.RaycastNonAlloc(ray,buffer,length,Physics.DefaultRaycastLayers&~(1<<MachineGunDebrisBudget.Layer),QueryTriggerInteraction.Ignore);}
        for(int i=0;i<count;i++)
        {
            var collider=buffer[i].collider;if(collider==null||collider.GetComponentInParent<Vehicle>()!=null||collider.GetComponentInParent<Soldier>()!=null)continue;
state.Retire?.Invoke();return;
        }
    }
    internal static void Clear()
    {
        while(active.Count>0)Release(active[^1]);supports.Clear();scanned.Clear();supportOwners.Clear();DebrisSurfaceSweep.Clear();
        byBody.Clear();step=0;
    }
    internal static void Shutdown()
    {
        Ready=false;
        try{Clear();}
        finally{if(patch!=null){patch.UnpatchSelf();patch=null;}}
    }
}
