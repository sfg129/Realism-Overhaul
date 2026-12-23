using System.Reflection;
using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N = System.Numerics;

namespace ERRFO;

internal sealed class AircraftProtectionShape
{
    internal N.Matrix4x4 RootToShape;
    internal N.Vector3 Center,Half;
    internal float Radius,Height;
    internal int Axis,Kind; // box / sphere / capsule
    internal float SkinArmor;
    internal AircraftProtectionStructure Structure = null!;
    internal AircraftProtectionStructure? ProjectileStructure;
    internal bool Intersect(N.Vector3 origin,N.Vector3 direction,out float enter,out float exit)
    {
        var o=N.Vector3.Transform(origin,RootToShape);var d=N.Vector3.TransformNormal(direction,RootToShape);
        bool hit=Kind==0 ? AircraftProtectionMath.Box(o,d,Center,Half,out enter,out exit)
            : Kind==1 ? AircraftProtectionMath.Sphere(o,d,Center,Radius,out enter,out exit)
            : AircraftProtectionMath.Capsule(o,d,Center,Radius,Height,Axis,out enter,out exit);
        return hit && exit>=0;
    }
}
internal sealed class AircraftProtectionStructure
{
    internal VehicleDamagableDetachablePart? Detachable;
    internal string Name = "hull";
    internal bool Glazing;
    internal bool Live => Detachable is null || Detachable == null || !Detachable.IsDetached();
}
internal readonly record struct AircraftStructureSpan(AircraftProtectionStructure Structure,float Enter,float Exit,float SkinArmor=0);
// A lease owns all ray scratch until the caller has finished damage callbacks.
// Nested hits/blasts rent a different lease. Oversize leases are not retained.
internal sealed class AircraftStructureSpans : List<AircraftStructureSpan>,IDisposable
{
    private static readonly Stack<AircraftStructureSpans> pool=new();
    internal readonly List<AircraftStructureSpan> Raw=new(32),ArmorSpans=new(32),Solid=new(32);
    internal readonly List<ProtectionLayer> Panels=new(32),LayerWork=new(64),LayerResult=new(64);
    internal readonly List<float> Exterior=new(16);
    internal readonly HashSet<AircraftProtectionStructure> Done=new(),Previous=new();
    private bool leased;
    internal static AircraftStructureSpans Rent()
    {AircraftStructureSpans value;if(pool.Count>0){value=pool.Pop();}else{value=new();}value.leased=true;return value;}
    public void Dispose()
    {if(!leased)return;leased=false;Clear();Raw.Clear();ArmorSpans.Clear();Solid.Clear();Panels.Clear();LayerWork.Clear();LayerResult.Clear();Exterior.Clear();Done.Clear();Previous.Clear();if(pool.Count<8&&Capacity<=8192&&Raw.Capacity<=8192&&ArmorSpans.Capacity<=8192&&Panels.Capacity<=8192&&LayerWork.Capacity<=8192&&LayerResult.Capacity<=8192)pool.Push(this);}
}
internal sealed class AircraftProtectionProfile
{
    internal VehiclePlane Plane = null!;
    internal AircraftArmorPanel[] Panels = null!;
    internal AircraftProtectionShape[] Shapes = null!;
    internal readonly AircraftProtectionStructure Hull = new();
    internal readonly AircraftProtectionStructure WingCenter = new(){Name="wing center"};
    internal InternalVehiclePart[] Internals = null!;
    internal AircraftCriticalVolume[] CriticalVolumes = Array.Empty<AircraftCriticalVolume>();
    private static readonly Comparison<AircraftStructureSpan> ByEnter=(a,b)=>a.Enter.CompareTo(b.Enter);
    private static readonly Comparison<ProtectionLayer> ByDistance=(a,b)=>a.Distance.CompareTo(b.Distance);
    private static void Merge(List<AircraftStructureSpan> raw,List<AircraftStructureSpan> result,bool armor)
    {
        // Preserve GroupBy's first-seen structure ordering, stable enter sort,
        // and first skin value of a merged structural interval.
        for(int i=0;i<raw.Count;i++)
        {
            var key=raw[i];bool seen=false;
            for(int j=0;j<i;j++)if(ReferenceEquals(raw[j].Structure,key.Structure)&&(!armor||raw[j].SkinArmor.Equals(key.SkinArmor))){seen=true;break;}
            if(seen)continue;
            var current=default(AircraftStructureSpan);bool has=false;
            // Selecting the next entry in original order avoids unstable sort
            // tie changes for equal entries with different skin values.
            float last=float.NegativeInfinity;int lastIndex=-1;
            while(true)
            {
                int next=-1;
                for(int j=0;j<raw.Count;j++)
                {var x=raw[j];if(!ReferenceEquals(x.Structure,key.Structure)||armor&&!x.SkinArmor.Equals(key.SkinArmor))continue;if(lastIndex>=0&&(x.Enter.CompareTo(last)<0||x.Enter.CompareTo(last)==0&&j<=lastIndex))continue;if(next<0||x.Enter.CompareTo(raw[next].Enter)<0)next=j;}
                if(next<0)break;var span=raw[next];last=span.Enter;lastIndex=next;
                if(!has){current=span;has=true;}else if(span.Enter<=current.Exit+.025f)current=current with{Exit=MathF.Max(current.Exit,span.Exit)};
                else {result.Add(current);current=span;}
            }
            if(has)result.Add(current);
        }
        // Stable insertion sort: identical distances keep legacy group order.
        for(int i=1;i<result.Count;i++){var x=result[i];int j=i;while(j>0&&result[j-1].Enter.CompareTo(x.Enter)>0){result[j]=result[j-1];j--;}result[j]=x;}
    }
    internal AircraftStructureSpans Spans(N.Vector3 origin,N.Vector3 direction,bool projectile=false)
    {
        var lease=AircraftStructureSpans.Rent();
        try
        {
            foreach(var shape in Shapes)if(shape.Structure.Live&&shape.Intersect(origin,direction,out float a,out float b))lease.Raw.Add(new(projectile?shape.ProjectileStructure??shape.Structure:shape.Structure,a,b,shape.SkinArmor));
            Merge(lease.Raw,lease,false);Merge(lease.Raw,lease.ArmorSpans,true);
            foreach(var x in lease)if(!x.Structure.Glazing&&x.Exit>=.005f)lease.Solid.Add(x);
            foreach(var panel in Panels)if(panel.Intersect(origin,direction,out var layer)){lease.Panels.Add(layer);if(panel.Exterior)lease.Exterior.Add(layer.Distance);}
            return lease;
        }catch{lease.Dispose();throw;}
    }
    internal List<ProtectionLayer> Layers(N.Vector3 origin,N.Vector3 direction,float distance,AircraftStructureSpans spans,bool armorOnly)
    {
        var layers=spans.LayerWork;var result=spans.LayerResult;layers.Clear();result.Clear();
        foreach(var panel in spans.Panels)if(panel.Distance<distance-.001f)layers.Add(panel);
        bool Integrated(AircraftStructureSpan span,float t)
        {if(span.Structure.Detachable!=null||span.Structure.Glazing)return false;foreach(float d in spans.Exterior)if(d<distance-.001f&&MathF.Abs(d-t)<=.35f)return true;return false;}
        foreach(var span in spans.ArmorSpans)if(!armorOnly||span.SkinArmor>0)
        {
            if(span.Enter>.001f&&span.Enter<distance-.001f&&!Integrated(span,span.Enter))layers.Add(new(span.Enter,span.SkinArmor));
            if(span.Exit>.001f&&span.Exit<distance-.001f&&!Integrated(span,span.Exit))layers.Add(new(span.Exit,span.SkinArmor));
        }
        for(int i=1;i<layers.Count;i++){var x=layers[i];int j=i;while(j>0&&layers[j-1].Distance.CompareTo(x.Distance)>0){layers[j]=layers[j-1];j--;}layers[j]=x;}
        foreach(var layer in layers)
        {if(result.Count>0&&layer.Distance-result[^1].Distance<.035f){if(layer.Thickness>result[^1].Thickness)result[^1]=layer;}else result.Add(layer);}
        return result;
    }
}
internal sealed class AircraftBlastContext
{
    internal AircraftBlastContext? Previous;
    internal IntPtr ImmuneAircraft;
    internal readonly HashSet<IntPtr> Planes = new();
}
internal static class AircraftProtection
{
    private static readonly Dictionary<IntPtr,AircraftProtectionProfile> profiles=new();
    private static readonly HashSet<IntPtr> healthScaled=new();
    private static readonly Dictionary<IntPtr,short> originalHull=new();
    private static readonly HashSet<IntPtr> antiTankRounds=new();
    [ThreadStatic] internal static AircraftBlastContext? Blast;
    private static int failures;
    private static Il2CppStructArray<RaycastHit>? blastCover;
    internal static bool Enabled {get;private set;}
    internal static void Initialize()
    {
        var test=AircraftProtectionMath.Penetrate(21,new[]{new ProtectionLayer(1,5),new ProtectionLayer(2,10)});
        if(!test.Passed || AircraftProtectionMath.CrewArmorMultiplier(test)!=.75f || test.BeforeLast!=16
            || AircraftProtectionMath.ExteriorPassed(0,0) || AircraftProtectionMath.ExteriorPassed(0,13)
            || AircraftProtectionMath.Glass(64)!=13 || MathF.Abs(AircraftProtectionMath.StructureMultiplier(2)-.6f)>.0001f
            || AircraftProtectionMath.CrewStructureMultiplier(2)!=.5f
            || AircraftProtectionMath.Blast(new[]{new ProtectionLayer(1,11)},5,true)!=0
            || MathF.Abs(AircraftProtectionMath.Blast(new[]{new ProtectionLayer(1,11)},5,false)-.18f)>.0001f)
            throw new InvalidOperationException("Aircraft protection rule self-test failed");
        antiTankRounds.Clear();
        foreach(string id in new[]{"12mm","792x107mm","145x114mm_rus","cal55_boys"})
            if(OptionalAmmoDefinitions.TryGet(id,"aircraft crew AT classification",out var round))antiTankRounds.Add(round.Pointer);
        Enabled=true;
    }
    internal static bool IsAntiTank(BulletData data)=>data!=null&&antiTankRounds.Contains(AircraftMuzzleVelocity.SourcePointer(data.Pointer));
    internal static bool TrackHealth(VehiclePlane plane,short life)=>originalHull.TryAdd(plane.Pointer,life);
    internal static bool PartMaximum(IntPtr pointer,out short value)
    {
        value=0;if(!originalHull.TryGetValue(pointer,out short original))return false;
        value=(short)Math.Clamp((int)(original*.38f),1,short.MaxValue);return true;
    }
    internal static void FullInternals(MovableVehicle plane)
    {
        if(!PartMaximum(plane.Pointer,out short maximum))return;
        // Native Awake/OnRepaired inline the .38 calculation; the getter detour
        // alone does not update these ProtectedShort values.
        plane.engineLife=maximum;plane.fueltankLife=maximum;plane.tracksLife=maximum;
    }
    internal static N.Vector3 V(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 U(N.Vector3 v)=>new(v.X,v.Y,v.Z);
    private static N.Matrix4x4 M(Matrix4x4 m)=>new(m.m00,m.m10,m.m20,m.m30,m.m01,m.m11,m.m21,m.m31,
        m.m02,m.m12,m.m22,m.m32,m.m03,m.m13,m.m23,m.m33);
    internal static void Register(VehiclePlane plane)
    {
        try
        {
            if(plane==null)return;
            if(healthScaled.Add(plane.Pointer))FullInternals(plane);
            if(!Enabled)return;
            if(profiles.ContainsKey(plane.Pointer))return;
            string id=AircraftArmorLayout.Supported(plane.gameObject.name)?plane.gameObject.name:plane.name_id;
            bool configured=AircraftArmorLayout.Supported(id)&&AircraftSourceContracts.Allowed(plane.gameObject.name);
            var profile=new AircraftProtectionProfile{Plane=plane,Panels=configured?AircraftArmorLayout.Panels(id):Array.Empty<AircraftArmorPanel>()};
            var originalColliders=plane.GetComponentsInChildren<Collider>(true).ToArray();
            // Armor geometry is opt-in; the damage rules apply to every plane.
            // Do not run the old IL2 fallback or replace generic cockpit boxes
            // on aircraft which have no user-edited exterior armor preset.
            if(configured)AircraftExternalArmor.Install(plane,profile.Panels);
            var cockpits=new List<AircraftCriticalVolume>();
            if(plane.seats!=null)foreach(var seat in plane.seats)
                if(seat!=null && seat.isDriver && seat.seat!=null)
                    cockpits.Add(AircraftProtectionRules.PilotCompartment(V(plane.transform.InverseTransformPoint(seat.seat.transform.position))));
            var structures=new Dictionary<IntPtr,AircraftProtectionStructure>();
            var shapes=new List<AircraftProtectionShape>();
            foreach(var collider in originalColliders)
            {
                if(collider==null || !collider.gameObject.activeInHierarchy || (!collider.enabled && !AircraftExternalArmor.StructuralOriginal(plane.Pointer,collider)) || collider.isTrigger || collider.TryCast<WheelCollider>()!=null)continue;
                if(collider.GetComponentInParent<Soldier>()!=null || collider.GetComponentInParent<BodyPart>()!=null)continue;
                var part=collider.GetComponentInParent<VehicleDamagablePart>();
                if(part==null || part.TryCast<VehicleDamageableWheelPart>()!=null || part.TryCast<VehicleDamageableTrackPart>()!=null)continue;
                var detachable=part.TryCast<VehicleDamagableDetachablePart>();
                AircraftProtectionStructure structure=profile.Hull;
                if(detachable!=null && !structures.TryGetValue(detachable.Pointer,out structure!))
                    structures[detachable.Pointer]=structure=new(){Detachable=detachable,Name=detachable.gameObject.name};
                if(detachable==null && collider.TryCast<BoxCollider>() is BoxCollider canopy
                    && AircraftProtectionRules.NativeCanopy(collider.gameObject.name,
                        V(plane.transform.InverseTransformPoint(canopy.transform.TransformPoint(canopy.center))),
                        V(canopy.size),cockpits))
                    structure=new(){Name="native glazing",Glazing=true};
                var shape=new AircraftProtectionShape{Structure=structure,
                    SkinArmor=MathF.Max(part.armorThickness,AircraftExternalArmor.SkinArmor(plane.Pointer,part)),
                    RootToShape=M(collider.transform.worldToLocalMatrix*plane.transform.localToWorldMatrix)};
                if(collider.TryCast<BoxCollider>() is BoxCollider box)
                {
                    shape.Kind=0;shape.Center=V(box.center);shape.Half=V(box.size)*.5f;
                    // Native wing roots share the fuselage damage owner, but
                    // crossing the wing centre and fuselage is two projectile
                    // structure hits. Preserve the old common pool for blast.
                    if(structure==profile.Hull && AircraftProtectionRules.WingCenter(V(box.size)))
                    shape.ProjectileStructure=profile.WingCenter;
                }
                else if(collider.TryCast<SphereCollider>() is SphereCollider sphere)
                {shape.Kind=1;shape.Center=V(sphere.center);shape.Radius=sphere.radius;}
                else if(collider.TryCast<CapsuleCollider>() is CapsuleCollider capsule)
                {shape.Kind=2;shape.Center=V(capsule.center);shape.Radius=capsule.radius;shape.Height=capsule.height;shape.Axis=capsule.direction;}
                else continue;
                shapes.Add(shape);
            }
            if(shapes.Count==0)throw new InvalidOperationException("No compatible structural colliders for "+id);
            profile.Shapes=shapes.ToArray();
            profile.Internals=plane.GetComponentsInChildren<InternalVehiclePart>(true).Where(x=>x!=null).ToArray();
            var critical=new List<AircraftCriticalVolume>(cockpits);
            foreach(var part in profile.Internals)
                if(AircraftProtectionRules.Important((int)part.part))
                    critical.Add(new(V(plane.transform.InverseTransformPoint(part.transform.position)),new(part.width*.5f,part.height*.5f,part.width*.5f)));
            profile.CriticalVolumes=critical.ToArray();
            profiles.Add(plane.Pointer,profile);
        }
        catch(Exception e){AircraftExternalArmor.Rollback(plane.Pointer);Warn(e);}
    }
    internal static void Forget(IntPtr pointer){profiles.Remove(pointer);healthScaled.Remove(pointer);originalHull.Remove(pointer);AircraftExternalArmor.Forget(pointer);}
    internal static void DisableProfile(AircraftProtectionProfile profile)=>profiles.Remove(profile.Plane.Pointer);
    internal static void Warn(Exception error)
    {if(failures++<5)Plugin.Logger.LogWarning("Aircraft protection operation skipped: "+error);}
    internal static bool Find(VehicleDamagablePart part,out AircraftProtectionProfile profile)
    {
        profile=null!;
        // Lookup only; synthetic startup probes have no scene components.
        return Enabled && part.rootVeh!=null && profiles.TryGetValue(part.rootVeh.Pointer,out profile!);
    }
    private static bool Allowed(VehiclePlane plane,Soldier? responsible)
        => BodyPart.AllowDamage(responsible==null?null:responsible.faction,plane.GetVehicleFaction());
    private static int Previous(AircraftStructureSpans spans,float distance,AircraftProtectionStructure? own=null)
    {var done=spans.Previous;done.Clear();foreach(var span in spans)if(span.Enter<distance-.025f&&span.Structure!=own&&!span.Structure.Glazing)done.Add(span.Structure);return done.Count;}
    private static short Amount(float value)=> (short)Math.Clamp((int)MathF.Round(value),0,short.MaxValue);
    private static bool DamageStructure(AircraftProtectionProfile p,AircraftProtectionStructure structure,float amount,AircraftHitFeedback feedback)
    {
        if(amount<=0 || structure.Glazing || !p.Plane.CanReceiveDamage)return false;
        bool changed;
        if(structure.Detachable!=null)
        {float before=structure.Detachable.detachablePartLife;structure.Detachable.Damage(amount);changed=structure.Detachable.detachablePartLife<before;}
        else {short before=p.Plane.life_total;p.Plane.DamageHull(Amount(amount));changed=(short)p.Plane.life_total<before;}
        if(changed)feedback.Part(VehicleInternalPart.hull);return changed;
    }
    private static bool DamageProjectileStructure(AircraftProtectionProfile p,AircraftProtectionStructure structure,
        float amount,float hullScale,AircraftHitFeedback feedback)
    {
        if(amount<=0 || structure.Glazing || !p.Plane.CanReceiveDamage)return false;
        // A crossed wing/tail has two independent consequences: its native
        // detachment pool receives the full amount; overall hull receives the
        // critical-path multiplier. Never scale the native detachment call.
        bool changed=false;
        if(structure.Detachable!=null)
        {
            float before=structure.Detachable.detachablePartLife;
            structure.Detachable.Damage(amount);
            changed=structure.Detachable.detachablePartLife<before;
        }
        short hullBefore=p.Plane.life_total;
        short hullDamage=Amount(amount*hullScale);
        if(hullDamage>0)p.Plane.DamageHull(hullDamage);
        changed|=(short)p.Plane.life_total<hullBefore;
        if(changed)feedback.Part(VehicleInternalPart.hull);
        return changed;
    }
    private static bool DamageInternal(AircraftProtectionProfile p,InternalVehiclePart part,short amount,AircraftHitFeedback feedback)
    {
        if(amount<=0)return false;
        short before=(int)part.part==0?p.Plane.engineLife:p.Plane.fueltankLife;
        part.OnHit(p.Plane,amount);
        short after=(int)part.part==0?p.Plane.engineLife:p.Plane.fueltankLife;
        if(after>=before)return false;feedback.Part(part.part);return true;
    }
    private static bool FindCrew(Soldier? soldier,out AircraftProtectionProfile profile)
    {
        profile=null!;if(soldier==null || profiles.Count==0)return false;
        var vehicle=soldier.currentVehicleSeat?.GetSeatVehicle();
        if(vehicle!=null && profiles.TryGetValue(vehicle.Pointer,out profile!))return true;
        // Some native passenger paths do not populate currentVehicleSeat.
        foreach(var p in profiles.Values)
            if(p.Plane!=null && p.Plane.seats!=null)
                foreach(var seat in p.Plane.seats)
                    if(seat?.unitSet?.Pointer==soldier.Pointer){profile=p;return true;}
        return false;
    }
    private static N.Vector3 CrewCenter(AircraftProtectionProfile p,Seats seat)
        => V(p.Plane.transform.InverseTransformPoint(seat.seat.transform.position))+new N.Vector3(0,.25f,0);
    private static BulletData ArmorView(BulletData data)
    {
        if(SupportBelt.TryArmor(data,out var support))return support;
        if(HmgBelt.TryArmor(data,out var hmg))return hmg;
        if(MixedCannonBelt.TryArmor(data,out var mixed))return mixed;
        if(AircraftAmmoBelt.TryArmor(data,out var aircraft))return aircraft;
        return data.shellType==ShellType.APHE?ArmorTypePatch.View(data,ShellType.AP):data;
    }
    private static float SkinArmorDistance(AircraftProtectionProfile p,N.Vector3 origin,N.Vector3 dir,float surface)
    {
        float target=surface;
        foreach(var panel in p.Panels)
            if(panel.Exterior && panel.Intersect(origin,dir,out var layer) && layer.Distance>=surface-.025f && layer.Distance<=surface+.35f)
                target=MathF.Max(target,layer.Distance+.005f);
        return target;
    }
    private static float SkinArmorDistance(AircraftStructureSpans spans,float surface)
    {float target=surface;foreach(float distance in spans.Exterior)if(distance>=surface-.025f&&distance<=surface+.35f)target=MathF.Max(target,distance+.005f);return target;}
    internal static float? DirectCrew(BulletInstance bullet,BulletData data,RaycastHit hit,Vector3 direction,out IntPtr bodyPointer)
    {
        bodyPointer=IntPtr.Zero;if(!Enabled || profiles.Count==0)return null;
        var body=hit.collider?.GetComponentInParent<BodyPart>();var soldier=body?.unit?.TryCast<Soldier>();
        if(body==null || !FindCrew(soldier,out var p))return null;
        var armor=ArmorView(data);bodyPointer=body.Pointer;
        var dir=V(p.Plane.transform.InverseTransformDirection(direction));if(dir.LengthSquared()<1e-10f)return null;dir=N.Vector3.Normalize(dir);
        float distance=MathF.Min(30,Vector3.Distance(bullet.startPosition,hit.point));if(distance<.01f)return null;
        var end=V(p.Plane.transform.InverseTransformPoint(hit.point));var origin=end-dir*distance;
        using var spans=p.Spans(origin,dir,true);
        var layers=p.Layers(origin,dir,distance,spans,true);
        if(armor.shellType!=ShellType.AP&&!FinalAmmoTables.HasAngles(armor))for(int i=0;i<layers.Count;i++)layers[i]=layers[i] with{Cosine=1};
        var trace=FinalAmmoTables.Trace(armor,FinalAmmoTables.Raw(armor,Vector3.Distance(bullet.startPosition,bullet.curPos)),layers);
        bodyPointer=body.Pointer;
        float structure=armor.shellType==ShellType.AP?AircraftProtectionMath.CrewStructureMultiplier(Previous(spans,distance)):1;
        return structure*AircraftProtectionMath.CrewArmorMultiplier(trace);
    }
    internal static bool Impact(AircraftProtectionProfile p,VehicleDamagablePart hit,BulletData data,Vector3 fire,Vector3 point,Vector3 direction,float angle,Soldier shooter,short damageOverride)
    {
        if(AircraftSelfDamage.IsOwnAircraft(p.Plane,shooter) || !Allowed(p.Plane,shooter))return false;
        // Keep projectile identity separate from its armor-calculation view.
        // APHE keeps AP angle/penetration rules but must not acquire an AP ray.
        bool aphe=data.shellType==ShellType.APHE;
        bool antiTank=antiTankRounds.Contains(AircraftMuzzleVelocity.SourcePointer(data.Pointer));
        float nonCritical=AircraftProtectionRules.NonCriticalScale(data.caliber,antiTank);
        data=ArmorView(data);
        var origin=V(p.Plane.transform.InverseTransformPoint(point));
        var dir=V(p.Plane.transform.InverseTransformDirection(direction));
        if(dir.LengthSquared()<1e-10f)return false;dir=N.Vector3.Normalize(dir);
        // Step back slightly so the first collider's entry surface is included.
        origin-=dir*.02f;using var spans=p.Spans(origin,dir,true);
        float pen=FinalAmmoTables.Raw(data,Vector3.Distance(fire,point));
        // The native exterior surface must be penetrated before ANY hull,
        // component or internal crew damage. Zero pen must not pass zero armor.
        float surface=data.IsHe() || !hit.considerAngledArmor?hit.armorThickness:hit.GetPenetrationAtAngle(angle);
        // Preserve the physical angle in layers. Each layer's cost applies
        // caliber/thickness normalization independently, exactly once.
        float physicalSurface=data.IsHe()||!hit.considerAngledArmor?hit.armorThickness:
            hit.armorThickness/MathF.Max(.0001f,MathF.Abs(MathF.Cos(angle*Mathf.Deg2Rad)));
        if(FinalAmmoTables.HasAngles(data))surface=FinalAmmoTables.Resistance(data,hit.armorThickness,angle);
        if(!AircraftProtectionMath.ExteriorPassed(pen,surface))return false;
        bool nativeShell=hit.armorThickness>0 && hit.gameObject.name.StartsWith("ERRFO native shell ",StringComparison.Ordinal);
        List<ProtectionLayer> LayersTo(float distance)
        {
            var layers=p.Layers(origin,dir,distance,spans,true);
            if(!nativeShell || distance<=.0201f){if(data.shellType!=ShellType.AP&&!FinalAmmoTables.HasAngles(data))for(int i=0;i<layers.Count;i++)layers[i]=layers[i] with{Cosine=1};return layers;}
            // The convex native hull can lie slightly outside the old fitted
            // rectangular armor panel. Consume the actual entry armor once,
            // replacing its nearby virtual exterior approximation.
            float match=float.PositiveInfinity;
            foreach(float distanceToPanel in spans.Exterior)if(distanceToPanel>=0&&distanceToPanel<=.37f)match=MathF.Min(match,distanceToPanel);
            if(float.IsFinite(match))
            {
                int index=-1;for(int i=0;i<layers.Count;i++)if(MathF.Abs(layers[i].Distance-match)<.005f){index=i;break;}
                if(index>=0)layers.RemoveAt(index);
            }
            layers.Add(new(.02f,hit.armorThickness,MathF.Min(1,hit.armorThickness/MathF.Max(physicalSurface,.0001f))));
            for(int i=1;i<layers.Count;i++){var x=layers[i];int j=i;while(j>0&&layers[j-1].Distance.CompareTo(x.Distance)>0){layers[j]=layers[j-1];j--;}layers[j]=x;}
            if(data.shellType!=ShellType.AP&&!FinalAmmoTables.HasAngles(data))for(int i=0;i<layers.Count;i++)layers[i]=layers[i] with{Cosine=1};return layers;
        }
        var feedback=new AircraftHitFeedback(p.Plane,shooter,point);
        try
        {
        float damage=(damageOverride>=0?damageOverride:data.PenetrationMaxDamage)
            *AircraftProtectionRules.ProjectileScale(data.caliber,antiTank);
        bool ap=!aphe && data.shellType==ShellType.AP;
        var impactPoint=origin+dir*.02f;
        float hullScale=aphe ? AircraftProtectionRules.DirectHullScale(impactPoint,p.CriticalVolumes,nonCritical)
            : AircraftProtectionRules.HullScale(origin,dir,p.CriticalVolumes,ap?nonCritical:.2f);
        var solid=spans.Solid;
        bool any=false;var done=spans.Done;
        if(aphe)
        {
            // Only geometry at the actual collision point receives the solid
            // impact. A distant engine/cabin cannot remove hull reduction, and
            // neither further structures nor crew receive synthetic ray damage.
            AircraftStructureSpan? struck=null;
            foreach(var candidate in solid)if(candidate.Enter<=.025f&&candidate.Exit>=.015f)
            {if(struck==null)struck=candidate;if(candidate.Structure.Detachable?.Pointer==hit.Pointer){struck=candidate;break;}}
            if(struck!=null)
            {
                float distance=struck.Value.Structure.Detachable==null?SkinArmorDistance(spans,.02f):.02f;
                if(!FinalAmmoTables.Trace(data,pen,LayersTo(distance)).Passed)return false;
                any|=DamageProjectileStructure(p,struck.Value.Structure,damage,hullScale,feedback);
            }
            if(struck==null && (hit.TryCast<VehicleDamageableWheelPart>()!=null || hit.TryCast<VehicleDamageableTrackPart>()!=null))
                any|=DamageProjectileStructure(p,p.Hull,damage,hullScale,feedback);
            if(struck!=null && p.Plane.CanReceiveDamage)foreach(var part in p.Internals)
            {
                if(!AircraftProtectionRules.Important((int)part.part))continue;
                var volume=new AircraftCriticalVolume(V(p.Plane.transform.InverseTransformPoint(part.transform.position)),
                    new(part.width*.5f,part.height*.5f,part.width*.5f));
                if(volume.Contains(impactPoint))any|=DamageInternal(p,part,Amount(damage),feedback);
            }
            return any;
        }
        foreach(var span in solid)
        {
            if(span.Exit<.005f || !done.Add(span.Structure))continue;
            float distance=MathF.Max(.02f,span.Enter+.01f);
            if(span.Structure.Detachable==null)distance=SkinArmorDistance(spans,distance);
            // Non-AP rounds damage the struck structure, without an AP ray
            // through further structures/crew. Blast shielding stays separate.
            if(!ap && span.Enter>.055f)continue;
            var trace=FinalAmmoTables.Trace(data,pen,LayersTo(distance));
            if(!trace.Passed)continue;
            any|=DamageProjectileStructure(p,span.Structure,damage*AircraftProtectionMath.StructureMultiplier(Previous(spans,distance,span.Structure)),hullScale,feedback);
        }
        // No unconditional hull fallback: a pane with sky behind it must not
        // subtract hull or engine HP. Crew on that ray is still processed below.
        // Native landing-gear damage owners are intentionally not fuselage
        // primitives, but an actual gear hit must retain its hull consequence.
        if(solid.Count==0 && (hit.TryCast<VehicleDamageableWheelPart>()!=null || hit.TryCast<VehicleDamageableTrackPart>()!=null))
            any|=DamageProjectileStructure(p,p.Hull,damage,hullScale,feedback);
        if(!ap)return any;
        if(solid.Count>0 && p.Plane.CanReceiveDamage)foreach(var part in p.Internals)
        {
            if((int)part.part is not (0 or 2))continue;
            var center=V(p.Plane.transform.InverseTransformPoint(part.transform.position));
            if(!AircraftProtectionMath.Box(origin,dir,center,new(part.width*.5f,part.height*.5f,part.width*.5f),out float enter,out float exit)||exit<.02f)continue;
            float distance=MathF.Max(.02f,enter+.01f);
            if(!FinalAmmoTables.Trace(data,pen,LayersTo(distance)).Passed)continue;
            short amount=Amount(damage*AircraftProtectionMath.StructureMultiplier(Previous(spans,distance)));
            any|=DamageInternal(p,part,amount,feedback);
        }
        if(p.Plane.seats!=null)foreach(var seat in p.Plane.seats)
        {
            var crew=seat?.unitSet;if(crew==null || !crew.IsAlive || seat!.seat==null)continue;
            var crewRoot=V(p.Plane.transform.InverseTransformPoint(crew.transform.position));
            if(!AircraftProtectionMath.Box(origin,dir,AircraftProtectionMath.CrewBoxCenter(crewRoot),AircraftProtectionMath.CrewBoxHalf,out float enter,out float exit)||exit<.02f)continue;
            float distance=MathF.Max(.02f,enter+.01f);
            var trace=FinalAmmoTables.Trace(data,pen,LayersTo(distance));
            if(!trace.Passed || !BodyPart.AllowDamage(shooter==null?null:shooter.faction,crew.faction))continue;
            var range=AircraftProtectionMath.CrewRange(data.caliber,antiTank);
            float crewDamage=UnityEngine.Random.Range(range.Min,range.Max+1)
                *AircraftProtectionMath.CrewStructureMultiplier(Previous(spans,distance));
            crewDamage*=AircraftProtectionMath.CrewArmorMultiplier(trace);
            int before=crew.life_total;crew.Damage(crewDamage);feedback.Crew(crew,before);any|=(int)crew.life_total<before;
        }
        return any;
        }
        finally{feedback.Emit();}
    }
    private static float BlastFactor(AircraftProtectionProfile p,N.Vector3 origin,N.Vector3 target,float blastPen,bool crew)
    {
        var delta=target-origin;float distance=delta.Length();if(distance<.001f)return 1;
        // Replace the aircraft's own occlusion only. Terrain/buildings/other
        // vehicles keep their cover, rather than allowing blast through a hangar.
        var from=p.Plane.transform.TransformPoint(U(origin));var to=p.Plane.transform.TransformPoint(U(target));
        var worldDelta=to-from;float length=worldDelta.magnitude;
        var cover=blastCover??=new Il2CppStructArray<RaycastHit>(64);
        int count=Physics.RaycastNonAlloc(new Ray(from,worldDelta.normalized),cover,MathF.Max(0,length-.005f),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count>=cover.Length)return 0;
        for(int i=0;i<count;i++)
        {
            var collider=cover[i].collider;if(collider==null)continue;
            if(collider.GetComponentInParent<Soldier>()!=null)continue;
            var owner=collider.GetComponentInParent<VehicleDamagablePart>()?.rootVeh;
            if(owner?.Pointer==p.Plane.Pointer)continue;
            if(collider.GetComponentInParent<Vehicle>()?.Pointer==p.Plane.Pointer)continue;
            return 0;
        }
        var dir=delta/distance;using var spans=p.Spans(origin,dir);
        return AircraftProtectionMath.Blast(p.Layers(origin,dir,distance,spans,false),blastPen,crew);
    }
    private static float Falloff(float distance,float radius)
        => distance<=radius?Corvostudio.Weapons.Explosion.CalculateDamageRadius(distance,radius):0;
    internal static AircraftBlastContext BeginBlast(Vector3 position,float maxDamage,float penetration,float radius,Soldier responsible,bool canDamage)
    {
        var context=new AircraftBlastContext{Previous=Blast};Blast=context;
        if(!canDamage || radius<=0 || maxDamage<=0)return context;
        // Only the projectile's own blast is exempt. Secondary vehicle/fuel
        // explosions nested in this blast must still use normal damage rules.
        if(context.Previous==null)
        {
            try{context.ImmuneAircraft=AircraftSelfDamage.ExplosionOwner(responsible);}
            catch(Exception error){Warn(error);}
            if(context.ImmuneAircraft!=IntPtr.Zero)context.Planes.Add(context.ImmuneAircraft);
        }
        if(!Enabled)return context;
        foreach(var p in profiles.Values.ToArray())
        {
            AircraftHitFeedback? feedback=null;
            try
            {
                if(p.Plane==null || Vector3.Distance(position,p.Plane.transform.position)>radius+30)continue;
                context.Planes.Add(p.Plane.Pointer);
                if(p.Plane.Pointer==context.ImmuneAircraft || !Allowed(p.Plane,responsible))continue;
                feedback=new AircraftHitFeedback(p.Plane,responsible,position);
                var origin=V(p.Plane.transform.InverseTransformPoint(position));
                var targets=new Dictionary<AircraftProtectionStructure,(N.Vector3 Point,float Distance)>();
                foreach(var shape in p.Shapes)
                {
                    if(!shape.Structure.Live)continue;
                    // Closest point in primitive space, projected back to root.
                    // Box/capsule centres are never used as a blast-range proxy.
                    if(!N.Matrix4x4.Invert(shape.RootToShape,out var inverse))continue;
                    var local=N.Vector3.Transform(origin,shape.RootToShape);N.Vector3 nearest;
                    if(shape.Kind==0)nearest=N.Vector3.Clamp(local,shape.Center-shape.Half,shape.Center+shape.Half);
                    else
                    {
                        var axis=shape.Axis==0?N.Vector3.UnitX:shape.Axis==1?N.Vector3.UnitY:N.Vector3.UnitZ;
                        var center=shape.Center;
                        if(shape.Kind==2)center+=axis*Math.Clamp(N.Vector3.Dot(local-center,axis),-MathF.Max(0,shape.Height*.5f-shape.Radius),MathF.Max(0,shape.Height*.5f-shape.Radius));
                        var delta=local-center;nearest=delta.LengthSquared()<=shape.Radius*shape.Radius?local:center+N.Vector3.Normalize(delta)*shape.Radius;
                    }
                    var point=N.Vector3.Transform(nearest,inverse);
                    float distance=Vector3.Distance(position,p.Plane.transform.TransformPoint(U(point)));
                    if(!targets.TryGetValue(shape.Structure,out var old)||distance<old.Distance)targets[shape.Structure]=(point,distance);
                }
                foreach(var entry in targets)
                {
                    if(entry.Value.Distance>radius)continue;
                    // A point just inside the surface includes that skin/panel.
                    var target=entry.Value.Point;var toward=target-origin;
                    if(toward.LengthSquared()>1e-7f)
                    {
                        var dir=N.Vector3.Normalize(toward);float d=toward.Length()+.04f;
                        if(entry.Key==p.Hull)d=SkinArmorDistance(p,origin,dir,d);
                        target=origin+dir*d;
                    }
                    float factor=BlastFactor(p,origin,target,penetration,false);
                    DamageStructure(p,entry.Key,maxDamage*Falloff(entry.Value.Distance,radius)*factor,feedback);
                }
                if(p.Plane.CanReceiveDamage)foreach(var part in p.Internals)
                {
                    if((int)part.part is not (0 or 2))continue;
                    var world=part.transform.position;float distance=Vector3.Distance(position,world);if(distance>radius)continue;
                    float factor=BlastFactor(p,origin,V(p.Plane.transform.InverseTransformPoint(world)),penetration,false);
                    short amount=Amount(maxDamage*Falloff(distance,radius)*factor);
                    DamageInternal(p,part,amount,feedback);
                }
                if(p.Plane.seats!=null)foreach(var seat in p.Plane.seats)
                {
                    var crew=seat?.unitSet;if(crew==null||!crew.IsAlive||seat!.seat==null)continue;
                    var target=CrewCenter(p,seat);float distance=Vector3.Distance(position,p.Plane.transform.TransformPoint(U(target)));if(distance>radius)continue;
                    if(!BodyPart.AllowDamage(responsible==null?null:responsible.faction,crew.faction))continue;
                    float factor=BlastFactor(p,origin,target,penetration,true);
                    int before=crew.life_total;crew.Damage(maxDamage*Falloff(distance,radius)*factor);feedback.Crew(crew,before);
                }
            }
            catch(Exception e){if(p.Plane is not null)profiles.Remove(p.Plane.Pointer);Warn(e);}
            finally{feedback?.Emit();}
        }
        return context;
    }
    internal static bool Suppress(VehicleDamagablePart part)=>Blast!=null && part.rootVeh!=null && Blast.Planes.Contains(part.rootVeh.Pointer);
    internal static bool Suppress(BodyPart part)
    {
        if(Blast==null || Blast.Planes.Count==0)return false;
        var crew=part.unit?.TryCast<Soldier>();
        if(crew==null)return false;
        if(Blast.ImmuneAircraft!=IntPtr.Zero)
        {
            if(crew.GetCurrentVehicle()?.Pointer==Blast.ImmuneAircraft)return true;
            var seat=crew.currentVehicleSeat;
            if(seat!=null && seat.unitSet?.Pointer==crew.Pointer && seat.GetSeatVehicle()?.Pointer==Blast.ImmuneAircraft)return true;
        }
        return FindCrew(crew,out var profile) && Blast.Planes.Contains(profile.Plane.Pointer);
    }
}

[HarmonyPatch(typeof(VehiclePlane),nameof(VehiclePlane.Start))]
internal static class AircraftProtectionStart
{
    [HarmonyPriority(Priority.Last)] private static void Postfix(VehiclePlane __instance)=>AircraftProtection.Register(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class AircraftProtectionDestroy
{private static void Prefix(Vehicle __instance)=>AircraftProtection.Forget(__instance.Pointer);}
[HarmonyPatch(typeof(MovableVehicle),"get_MaxInternalPartLife")]
internal static class AircraftPartMaximum
{
    private static void Postfix(MovableVehicle __instance,ref short __result)
    {if(AircraftProtection.PartMaximum(__instance.Pointer,out short maximum))__result=maximum;}
}
[HarmonyPatch(typeof(MovableVehicle),nameof(MovableVehicle.OnRepaired))]
internal static class AircraftInternalRepair
{private static void Postfix(MovableVehicle __instance)=>AircraftProtection.FullInternals(__instance);}
[HarmonyPatch]
internal static class AircraftProtectedImpact
{
    private static IEnumerable<MethodBase> TargetMethods()=>ArmorTypePatch.TargetMethods();
    // Profiled aircraft retain original shell identity; Impact resolves armor
    // views locally so APHE direct damage stays distinct from AP ray damage.
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(VehicleDamagablePart __instance,BulletData __0,Vector3 __1,Vector3 __2,Vector3 __3,float __4,Soldier __5,short __6,ref bool __result)
    {
        if(__0==null)return true;
        // Preserve native self-fire exclusion even if a profile is unavailable.
        if(!AircraftProtection.Find(__instance,out var profile))
        {
            if(!AircraftSelfDamage.IsOwnAircraft(__instance.rootVeh,__5))return true;
            __result=false;return false;
        }
        try{__result=AircraftProtection.Impact(profile,__instance,__0,__1,__2,__3,__4,__5,__6);}
        catch(Exception e){AircraftProtection.DisableProfile(profile);AircraftProtection.Warn(e);__result=false;}
        return false;
    }
}
[HarmonyPatch(typeof(Corvostudio.Weapons.Explosion),nameof(Corvostudio.Weapons.Explosion.CreateExplosion))]
internal static class AircraftProtectedExplosion
{
    private static void Prefix(Vector3 __0,float __1,float __2,float __3,Soldier __4,bool __7,out AircraftBlastContext __state)
        => __state=AircraftProtection.BeginBlast(__0,__1,__2,__3,__4,__7);
    private static Exception? Finalizer(Exception? __exception,AircraftBlastContext __state)
    {AircraftProtection.Blast=__state?.Previous;return __exception;}
}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryDamageWithExplosion))]
internal static class AircraftProtectedPartBlast
{private static bool Prefix(VehicleDamagablePart __instance)=>!AircraftProtection.Suppress(__instance);}
[HarmonyPatch(typeof(BodyPart),nameof(BodyPart.TryDamageWithExplosion))]
internal static class AircraftProtectedCrewBlast
{private static bool Prefix(BodyPart __instance)=>!AircraftProtection.Suppress(__instance);}

