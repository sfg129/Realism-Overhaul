using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

// Independent outer plates must reach a real inner armor surface before hull damage.
internal static class GroundLayeredArmor
{
    private static readonly HashSet<IntPtr> skirts=new();
    private static readonly HashSet<IntPtr> contactPlates=new();
    internal static bool ViewerContact(VehicleDamagablePart part)=>contactPlates.Contains(part.Pointer);
    private static readonly HashSet<IntPtr> hollowParts=new();
    private sealed record Backing(VehicleDamagablePart Part,Transform Axis,Collider[] Colliders);
    private static readonly Dictionary<IntPtr,Backing> conditional=new();
    private static readonly Dictionary<IntPtr,List<IntPtr>> vehicles=new();
    [ThreadStatic] private static Frame? current;
    [ThreadStatic] private static Stack<Frame>? pool;
    private static bool overflowReported;
    internal sealed class Frame
    {
        internal Frame? Previous;
        internal IntPtr Part,Vehicle,Ammo;
        internal float Debit,Outgoing,PlatePathMm,BodyIn,BodyOut;
        internal Vector3 Point,Direction;
        internal bool Heat,Contact,HollowExit,EnteringFarWall,IndicatorOuter,TrackEndHit,AssemblyCost,ConfirmedInterior,DeckEntry;
        internal int Depth;
        internal Il2CppStructArray<RaycastHit>? Hits;
        internal List<ExteriorPersonnel.Contact>? Personnel;
        internal float PersonnelLimit,IncomingMm;
        internal bool MobilityEntry;
    }
    internal static bool IsSkirt(VehicleDamagablePart part)=>(skirts.Contains(part.Pointer)&&!GroundDamageRegion.Assembly(part))||T34VolumeArmor.OuterOnly(part);
    internal static bool AllowsDeckHit(VehicleDamagablePart part)=>current is { DeckEntry:true }&&current.Part==part.Pointer;
    internal static bool AllowsDirectWeaponDamage(VehicleDamagablePart part)=>
        !skirts.Contains(part.Pointer)||!GroundMechanismEntry.Contains(part)||
        current!=null&&current.Part==part.Pointer&&current.ConfirmedInterior;
    internal static void Forget(Vehicle vehicle)
    {
        ArmorViewerQueries.Forget(vehicle);
        GroundArmorOverlap.Forget(vehicle);
        GroundDamageRegion.Forget(vehicle);
        GroundMechanismEntry.Forget(vehicle);
        T34VolumeArmor.Forget(vehicle);
        ArmorGeometryLimits.Forget(vehicle);
        if(vehicles.Remove(vehicle.Pointer,out var parts))
            foreach(var p in parts){skirts.Remove(p);contactPlates.Remove(p);hollowParts.Remove(p);conditional.Remove(p);}
    }
    internal static void SetHatchOpen(Vehicle vehicle,VehicleDamagablePart part,bool open)
    {
        if(open&&skirts.Add(part.Pointer))
        {
            if(!vehicles.TryGetValue(vehicle.Pointer,out var list))vehicles[vehicle.Pointer]=list=new();
            if(!list.Contains(part.Pointer))list.Add(part.Pointer);
        }
        else if(!open)skirts.Remove(part.Pointer);
    }
    internal static void RemovePart(Vehicle vehicle,VehicleDamagablePart part)
    {
        var key=part.Pointer;
        skirts.Remove(key);contactPlates.Remove(key);hollowParts.Remove(key);conditional.Remove(key);
        if(vehicles.TryGetValue(vehicle.Pointer,out var list))list.Remove(key);
    }
    internal static bool IsConditional(VehicleDamagablePart part)=>conditional.ContainsKey(part.Pointer);
    internal static void AddConditional(Vehicle vehicle,VehicleDamagablePart shell,
        VehicleDamagablePart backing,Transform axis)
    {
        var colliders=backing.GetComponents<Collider>().ToArray();
        if(colliders.Length==0)throw new InvalidDataException("Conditional backing has no collision surface");
        conditional[shell.Pointer]=new(backing,axis,colliders);
        if(!vehicles.TryGetValue(vehicle.Pointer,out var list))vehicles[vehicle.Pointer]=list=new();
        if(!list.Contains(shell.Pointer))list.Add(shell.Pointer);
    }
    // Include touching plates in the query, not in the travelled distance.
    // Reject hits behind entry except for a small world-coordinate roundoff.
    // Both native and batched rays return one contact per collider. A wider
    // rewind can select a discarded rear contact and hide the forward one.
    internal const float Rewind=.0001f;
    internal static bool Forward(float distance)=>distance>=-Rewind;
    internal static bool Traversed(IntPtr part)
    {
        if(current is not {} head)return false;
        for(var f=head;f!=null&&f.Vehicle==head.Vehicle&&f.Ammo==head.Ammo;f=f.Previous)
            if(f.Part==part)return true;
        return false;
    }
    internal static VehicleDamagablePart? FindBacking(VehicleDamagablePart shell,Vector3 point,
        Vector3 direction,out RaycastHit next)
    {
        next=default;
        if(!conditional.TryGetValue(shell.Pointer,out var backing)||direction.sqrMagnitude<1e-8f)return null;
        if(backing.Part==null||backing.Axis==null||Traversed(backing.Part.Pointer))return null;
        direction.Normalize();
        var ray=new Ray(point-direction*Rewind,direction);
        float nearest=3f+Rewind;bool found=false;
        foreach(var collider in backing.Colliders)
        {
            if(collider==null||!collider.enabled||!collider.gameObject.activeInHierarchy)continue;
            // Only a front face BEHIND shell entry counts, never the side or
            // far wall. The yaw axis follows the mount without gun elevation.
            if(collider.Raycast(ray,out var hit,nearest)&&Forward(hit.distance-Rewind)&&Vector3.Dot(hit.normal,backing.Axis.forward)>.5f)
            {nearest=hit.distance;next=hit;found=true;}
        }
        return found?backing.Part:null;
    }
    internal static void Add(Vehicle vehicle,VehicleDamagablePart part,bool contact=false)
    {
        if(!skirts.Add(part.Pointer))return;
        if(contact)contactPlates.Add(part.Pointer);
        if(part.gameObject.name.StartsWith(GroundArmorGeometry.HollowPrefix,StringComparison.Ordinal))
            hollowParts.Add(part.Pointer);
        if(!vehicles.TryGetValue(vehicle.Pointer,out var list))vehicles[vehicle.Pointer]=list=new();
        list.Add(part.Pointer);
    }
    internal static bool Available =>
        Compatibility.HasHook(nameof(GroundLayeredArmorHit))&&Compatibility.HasHook(nameof(GroundLayeredArmorBudget))&&
        Compatibility.HasHook(nameof(GroundSkirtBlast))&&Compatibility.HasHook(nameof(GroundSkirtDirect));

