using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Final table data is applied after independent donor clones and their startup checks.
internal static class FinalAmmoTables
{
    internal sealed class Rule
    {
        public string Name{get;set;}="";public float Speed{get;set;}public float Caliber{get;set;}public float Mass{get;set;}
        // A non-null coefficient opts this exact ammunition definition into the
        // rebuilt flight. Mass (grams) and Speed are shared with the native data.
        public double? DragCx{get;set;}public bool DragApproximation{get;set;}
        public string BallisticReference{get;set;}="";
        // Some private support rounds deliberately inherit their donor's native
        // penetration curve and effects. Opt them into flight without replacing
        // that gameplay with a sampled/linear penetration table.
        public bool RetainNativeGameplay{get;set;}
        internal void ValidateBallistics()
        {
            if(DragCx is not {} cx)return;
            if(!double.IsFinite(cx)||cx<=0||cx>5||!float.IsFinite(Mass)||Mass<=0
                ||!float.IsFinite(Speed)||Speed<=0||!float.IsFinite(Caliber)||Caliber<=0
                ||string.IsNullOrWhiteSpace(BallisticReference))throw new InvalidDataException("Invalid rebuilt ballistic definition");
        }
        public int Type{get;set;}public bool? Tracer{get;set;}public float? Damage{get;set;}
        public float[] Pen{get;set;}=Array.Empty<float>();public float[] Angles{get;set;}=Array.Empty<float>();
        // Absolute angle samples may be authored at a specified range. Their
        // normalized angular ratio already applies to Curve(distance); never
        // replace the muzzle penetration with a 500m sample or rescale nodes.
        public float AngleReferenceDistance{get;set;}
        // Some table edits change only the distance column and retain the original angle ratios.
        public bool IndependentAngleProfile{get;set;}
        public float Radius{get;set;}public float BlastPen{get;set;}public float BlastDamage{get;set;}public string Effect{get;set;}="";public bool ArmorAp{get;set;}internal Func<ProtectionLayer,float>? LayerCost;
        private static readonly float[] Distances={0,500,1000,2000};
        public float[]? PenDistances{get;set;}
        internal void ValidateDistances()
        {
            if(PenDistances is not {} nodes)return;
            if(nodes.Length!=4 || Pen.Length!=nodes.Length)
                throw new InvalidDataException("Penetration distances need four matching samples");
            for(int i=0;i<nodes.Length;i++)
                if(!float.IsFinite(nodes[i]) || nodes[i]<0 || (i>0 && nodes[i]<=nodes[i-1]))
                    throw new InvalidDataException("Invalid penetration distance order");
        }
        internal float Curve(float distance)
        {
            var nodes=PenDistances??Distances;
            if(Pen.Length==1||!(distance>nodes[0]))return Pen[0];
            return Interpolate(Pen,distance,nodes);
        }
        internal LowAngleResistance? LowAngle;
        internal float Equivalent(float angle,float thickness)
        {
            angle=Angle(angle);if(angle>=89.9999f)return 0;
            if(angle>0 && angle<30 && LowAngle!=null && thickness>0 && float.IsFinite(thickness))
            {
                float scale=LowAngle.Scale(angle,Caliber/thickness,Angles[0]/Angles[1]);
                // Callers already account for LOS geometry. Convert nominal
                // resistance to LOS capacity exactly once, after angle reduction.
                return Angles[0]/(scale*MathF.Cos(angle*MathF.PI/180));
            }
            float a=angle<=30?0:angle<=60?30:60;int i=angle<=30?0:angle<=60?1:2;
            float left=Angles[i]/MathF.Cos(a*MathF.PI/180),right=i==2?0:Angles[i+1]/MathF.Cos((a+30)*MathF.PI/180);
            return left+(right-left)*(angle-a)/30;
        }
        internal static float Angle(float a)=>MathF.Acos(Math.Clamp(MathF.Abs(MathF.Cos(a*MathF.PI/180)),0,1))*180/MathF.PI;
        private static float Interpolate(float[] v,float x,float[] nodes)
        {for(int i=1;i<nodes.Length;i++)if(x<=nodes[i])return v[i-1]+(v[i]-v[i-1])*(x-nodes[i-1])/(nodes[i]-nodes[i-1]);return v[^1];}
    }
    private sealed record Binding(BulletData Data,string Id,bool ArmorView);
    private sealed record Saved(BulletData Data,int Speed,int Pen,float Mass,float Caliber,ShellType Type,bool Tracer,float Damage,float Radius,float BlastPen,float BlastDamage,string Effect,BulletBehaviour Behavior)
    {
        internal static Saved Capture(BulletData b)=>new(b,b.speed,b.mmPenetration,b.mass_grains,b.caliber,b.shellType,b.always_tracer,b.penetrationDamage,b.explosion_radius,b.explosion_penetration,b.explosionDamage,b.explosion_particle_prefab,b.behaviour);
        internal void Restore(){Data.speed=Speed;Data.mmPenetration=Pen;Data.mass_grains=(int)Mass;Data.caliber=Caliber;Data.shellType=Type;Data.always_tracer=Tracer;Data.penetrationDamage=Damage;Data.explosion_radius=Radius;Data.explosion_penetration=BlastPen;Data.explosionDamage=BlastDamage;Data.explosion_particle_prefab=Effect;Data.behaviour=Behavior;}
    }
    private static Dictionary<string,Rule>? rules;
    private static readonly Dictionary<IntPtr,Binding> bindings=new();
    private static readonly List<Saved> saved=new();
    private static readonly Dictionary<float,Func<ProtectionLayer,float>> unboundLayerCosts=new();
    internal static bool Active{get;private set;}
    private static Dictionary<string,Rule> Rules
    {
        get
        {
            if(rules!=null)return rules;
            using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("ERRFO.FinalAmmoTables.json")??throw new InvalidDataException("Ammunition table missing");
            var loaded=JsonSerializer.Deserialize<Dictionary<string,Rule>>(stream)??throw new InvalidDataException("Empty ammunition table");
            foreach(var r in loaded.Values)r.ValidateDistances();
            foreach(var (id,r) in loaded)
                if((r.Type is 0 or 3 || r.ArmorAp) && r.Caliber>0 && float.IsFinite(r.Caliber)
                    && r.Angles.Length==3 && r.Angles[0]>0 && r.Angles[1]>0)
                    r.LowAngle=LowAngleResistance.For(id);
            return rules=loaded;
        }
    }
    // The private aircraft rounds are verified before live bindings are published.
    internal static Rule Definition(string id)=>Rules[id];
    internal static void Register(string id,BulletData data)
    {if(Rules.ContainsKey(id)){RebuiltBallistics.InvalidateProfile(data.Pointer);bindings[data.Pointer]=new(data,id,false);}}
    internal static void Inherit(BulletData copy,BulletData source,ShellType effective)
    {
        if(!bindings.TryGetValue(source.Pointer,out var b))return;
        var next=new Binding(copy,b.Id,b.ArmorView||effective!=source.shellType);RebuiltBallistics.InvalidateProfile(copy.Pointer);bindings[copy.Pointer]=next;
        if(Active)Write(next);
        HowitzerCharges.Inherit(copy,source);
    }
    internal static bool Find(BulletData data,out Rule rule)
    {rule=null!;return Active&&data!=null&&bindings.TryGetValue(data.Pointer,out var b)&&Rules.TryGetValue(b.Id,out rule!);}
    internal static string? BoundAmmoId(BulletData data)
        => Active&&data!=null&&bindings.TryGetValue(data.Pointer,out var binding)?binding.Id:null;
    internal static string? BoundAmmoIdByPointer(IntPtr pointer)
        =>Active&&bindings.TryGetValue(pointer,out var binding)?binding.Id:null;
    internal static IEnumerable<KeyValuePair<string,Rule>> BallisticRules=>Rules.Where(p=>p.Value.DragCx.HasValue);
    internal static void PreparePolicies()
    {
        // The edited BESA table replaces its previous three-round belt.
        for(int i=0;i<SupportBeltPolicy.Families.Length;i++)
        {
            var f=SupportBeltPolicy.Families[i];if(f.Id!="besa15")continue;
            SupportBeltPolicy.Families[i]=f with {Pattern=new[]{0,1},Rounds=new[]{f.Rounds[0]with{Name="AP"},f.Rounds[1]with{Name="AP-T"}}};
        }
    }
    internal static void Apply()
    {
        if(!Compatibility.HasHook(nameof(FinalAmmoCurve))||!Compatibility.HasHook(nameof(AngularArmorHit))||!Compatibility.HasHook(nameof(GroundLayeredArmorBudget)))
            throw new InvalidOperationException("Required penetration hook unavailable; previous ammunition rules retained");
        VolumeDeflection.Prepare(Rules.Values);
        foreach(var pair in MappedResources.bullets)Register(pair.Key,pair.Value);
        foreach(var b in bindings.Values.ToArray())
        {
            var before=Saved.Capture(b.Data);
            try{Write(b);saved.Add(before);}catch(Exception e){before.Restore();bindings.Remove(b.Data.Pointer);Compatibility.Error("FinalAmmoTables",b.Id,e);}
        }
        Active=true;
        var absent=Rules.Keys.Except(bindings.Values.Select(b=>b.Id)).ToArray();
        Compatibility.Report("FinalAmmoTables","startup","APPLIED",$"definitions={bindings.Count}; angle profiles={bindings.Values.Count(b=>Rules[b.Id].Angles.Length==3)}; missing={string.Join(",",absent)}; per-target fallback; no recurring scan");
        // One startup line makes the final, post-donor table application visible
        // even when routine compatibility successes are condensed.
        Plugin.Logger.LogInfo($"FINAL AMMO TABLES READY: active={Active}; definitions={Rules.Count};bound={bindings.Count};missing={string.Join(",",absent)}; sixPounderEarly=[{FinalSnapshot(SixPounderPolicy.Early)}]; sixPounderLateAndM1=[{FinalSnapshot(SixPounderPolicy.Late)}]; startup-only verification");
    }
    private static void Write(Binding b)
    {
        var r=Rules[b.Id];var d=b.Data;
        r.ValidateBallistics();
        if(r.RetainNativeGameplay)
        {
            if(!r.DragCx.HasValue||r.Pen.Length!=0||r.Angles.Length!=0)
                throw new InvalidDataException("Flight-only definition must retain native penetration");
            d.speed=(int)r.Speed;d.mass_grains=(int)MathF.Round(r.Mass/.06479891f);d.caliber=r.Caliber;
            VerifyFlightStats(b,r);return;
        }
        if(r.Pen.Length is not(1 or 4)||r.Pen.Any(p=>!float.IsFinite(p)||p<0)||r.Angles.Length is not(0 or 3)||r.Angles.Any(a=>!float.IsFinite(a)||a<0))throw new InvalidDataException("Invalid penetration table");
        if(!float.IsFinite(r.AngleReferenceDistance)||r.AngleReferenceDistance<0||r.Angles.Length==3&&!r.IndependentAngleProfile&&MathF.Abs(r.Curve(r.AngleReferenceDistance)-r.Angles[0])>.001f)throw new InvalidDataException("Angle penetration reference distance mismatch");
        d.speed=(int)r.Speed;d.mmPenetration=(int)r.Pen[0];d.mass_grains=(int)MathF.Round(r.Mass/.06479891f);d.caliber=r.Caliber;
        d.shellType=b.ArmorView?ShellType.AP:(ShellType)r.Type;
        if(r.Tracer is bool tracer)d.always_tracer=tracer;if(r.Damage is float damage)d.penetrationDamage=damage;
        d.explosion_radius=r.Radius;d.explosion_penetration=r.BlastPen;d.explosionDamage=r.BlastDamage;
        d.explosion_particle_prefab=r.Effect;
        if(r.Radius>0&&r.BlastDamage>0)d.behaviour=BulletBehaviour.ExplodeOnImpact;
        else if(r.Effect.Length==0||r.Effect==IncendiaryImpactFx.Id||r.Effect==MixedCannonPolicy.Effect)d.behaviour=(BulletBehaviour)0;
        // Startup / private-clone publication only, never a per-shot readback.
        VerifyFlightStats(b,r);
    }
    internal static bool HasAngles(BulletData b)=>Find(b,out var r)&&r.Angles.Length==3;
    internal static ArmorTrace Trace(BulletData b,float penetration,IEnumerable<ProtectionLayer> layers)
    {
        if(!Find(b,out var r))
        {
            float caliber=b.caliber;
            if(!float.IsFinite(caliber)||caliber<=0)return AircraftProtectionMath.Penetrate(penetration,layers);
            if(!unboundLayerCosts.TryGetValue(caliber,out var cost))
                unboundLayerCosts[caliber]=cost=layer=>ArmorIncidence.Thickness(caliber,layer.Thickness,
                    MathF.Acos(Math.Clamp(MathF.Abs(layer.Cosine),0,1))*180/MathF.PI);
            return AircraftProtectionMath.Penetrate(penetration,layers,cost);
        }
        r.LayerCost??=layer=>Cost(r,layer.Thickness,layer.Cosine);
        return AircraftProtectionMath.Penetrate(penetration,layers,r.LayerCost);
    }
    private static float Cost(Rule r,float thickness,float cosine)
    {
        float a=ArmorIncidence.Angle(r.Caliber,thickness,MathF.Acos(Math.Clamp(MathF.Abs(cosine),0,1))*180/MathF.PI);
        float adjustedCosine=MathF.Abs(MathF.Cos(a*MathF.PI/180));
        if(r.Angles.Length!=3)return MathF.Max(0,thickness)/MathF.Max(.0001f,adjustedCosine);
        float capacity=r.Equivalent(a,thickness)*adjustedCosine;
        return capacity<=.000001f?float.MaxValue:thickness*r.Angles[0]/capacity;
    }
    internal static void Forget(IntPtr p){bindings.Remove(p);RebuiltBallistics.InvalidateProfile(p);HowitzerCharges.ForgetData(p);}
    internal static float Raw(BulletData data,float distance)
    {AngularArmor.Suppress++;try{return data.CalculateMmPenetrationWithFallof(distance);}finally{AngularArmor.Suppress--;}}
    internal static float Resistance(BulletData data,float thickness,float angle)
    {
        angle=ArmorIncidence.Angle(data.caliber,thickness,angle);
        if(!Find(data,out var r)||r.Angles.Length!=3)return thickness/MathF.Max(.0001f,MathF.Abs(MathF.Cos(angle*MathF.PI/180)));
        float a=Rule.Angle(angle),capacity=r.Equivalent(a,thickness)*MathF.Abs(MathF.Cos(a*MathF.PI/180));
        return capacity<=.000001f?float.MaxValue:MathF.Max(0,thickness)*r.Angles[0]/capacity;
    }
    internal static bool Curve(BulletData data,float distance,out float value)
    {
        value=0;
        if(!Find(data,out var r))return data!=null&&SmallArmsPenetration.TryCurve(data.Pointer,distance,out value);
        if(r.RetainNativeGameplay)return false;
        if(RebuiltBallistics.DirectRocketPen(data,out value))return true;
        value=r.Curve(distance);return true;
    }
    internal static void Clear()
    {Active=false;for(int i=saved.Count-1;i>=0;i--)saved[i].Restore();saved.Clear();bindings.Clear();RebuiltBallistics.ClearProfileCache();unboundLayerCosts.Clear();AngularArmor.Clear();ArmorTypePatch.ClearViews();VolumeDeflection.Clear();}
    private static string FinalSnapshot(string id)=>MappedResources.bullets.TryGetValue(id,out var data)?
        $"{data.speed}m/s;nativePen={data.mmPenetration};distance={string.Join("/",Rules[id].Pen)};angles={string.Join("/",Rules[id].Angles)}":"MISSING";
    private static void VerifyFlightStats(Binding b,Rule r)
    {
        var d=b.Data;
        if(r.DragCx.HasValue&&(d.speed!=(int)r.Speed||d.mass_grains!=(int)MathF.Round(r.Mass/.06479891f)
            ||MathF.Abs(d.caliber-r.Caliber)>.0001f))throw new InvalidOperationException("Rebuilt ballistic native stats write failed: "+b.Id);
    }
}