internal readonly record struct AircraftDirectCrewHit(IntPtr Body,float Scale);
[HarmonyPatch(typeof(BulletInstance),nameof(BulletInstance.OnHit))]
internal static class AircraftDirectCrewArmor
{
    [ThreadStatic] internal static AircraftDirectCrewHit? Current;
    private static void Prefix(BulletInstance __instance,Vector3 __0,BulletData __2,RaycastHit __3,out AircraftDirectCrewHit? __state)
    {
        __state=Current;Current=null;
        try
        {
            if(__2!=null && AircraftProtection.DirectCrew(__instance,__2,__3,__0,out var body) is float scale)
                Current=new(body,scale);
        }
        catch(Exception error){AircraftProtection.Warn(error);}
    }
    private static Exception? Finalizer(Exception? __exception,AircraftDirectCrewHit? __state)
    {Current=__state;return __exception;}
}
[HarmonyPatch(typeof(BodyPart),nameof(BodyPart.HitPart))]
internal static class AircraftDirectCrewDamage
{
    private static bool Prefix(BodyPart __instance,ref float __0,ref bool __result)
    {
        if(AircraftSelfDamage.ProtectCrew(__instance)){__result=false;return false;}
        if(AircraftProtection.Blast!=null || AircraftDirectCrewArmor.Current is not {} hit || hit.Body!=__instance.Pointer)return true;
        if(hit.Scale<=0){__result=false;return false;}
        __0*=hit.Scale;return true;
    }
}