    internal static void Register(Vehicle vehicle)
    {
        if(!Available)return;
        string id=GroundWeaponPolicy.Normalize(vehicle.gameObject.name);
        bool pz4=id.StartsWith("PANZERIV",StringComparison.Ordinal);
        bool stug=id.StartsWith("STUGIII",StringComparison.Ordinal);
        if(!pz4&&!stug&&!vehicles.ContainsKey(vehicle.Pointer)&&
            !GroundArmorGeometry.Applies(GermanRoofVariants.For(vehicle)?.root??vehicle.gameObject.name))return;

        foreach(var part in vehicle.GetComponentsInChildren<VehicleDamagablePart>(true))
        {
            string name=part.gameObject.name;
            bool match=name.StartsWith(GroundArmorGeometry.LayerPrefix,StringComparison.Ordinal)||
                pz4&&(name=="Pz_4_shurtzen_hull"||name=="pz4_shurtzen_turret")||stug&&name=="skirts";
            if(!match)
            {
                var parent=part.transform;
                for(int i=0;i<parent.childCount;i++)
                {
                    var child=parent.GetChild(i);
                    if(child.name.StartsWith(GroundArmorGeometry.LayerPrefix,StringComparison.Ordinal)&&
                        child.GetComponent<VehicleDamagablePart>()==null){match=true;break;}
                }
            }
            if(!match||part.rootVeh==null||part.rootVeh.Pointer!=vehicle.Pointer||
                part.TryCast<VehicleDamagableDetachablePart>()!=null)continue;
            Add(vehicle,part);
        }

    }
    internal static float Effective(VehicleDamagablePart part,BulletData data,float angle)
    {
        if(T34VolumeArmor.TryCost(part,data,out float volume))return volume;
        if(ArmorGeometryLimits.Physical(part,data,angle,out float limited))return limited;
        if(part.TryCast<VehicleDamageableTrackPart>()!=null)return 10;
        return PhysicalThickness(part,data,ArmorIncidence.Angle(data.caliber,part.armorThickness,angle));
    }
    private static float PhysicalThickness(VehicleDamagablePart part,BulletData data,float angle)
    {
        if(data.IsHe()||!part.considerAngledArmor)return Mathf.Max(0,part.armorThickness);
        // Treat the two faces of a plate equally. Avoid negative thickness or
        // integer overflow at a grazing hit; native front-face rules otherwise.
        float cosine=Mathf.Abs(Mathf.Cos(angle*Mathf.Deg2Rad));
        return cosine<.0001f?int.MaxValue:Mathf.Max(0,Mathf.Min(int.MaxValue,part.armorThickness/cosine));
    }
    // The collision surface locates plate entry. Its armor path thickness locates
    // exit: whole-vehicle BoxColliders describe enclosed volume, not solid steel.
    internal static float HeatAirLoss(float entryDistanceMetres,float platePathMm)
        =>Mathf.Max(0,entryDistanceMetres*1000f-platePathMm)*.1f;
    internal static float TrackHeatThickness(float angle)=>10f;
    internal static float HeatBody(string? id)=>id is "bazooka_rocket" or "44m_rocket" or "piat_rocket"
        or "pzsk_rocket" or "panzerfaust_klein_rocket" or "panzerfaust100_rocket"
        or "panzerfaust30_rocket" or "panzerfaust60_rocket" ? 2f : 4f;
    // Called before the current hit is pushed, including by the volume solver.
    internal static float IncomingBody(VehicleDamagablePart part,BulletData ammo)
    {
        if(current==null||current.Vehicle!=part.rootVeh.Pointer||current.Ammo!=ammo.Pointer)
            return HeatBody(FinalAmmoTables.BoundAmmoId(ammo));
        return current.Part!=part.Pointer||current.EnteringFarWall?current.BodyOut:current.BodyIn;
    }
    internal static void Charge(Frame frame,float cost,float gapLoss)
    {
        // No running air cost until the last part of the body has been spent.
        if(frame.BodyIn<=0)frame.Debit+=gapLoss;
        float paid=Math.Min(frame.BodyIn,cost);
        frame.BodyOut=frame.BodyIn-paid;
        frame.Outgoing=frame.Debit+(cost-paid);
    }
    internal static Frame? Begin(VehicleDamagablePart part,BulletData data,float angle,bool mobility,
        Vector3 point=default,bool track=false,Vector3 direction=default)
    {
        if(data==null||(!mobility&&!IsSkirt(part)&&current==null&&data.shellType!=ShellType.HEAT))return null;
        var vehicle=part.rootVeh;
        if(vehicle==null||!GroundCrewBlast.IsGroundVehicle(vehicle))return null;
        bool heat=data.shellType==ShellType.HEAT;
        // Keep one health/armor owner per side. The 10mm entry threshold is
        // unchanged; only pure AP pays 5mm on continuation, never APHE views.
        float thickness=track&&heat?TrackHeatThickness(angle):Effective(part,data,angle);
        bool angular=FinalAmmoTables.HasAngles(data);
        float debit=T34VolumeArmor.Active(part)?thickness:ArmorGeometryLimits.Contains(part)?AngularArmor.Debit(data,part,angle,thickness):track?GroundTrackImpact.Debit(ArmorTypePatch.SourceType(data)):angular?FinalAmmoTables.Resistance(data,part.armorThickness,angle):thickness;
        if(!float.IsFinite(thickness))return null;
        pool??=new();var frame=pool.Count>0?pool.Pop():new Frame();
        frame.Previous=current;frame.Part=part.Pointer;frame.Vehicle=vehicle.Pointer;frame.Ammo=data.Pointer;
        // HEAT air gaps use the ORIGINAL geometric steel path; the reduced
        // resistance angle does not move an exit point or create extra air.
        frame.AssemblyCost=T34VolumeArmor.Active(part);
        frame.Heat=data.shellType==ShellType.HEAT;frame.Point=point;frame.Direction=direction;frame.PlatePathMm=frame.AssemblyCost?T34VolumeArmor.Current.End*1000:track?10f:
            heat&&angular?part.armorThickness/MathF.Max(.0001f,MathF.Abs(MathF.Cos(angle*Mathf.Deg2Rad))):PhysicalThickness(part,data,angle);
        frame.Contact=heat&&contactPlates.Contains(part.Pointer);
        bool same=current!=null&&current.Vehicle==frame.Vehicle&&current.Ammo==frame.Ammo;
        bool sameWall=same&&current!.Part==frame.Part;
        frame.HollowExit=sameWall&&current!.EnteringFarWall;
        frame.EnteringFarWall=false;frame.IndicatorOuter=false;frame.TrackEndHit=false;frame.ConfirmedInterior=false;frame.DeckEntry=false;
        frame.MobilityEntry=false;frame.IncomingMm=float.NaN;
        bool newWall=same&&(!sameWall||frame.HollowExit);
        frame.Debit=newWall?current!.Outgoing:same?current!.Debit:0;
        frame.BodyIn=heat?IncomingBody(part,data):0;
        float gap=newWall&&current!.Heat&&heat&&!current.Contact
            ?HeatAirLoss(Vector3.Distance(current.Point,point),current.PlatePathMm):0;
        Charge(frame,debit,gap);
        frame.Depth=(current?.Depth??0)+1;
        current=frame;return frame;
    }
    internal static void End(Frame? frame)
    {
        if(frame==null)return;
        frame.Personnel?.Clear();frame.PersonnelLimit=0;
        current=frame.Previous;frame.Previous=null;(pool??=new()).Push(frame);
    }
    internal static Frame? PreviousOwner(Frame frame)
    {
        Frame? owner=null;
        for(var prior=frame.Previous;prior!=null;prior=prior.Previous)
            if(prior.Part==frame.Part&&prior.Vehicle==frame.Vehicle&&prior.Ammo==frame.Ammo)owner=prior;
        return owner;
    }
    internal static bool PassedEntity(long entity)
    {
        if(entity==0)return false;
        for(var frame=current;frame!=null;frame=frame.Previous)
            if(GroundArmorOverlap.Entity(frame.Part)==entity)return true;
        return false;
    }
    // Volume entry runs before the next fixed-layer Prefix. The existing
    // continuation frame therefore describes steel already paid by this shot.
    // Skip only that SAME entity's cost; its geometry still gates damage.
    // Another overlapping steel entity must retain its complete resistance.
    internal static bool PaidBefore(IntPtr part,IntPtr vehicle,BulletData? ammo,Vector3 direction)
    {
        if(current==null||ammo==null)return false;
        long entity=GroundArmorOverlap.Entity(part);if(entity==0)return false;
        for(var prior=current;prior!=null;prior=prior.Previous)
        {
            if(prior.AssemblyCost||prior.Vehicle!=vehicle||prior.Ammo!=ammo.Pointer||
                prior.Direction.x*direction.x+prior.Direction.y*direction.y+prior.Direction.z*direction.z<.9999f)continue;
            if(GroundArmorOverlap.Entity(prior.Part)==entity)return true;
        }
        return false;
    }
    internal static bool AllowsSupportDamage(VehicleDamagablePart part)=>current!=null&&
        current.Part==part.Pointer&&!current.IndicatorOuter;
    internal static float Remaining(BulletData data,float penetration)
    {
        if(current==null||current.Ammo!=data.Pointer)return AngularArmor.Apply(data,penetration);
        // Capture the actual incident budget before this plate's angular or
        // volume correction, including previous layers and spent HEAT body.
        float incoming=Mathf.Max(0,penetration-current.Debit)+current.BodyIn;
        current.IncomingMm=incoming;
        return AngularArmor.Apply(data,incoming);
    }
    internal static bool PassBacking(Frame frame,VehicleDamagablePart shell,VehicleDamagablePart target,
        RaycastHit next,BulletData data,Vector3 fire,Vector3 point,Vector3 direction,float angle,Soldier shooter,short damage)
    {
        float penetration=data.CalculateMmPenetrationWithFallof(Vector3.Distance(fire,point));
        float thickness=Effective(shell,data,angle);
        if(FinalAmmoTables.HasAngles(data))thickness=MathF.Floor(thickness);
        if(!float.IsFinite(penetration)||penetration<=thickness)return false;
        if(frame.Depth>=32)return true;
        if(IsSkirt(shell))Trace(frame,shell,data,fire,point,direction,shooter,damage,true,0,Math.Max(0,next.distance-Rewind));
        HitNext(target,next,data,fire,direction.normalized,shooter,damage);
        return true;
    }
    internal static bool PassSkirt(Frame frame,VehicleDamagablePart part,BulletData data,
        Vector3 fire,Vector3 point,Vector3 direction,float angle,Soldier shooter,short damage,
        bool alreadyPierced=false,float maximumDistance=12f)
    {
        float penetration=data.CalculateMmPenetrationWithFallof(Vector3.Distance(fire,point));
        float thickness=Effective(part,data,angle);
        // AngularArmor already moved the fractional correction into penetration.
        if(FinalAmmoTables.HasAngles(data))thickness=MathF.Floor(thickness);
        if(!alreadyPierced&&(!float.IsFinite(penetration)||penetration<=thickness)){return false;}
        // A perforated skirt is still a successful surface hit, even when the
        // round subsequently escapes into air or is stopped by the hull.
        // Exit guards and repeated track shapes did not pierce a fresh plate.
        bool personnel=frame.MobilityEntry||(!alreadyPierced&&IsSkirt(part));
        frame.MobilityEntry=false;
        Trace(frame,part,data,fire,point,direction,shooter,damage,personnel,maximumDistance);
        return true;
    }
    internal static void Trace(Frame frame,VehicleDamagablePart part,BulletData data,Vector3 fire,Vector3 point,
        Vector3 direction,Soldier shooter,short damage,bool personnel,float maximumDistance,float stop=float.PositiveInfinity)
    {
        if(frame.Depth>=32||direction.sqrMagnitude<1e-8f)return;
        // A zero hull reach (e.g. a protruding gun with no hull behind it)
        // still allows a short personnel ray, never a new hull damage path.
        bool peopleOnly=maximumDistance<=.0001f;
        float exit=frame.PlatePathMm*.001f;
        personnel=personnel&&part.armorThickness>0&&float.IsFinite(exit)&&exit>=0;
        if(peopleOnly&&!personnel)return;
        direction.Normalize();
        var hits=frame.Hits??=new Il2CppStructArray<RaycastHit>(96);
        // Ordinary facing plates can meet their backing at a fold too.
        // Preserve the deck gate's matched start and oriented entity rules.
        bool oriented=GroundArmorOverlap.For(part)?.Entry!=null;
        float advance=oriented?-.0015f:GroundMechanismEntry.IsDeckCover(part)?GroundMechanismEntry.DeckAdvance:-Rewind;
        float reach=(peopleOnly?Math.Min(stop,exit+1f):maximumDistance)-advance;
        if(reach<=0)return;
        int count=Physics.RaycastNonAlloc(new Ray(point+direction*advance,direction),hits,reach,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
        if(count>=hits.Length)
        {
            if(!overflowReported){overflowReported=true;Compatibility.Report("GroundLayeredArmor","ray buffer","INCOMPLETE","Skirt pierced; downstream damage withheld because ray buffer is full");}
            
            return;
        }
        float nearest=stop,endWheelDistance=float.PositiveInfinity;
        RaycastHit next=default;VehicleDamagablePart? target=null;
        for(int i=0;i<count;i++)
        {
            var hit=hits[i];float distance=hit.distance+advance;
            if(distance>=nearest||(!oriented&&!Forward(distance)))continue;
            var collider=hit.collider;if(collider==null)continue;
            // Cosmetic cases/links can be parented to armor while sleeping.
            // Filter them before resolving parent damage owners, otherwise an
            // ejected piece can swallow continuation or impersonate hull armor.
            if(IsCosmeticDebris(collider))continue;
            // Use actual body contacts, not seat centers or player capsules.
            if(collider.GetComponentInParent<Soldier>() is {} unit)
            {
                if(personnel&&ExteriorPersonnel.InRange(distance,exit))
                    ExteriorPersonnel.Collect(frame,unit,collider,hit.point,distance);
                continue;
            }
            var armor=collider.GetComponentInParent<VehicleDamagablePart>();
            if(oriented&&armor!=null&&PassedEntity(GroundArmorOverlap.Entity(armor.Pointer)))continue;
            if(armor!=null&&GroundArmorOverlap.ExitSurface(armor,hit.point,direction))continue;
            if(armor!=null&&armor.Pointer==part.Pointer)
            {
                if(GroundTrackImpact.EndCollider(collider))endWheelDistance=Math.Min(endWheelDistance,distance);
                continue;
            }
            // A touching plate may see a prior owner on the next query.
            // The separate reverse-ray path below still handles hollow walls.
            if(distance<=.0015f&&armor!=null&&Traversed(armor.Pointer))continue;
            if(armor==null)
            {
                if(collider.isTrigger)continue;
                var owner=collider.GetComponentInParent<Vehicle>();
                if(owner!=null&&owner.Pointer==frame.Vehicle)continue;
            }
            nearest=distance;next=hit;
            target=armor!=null&&armor.rootVeh!=null&&armor.rootVeh.Pointer==frame.Vehicle?armor:null;
        }
        // Reuse this already-required hit list. A wheel behind the hull or an
        // intervening obstacle is not reached and must not award the bonus.
        if(!peopleOnly&&endWheelDistance<float.PositiveInfinity&&endWheelDistance<=nearest+.0001f)
            GroundTrackImpact.MarkEnd(frame);
        if(!frame.HollowExit&&hollowParts.Contains(frame.Part)&&part.GetComponent<Collider>() is {} container)
        {
            // PhysX does not return exits from inside a convex collider. A reverse
            // ray locates the inner face of the far wall using the same query mesh.
            float span=container.bounds.size.magnitude+.02f;
            if(container.Raycast(new Ray(point+direction*span,-direction),out var far,span))
            {
                float travel=span-far.distance;
                if(travel>.004f&&travel<nearest+.0001f)
                {
                    
                    ExteriorPersonnel.Apply(frame,Math.Min(nearest,travel),part,data,fire,shooter);
                    if(peopleOnly)return;
                    frame.EnteringFarWall=true;
                    try
                    {
                        float exitAngle=Vector3.Angle(direction,far.normal);
                        part.TryPenetrateArmor(data,fire,far.point,direction,exitAngle,shooter,damage);
                    }
                    finally {frame.EnteringFarWall=false;}
                    return;
                }
            }
        }
        ExteriorPersonnel.Apply(frame,nearest,part,data,fire,shooter);
        if(peopleOnly||target==null)return;
        HitNext(target,next,data,fire,direction,shooter,damage);
    }
    internal static bool IsCosmeticDebris(Collider collider)=>collider.gameObject.layer==MachineGunDebrisBudget.Layer
        &&collider.gameObject.name is "ERRFO ejected case" or "ERRFO ejected ammunition link" or "ERRFO ejected ammunition belt";
    // Optional monitor hook. No scene scan, formatting, allocation or logging
    // when the monitoring plugin is absent.
    
    private static void HitNext(VehicleDamagablePart target,RaycastHit next,BulletData data,
        Vector3 fire,Vector3 direction,Soldier shooter,short damage)
    {
        float nextAngle=Vector3.Angle(-direction,next.normal);
        bool pierced=target.TryPenetrateArmor(data,fire,next.point,direction,nextAngle,shooter,damage);
        // TryPenetrateArmor handles damage and part feedback, whereas decals
        // and the explicit stopped-round hint normally belong to OnHit.
        // Do not replay OnHit: that would apply damage/explosions twice.
        if(!pierced&&shooter!=null&&shooter.IsPlayer()&&data.IsHighCaliber())
            VehicleDamageDetails.DisplayNonDamageData(target.rootVeh,Language.GetText("veh_not_pen"));
    }

    private static readonly Il2CppSystem.Action<GameObject,float> smallDecal=
        (Action<GameObject,float>)((obj,_)=>PoolDecal(obj,"TankHole_Small"));
    private static readonly Il2CppSystem.Action<GameObject,float> normalDecal=
        (Action<GameObject,float>)((obj,_)=>PoolDecal(obj,"TankHole_Normal"));
    private static readonly Il2CppSystem.Action<GameObject,float> burnDecal=
        (Action<GameObject,float>)((obj,_)=>PoolDecal(obj,"TankHole_ExplosionBurn"));
    private static readonly Il2CppSystem.Action<GameObject,float> stoppedSmallDecal=
        (Action<GameObject,float>)((obj,_)=>PoolDecal(obj,"TankHole_Small_Ricochet"));
    private static readonly Il2CppSystem.Action<GameObject,float> stoppedNormalDecal=
        (Action<GameObject,float>)((obj,_)=>PoolDecal(obj,"TankHole_Normal_Ricochet"));
    private static void PoolDecal(GameObject obj,string name)
    {
        if(obj==null)return;
        var hole=obj.GetComponent<TankHole>();
        if(hole!=null&&hole.pool_after>0)
            PrefabPool.PoolObject(obj,name,hole.pool_after*SavableData.Settings.graphic.objectDespawnTimeMultiplier,0);
    }
    internal static bool HasDownstreamSurface(Frame frame)=>frame.Previous is {} prior&&prior.Vehicle==frame.Vehicle
        &&prior.Ammo==frame.Ammo&&(prior.Part!=frame.Part||frame.HollowExit);
    internal static void DownstreamDecal(BulletData data,Transform surface,Vector3 point,Vector3 direction,bool pierced)
    {
        try
        {
            if(!SavableData.Settings.graphic.bulletHoles||ResourcesManager.instance==null||surface==null)return;
            var camera=ResourcesManager.mainCamera;
            if(camera==null||(camera.transform.position-point).sqrMagnitude>40000)return;
            bool small=!data.IsHighCaliber();bool burn=!small&&data.IsHe();
            // Native OnHit uses the Ricochet decal for both stopped AP rounds
            // and actual ricochets. Decide from THIS layer's result, not the skirt.
            string name=burn?"TankHole_ExplosionBurn":small
                ?(pierced?"TankHole_Small":"TankHole_Small_Ricochet")
                :(pierced?"TankHole_Normal":"TankHole_Normal_Ricochet");
            var callback=burn?burnDecal:small
                ?(pierced?smallDecal:stoppedSmallDecal)
                :(pierced?normalDecal:stoppedNormalDecal);
            var rotation=Quaternion.AngleAxis(UnityEngine.Random.Range(0f,360f),-direction)*
                ResourcesManager.UpVectorToQuaternionRotation(-direction);
            ResourcesManager.instance.StartCoroutine(PrefabPool.PopOrInstantiateAsync(name,point,rotation,
                Vector3.one*Mathf.Clamp(data.caliber/20f,0,9),surface,
                callback,"er2fxs",null));
        }
        catch(Exception e){Compatibility.Error("GroundLayeredArmor","downstream decal",e);}
    }
    internal static class PreviewData
    {
        // Read the persistent layer flag, never a single projectile's volume context.
        internal static bool Layer(VehicleDamagablePart part)=>skirts.Contains(part.Pointer);
        internal static long Backing(VehicleDamagablePart part)=>conditional.TryGetValue(part.Pointer,out var value)?value.Part.Pointer.ToInt64():0;
    }
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class GroundLayeredArmorSpawn
{
    private static void Postfix(Vehicle __instance)
    {try{GroundLayeredArmor.Register(__instance);}catch(Exception e){Compatibility.Error("GroundLayeredArmor","skirt registration",e);}}
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Awake))]
internal static class GroundLayeredArmorReuse
{private static void Prefix(Vehicle __instance)=>GroundLayeredArmor.Forget(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class GroundLayeredArmorDestroy
{private static void Prefix(Vehicle __instance)=>GroundLayeredArmor.Forget(__instance);}

[HarmonyPatch]
internal static class GroundLayeredArmorHit
{
    internal static IEnumerable<MethodBase> TargetMethods()=>ArmorTypePatch.TargetMethods();
    // Run after armor-view substitution, so APHE and mixed-belt AP views retain
    // the same angle/penetration rules as ordinary native armor hits.
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(VehicleDamagablePart __instance,BulletData __0,Vector3 __1,
        Vector3 __2,Vector3 __3,float __4,Soldier __5,short __6,MethodBase __originalMethod,
        ref bool __result,out GroundLayeredArmor.Frame? __state)
    {
        __state=null;
        bool skirt=GroundLayeredArmor.IsSkirt(__instance);
        bool conditional=GroundLayeredArmor.IsConditional(__instance);
        bool interceptedTrack=false;
        try
        {
            bool track=__originalMethod.DeclaringType==typeof(VehicleDamageableTrackPart);
            bool mobility=track||
                __originalMethod.DeclaringType==typeof(VehicleDamageableWheelPart);
            RaycastHit next=default;
            var backing=conditional?GroundLayeredArmor.FindBacking(__instance,__2,__3,out next):null;
            var overlap=GroundArmorOverlap.For(__instance);
            bool exit=overlap?.Entry!=null&&GroundArmorOverlap.ExitSurface(__instance,__2,__3);
            bool regionAllows=GroundDamageRegion.TryEntry(__instance,__2,__3,overlap,out float regionEntry,out var regionBacking);
            bool blocked=!regionAllows||regionBacking!=null||
                overlap!=null&&(overlap.Role==2||GroundArmorOverlap.Backing(overlap,__2,__3,float.IsPositiveInfinity(regionEntry)?3:Math.Min(12,regionEntry))!=null||
                overlap.FrontOnly&&!GroundArmorOverlap.Frontal(overlap,__3));
            __state=GroundLayeredArmor.Begin(__instance,__0,__4,mobility||backing!=null||blocked||exit||overlap?.FrontOnly==true||GroundDamageRegion.Required(__instance),__2,track,__3);
            if(__state!=null)__state.ConfirmedInterior=!exit&&!blocked&&backing==null&&float.IsFinite(regionEntry);
            if(exit&&__state!=null)
            {
                __state.Outgoing=__state.Debit;__state.BodyOut=__state.BodyIn;__state.IndicatorOuter=true;
                __result=GroundLayeredArmor.PassSkirt(__state,__instance,__0,__1,__2,__3,__4,__5,__6,alreadyPierced:true);
                return false;
            }
            if(blocked&&__state==null&&(!regionAllows||GroundDamageRegion.Required(__instance))){__result=false;return false;}
            if(blocked&&__state!=null)
            {
                // Use the actual nearest hit, including any intervening outer
                // shield/support plates. Do not jump straight to the backing.
                __state.IndicatorOuter=true;GroundArmorIndicator.Outer(__state.Vehicle);
                // With no geometric entry and no backing, the pierced weapon
                // cannot forward hull damage to an unrelated far-side exit.
                float reach=!regionAllows&&GroundMechanismEntry.Contains(__instance)?0f:12f;
                __result=GroundLayeredArmor.PassSkirt(__state,__instance,__0,__1,__2,__3,__4,__5,__6,maximumDistance:reach);
                return false;
            }
            if(backing!=null&&__state!=null)
            {
                __state.IndicatorOuter=true;GroundArmorIndicator.Outer(__state.Vehicle);
                __result=GroundLayeredArmor.PassBacking(__state,__instance,backing,next,__0,__1,__2,__3,__4,__5,__6);
                return false;
            }
            // Several convex pieces still represent ONE existing track owner.
            // Native track continuation can hit another piece of that owner;
            // traverse past it without applying track damage/debit a second time.
            if(track&&__state!=null&&GroundTrackGeometry.Registered(__instance)
                &&GroundLayeredArmor.PreviousOwner(__state) is {} owner)
            {
                interceptedTrack=true;
                if(GroundTrackImpact.EndAt(__instance,__2))GroundTrackImpact.MarkEnd(__state);
                __state.Outgoing=__state.Previous!.Outgoing;
                __state.BodyOut=__state.Previous.BodyOut;
                // Native tracks start 0.1m past entry and search another 1m.
                // Re-entering a convex piece must not extend that original ray.
                float remaining=Math.Max(0,1.1f-Vector3.Distance(owner.Point,__2));
                __result=GroundLayeredArmor.PassSkirt(__state,__instance,__0,__1,__2,__3,__4,__5,__6,true,remaining);
                return false;
            }
            // The first pierced running-gear owner counts as an exterior
            // layer. PassSkirt consumes this flag if it owns continuation.
            if(mobility&&__state!=null)__state.MobilityEntry=GroundLayeredArmor.PreviousOwner(__state)==null;
            if(track&&__state!=null&&GroundTrackGeometry.Registered(__instance))
            {
                interceptedTrack=true;
                __result=GroundTrackImpact.Impact(__state,__instance,__0,__1,__2,__3,__4,__5,__6);
                return false;
            }
            if(!skirt||__state==null)return true;
            if(GroundMechanismEntry.OpenDeck(__instance,__2,__3,out _))
            {
                if(__0.IsHe()||ArmorTypePatch.SourceType(__0)==ShellType.HE)
                {
                    // No main sheet in this path. Do not forward HE to the far wall.
                    __state.IndicatorOuter=true;GroundArmorIndicator.Outer(__state.Vehicle);
                    __result=GroundLayeredArmor.PassSkirt(__state,__instance,__0,__1,__2,__3,__4,__5,__6,maximumDistance:0);
                    return false;
                }
                // The native method still has to penetrate this cover, with
                // the current residual budget. No global change of layer.
                __state.DeckEntry=true;
                return true;
            }
            __state.IndicatorOuter=true;GroundArmorIndicator.Outer(__state.Vehicle);
            __result=GroundLayeredArmor.PassSkirt(__state,__instance,__0,__1,__2,__3,__4,__5,__6);
            return false;
        }
        catch(Exception e)
        {
            Compatibility.Error("GroundLayeredArmor","projectile layer",e);
            // Never fall back to skirt-as-hull damage after a downstream call.
            if(interceptedTrack||skirt||conditional||GroundDamageRegion.Required(__instance)||GroundArmorOverlap.For(__instance)!=null){__result=false;return false;}
            return true;
        }
    }
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VehicleDamagablePart __instance,BulletData __0,Vector3 __1,Vector3 __2,Vector3 __3,Soldier __5,
        bool __result,GroundLayeredArmor.Frame? __state)
    {
        if(__state==null)return;
        if((__state.DeckEntry||__state.MobilityEntry)&&__result)
        {
            try {GroundLayeredArmor.Trace(__state,__instance,__0,__1,__2,__3,__5,-1,true,0);}
            catch(Exception e){Compatibility.Error("ExteriorPersonnel","native continuation",e);}
        }
        GroundArmorIndicator.Observe(__state.Vehicle,__state.IndicatorOuter||(!__state.DeckEntry&&GroundLayeredArmor.IsSkirt(__instance)),__result);
        // Native track/wheel continuation calls TryPenetrateArmor directly,
        // bypassing both BulletInstance.OnHit and our explicit HitNext helper.
        // Draw at every real inner surface, including those native calls. The
        // first surface remains OnHit's responsibility; same-owner recursion
        // must not stamp duplicates or replay damage/explosion effects.
        if(GroundLayeredArmor.HasDownstreamSurface(__state))
            GroundLayeredArmor.DownstreamDecal(__0,__instance.transform,__2,__3,__result);
    }
    private static Exception? Finalizer(Exception? __exception,GroundLayeredArmor.Frame? __state)
    {GroundLayeredArmor.End(__state);return __exception;}
}
[HarmonyPatch(typeof(BulletData),nameof(BulletData.CalculateMmPenetrationWithFallof))]
internal static class GroundLayeredArmorBudget
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(BulletData __instance,ref float __result)
    {__result=GroundLayeredArmor.Remaining(__instance,__result);}
}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.TryDamageWithExplosion))]
internal static class GroundSkirtBlast
{private static bool Prefix(VehicleDamagablePart __instance)=>GroundLayeredArmor.AllowsDirectWeaponDamage(__instance)&&!GroundLayeredArmor.IsSkirt(__instance)&&
    (!GroundArmorOverlap.OuterSupport(__instance)||GroundLayeredArmor.AllowsSupportDamage(__instance));}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.HitPart))]
internal static class GroundSkirtDirect
{
    private static bool Prefix(VehicleDamagablePart __instance,ref bool __result)
    {if(GroundLayeredArmor.AllowsDeckHit(__instance))return true;
     if(GroundLayeredArmor.AllowsDirectWeaponDamage(__instance)&&!GroundLayeredArmor.IsSkirt(__instance)&&(!GroundArmorOverlap.OuterSupport(__instance)||
        GroundLayeredArmor.AllowsSupportDamage(__instance)))return true;__result=false;return false;}
}