internal static class AngularArmor
{
    internal readonly record struct Context(FinalAmmoTables.Rule? Rule,VehicleDamagablePart? Part,float Angle,BulletData? Ammo);
    [ThreadStatic] internal static Context Current;
    [ThreadStatic] internal static int Suppress;
    internal static Context Enter(VehicleDamagablePart p,BulletData b,float angle)
    {var before=Current;FinalAmmoTables.Find(b,out var r);Current=new(r?.Angles.Length==3?r:null,p,angle,b);return before;}
    internal static BulletData? AmmoFor(VehicleDamagablePart part)=>Current.Part?.Pointer==part.Pointer?Current.Ammo:null;
    internal static float Factor(BulletData data,VehicleDamagablePart part,float angle)
    {
        if(!FinalAmmoTables.Find(data,out var r)||r.Angles.Length!=3)return 1;
        float thickness=part.armorThickness;
        float a=FinalAmmoTables.Rule.Angle(ArmorIncidence.Angle(data.caliber,thickness,angle));
        float ratio=r.Angles[0]>0?r.Equivalent(a,thickness)/r.Angles[0]:0;
        return data.IsHe()||!part.considerAngledArmor?ratio*MathF.Abs(MathF.Cos(a*MathF.PI/180)):ratio;
    }
    internal static float Apply(BulletData b,float value)
    {
        if(Suppress>0)return value;
        if(Current.Part!=null&&T34VolumeArmor.Active(Current.Part))
            return T34VolumeArmor.PenetrationValue(Current.Part,b,value);
        if(Current.Rule==null||Current.Part==null||!FinalAmmoTables.Find(b,out var r)||!ReferenceEquals(r,Current.Rule))return value;
        float physical=Current.Part.armorThickness;
        if(!b.IsHe()&&Current.Part.considerAngledArmor)physical=ArmorIncidence.Thickness(b.caliber,physical,Current.Angle);
        if(ArmorGeometryLimits.Physical(Current.Part,b,Current.Angle,out float limited))physical=limited;
        // Native GetPenetrationAtAngle truncates to an integer. Remove that
        // fractional advantage so angular table nodes use the exact thickness.
        return MathF.Max(0,value*Factor(b,Current.Part,Current.Angle)-(physical-MathF.Floor(physical)));
    }
    internal static float Debit(BulletData b,VehicleDamagablePart p,float angle,float physical)
    {float factor=Factor(b,p,angle);return factor<=.000001f?float.MaxValue:physical/factor;}
    internal static void Clear(){Current=default;Suppress=0;}
}
[HarmonyPatch]
internal static class AngularArmorHit
{
    internal static IEnumerable<MethodBase> TargetMethods()=>ArmorTypePatch.TargetMethods();
    internal readonly record struct Scope(AngularArmor.Context Previous,bool Entered);
    [HarmonyPriority(Priority.Low)]private static void Prefix(VehicleDamagablePart __instance,BulletData __0,float __4,out Scope __state)=>__state=new(AngularArmor.Enter(__instance,__0,__4),true);
    private static Exception? Finalizer(Exception? __exception,Scope __state){if(__state.Entered)AngularArmor.Current=__state.Previous;return __exception;}
}
[HarmonyPatch(typeof(BulletData),nameof(BulletData.CalculateMmPenetrationWithFallof))]
internal static class FinalAmmoCurve
{
    [HarmonyPriority(Priority.First)]private static void Postfix(BulletData __instance,float __0,ref float __result)
    {if(FinalAmmoTables.Curve(__instance,__0,out var p))__result=p;}
}
[HarmonyPatch(typeof(HitmarkerGUI),"LateUpdate")]
internal static class AngularPreviewScope
{
    [ThreadStatic]internal static bool Active;
    private static bool failed;
    [ThreadStatic]internal static bool Resolved;
    [ThreadStatic]internal static BulletData? Ammo;
    private static void Prefix(){Active=!failed;Resolved=false;Ammo=null;VolumeArmorPreview.Begin();}
    private static Exception? Finalizer(Exception? __exception){Active=false;Ammo=null;return __exception;}
    internal static BulletData? GetAmmo()
    {
        if(Resolved)return Ammo;Resolved=true;
        try{
            var pc=PlayerController.currentController;var soldier=pc?.ControlledCharacter?.TryCast<Soldier>();
            var gun=soldier?.GetCurrentVehicleSeat()?.connectedTurret?.TryCast<TurretGun>();
            return Ammo=gun?.NextSelectedAmmo()??soldier?.GetHeldGun()?.GetBulletData();
        }catch(Exception e){failed=true;Compatibility.Report("AngularPreview","weapon lookup","ERROR_DISABLED",CompatibilityLedger.Describe(e));return null;}
    }
}
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.GetPenetrationAtAngle))]
internal static class AngularPreviewArmor
{
    private static void Postfix(VehicleDamagablePart __instance,float __0,ref int __result)
    {
        float shown=0;
        if(AngularPreviewScope.Active)shown=__instance.considerAngledArmor?__instance.armorThickness/Math.Max(.0001f,Math.Abs(MathF.Cos(__0*MathF.PI/180))):__instance.armorThickness;
        if(T34VolumeArmor.Active(__instance)&&T34VolumeArmor.Current.Damage)
            __result=(int)__instance.armorThickness; // Native comparison bridge, including its earlier scalar gate.
        else if(T34VolumeArmor.TryThickness(__instance,out float volume))
        {
            var shot=AngularArmor.AmmoFor(__instance)??(AngularPreviewScope.Active?AngularPreviewScope.GetAmmo():null);
            if(shot!=null)T34VolumeArmor.TryCost(__instance,shot,out volume);
            __result=volume>=int.MaxValue?int.MaxValue:(int)(AngularPreviewScope.Active?MathF.Ceiling(volume):MathF.Floor(volume));
            shown=volume;
            if(AngularPreviewScope.Active&&T34VolumeArmor.Variable(__instance)){VolumeArmorPreview.Mark(volume);return;}
        }
        else if(__instance.TryCast<VehicleDamageableTrackPart>()!=null){__result=10;shown=10;}
        else
        {
            var ammo=AngularArmor.AmmoFor(__instance)??(AngularPreviewScope.Active?AngularPreviewScope.GetAmmo():null);
            if(ammo!=null)
            {
                if(ArmorGeometryLimits.Physical(__instance,ammo,__0,out float capped))
                {
                    float required=AngularPreviewScope.Active?AngularArmor.Debit(ammo,__instance,__0,capped):capped;
                    shown=required;
                    __result=required>=int.MaxValue?int.MaxValue:(int)(AngularPreviewScope.Active?MathF.Ceiling(required):MathF.Floor(required));
                }
                else if(AngularPreviewScope.Active&&FinalAmmoTables.HasAngles(ammo))
                {
                    float v=FinalAmmoTables.Resistance(ammo,__instance.armorThickness,__0);
                    shown=v;
                    __result=v>=int.MaxValue?int.MaxValue:(int)MathF.Ceiling(v);
                }
                else if(ArmorIncidence.Applies(ammo.caliber,__instance.armorThickness))
                {__result=ArmorIncidence.NativeThickness(ammo.caliber,__instance.armorThickness,__0);if(AngularPreviewScope.Active)shown=ArmorIncidence.Thickness(ammo.caliber,__instance.armorThickness,__0);}
            }
        }
        if(AngularPreviewScope.Active)VolumeArmorPreview.MarkFixed(__instance.armorThickness,shown);
    }
}
