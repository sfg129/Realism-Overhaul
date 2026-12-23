using HarmonyLib;

namespace ERRFO;

// Only the synchronous native hit-feedback call reads the localized health.
// The shared movement/network pool is never temporarily rewritten.
internal static class GroundPartFeedback
{
    [ThreadStatic] internal static MobilityContext? Current;
    // Native tracksLife is the shared mobility pool, including pneumatic tires.
    // Its generic feedback may therefore carry "tracks" after a tire hit.
    // Correct only the presentation list; never rewrite damage or network health.
    internal static Il2CppSystem.Collections.Generic.List<VehicleInternalPart>? Normalize(
        Vehicle vehicle,MobilityContext? context,Il2CppSystem.Collections.Generic.List<VehicleInternalPart>? parts)
    {
        if(parts==null||!parts.Contains(VehicleInternalPart.tracks))return parts;
        var state=GroundMotion.FindVehicle(vehicle);
        bool tireHit=context?.Vehicle==vehicle.Pointer&&context.Part?.TryCast<VehicleDamageableWheelPart>()!=null;
        bool tiresOnly=state!=null&&state.Left==null&&state.Parts.Any(p=>!p.Track);
        if(!tireHit&&!tiresOnly)return parts;
        var corrected=new Il2CppSystem.Collections.Generic.List<VehicleInternalPart>();
        foreach(var part in parts)
        {
            var shown=part==VehicleInternalPart.tracks?VehicleInternalPart.wheel:part;
            if(!corrected.Contains(shown))corrected.Add(shown);
        }
        return corrected;
    }
    internal static void Complete(MobilityContext context,GroundMotion.State state)
    {
        if(context.HitHealth!=null&&!context.RepeatedMobilityHit&&!context.FeedbackSeen&&context.FeedbackShooter!=null)
            DamageFeedback.OnVehicleHit(context.FeedbackShooter,state.Vehicle,
                new Il2CppSystem.Collections.Generic.List<VehicleInternalPart>(),0,context.FeedbackPoint,context.WasActive);
    }
    internal static void Capture(MobilityContext context,Soldier? shooter,UnityEngine.Vector3 point)
    {
        try
        {
            var state=GroundMotion.FindVehicle(context.Part?.rootVeh);
            if(state==null||context.Part==null||!state.DamageParts.TryGetValue(context.Part.Pointer,out var health))return;
            context.RepeatedMobilityHit=health.Broken;
            context.FeedbackShooter=shooter;context.FeedbackPoint=point;context.WasActive=state.Vehicle.IsActive();
        }
        catch(Exception e){Compatibility.Error("GroundPartFeedback","capture",e);}
    }
    internal static bool TryLife(MovableVehicle vehicle,VehicleInternalPart part,out short life)
    {
        life=0;var context=Current;
        if(context==null||context.Vehicle!=vehicle.Pointer||context.HitHealth is not {} health
            ||part!=(health.Track?VehicleInternalPart.tracks:VehicleInternalPart.wheel))return false;
        life=(short)Math.Clamp(Math.Ceiling(health.Life),0,short.MaxValue);return true;
    }
}

[HarmonyPatch(typeof(DamageFeedback),nameof(DamageFeedback.OnVehicleHit))]
internal static class GroundPartFeedbackScopePatch
{
    private static bool Prefix(Vehicle __1,ref Il2CppSystem.Collections.Generic.List<VehicleInternalPart> __2,int __3,out MobilityContext? __state)
    {
        __state=GroundPartFeedback.Current;GroundPartFeedback.Current=null;
        try
        {
            var context=MobilityDamage.Current;
            if(__1!=null)__2=GroundPartFeedback.Normalize(__1,context,__2)!;
            if(__1==null||context?.Vehicle!=__1.Pointer)return true;
            if(context.RepeatedMobilityHit)
            {
                context.FeedbackSeen=true;
                // A round can continue from a broken track/tire into another part.
                // Remove only that mobility notification, using a private list so
                // the native damage event retains its original part collection.
                var repeatedPart=context.HitHealth?.Track==true?VehicleInternalPart.tracks:VehicleInternalPart.wheel;
                var filtered=new Il2CppSystem.Collections.Generic.List<VehicleInternalPart>();
                if(__2!=null)foreach(var hitPart in __2)if(hitPart!=repeatedPart)filtered.Add(hitPart);
                __2=filtered;
                return filtered.Count>0||__3>0||context.WasActive&&!__1.IsActive();
            }
            if(context.HitHealth is not {} health)return true;
            context.FeedbackSeen=true;
            GroundPartFeedback.Current=context;
            // Include the first destruction even when the pooled state reached
            // zero and native code omitted the localized part.
            var part=health.Track?VehicleInternalPart.tracks:VehicleInternalPart.wheel;
            if(__2!=null&&!__2.Contains(part))__2.Add(part);
        }
        catch(Exception e){GroundPartFeedback.Current=null;Compatibility.Error("GroundPartFeedback","native-fallback",e);}
        return true;
    }
    private static Exception? Finalizer(MobilityContext? __state,Exception? __exception)
    {GroundPartFeedback.Current=__state;return __exception;}
}

[HarmonyPatch(typeof(MovableVehicle),nameof(MovableVehicle.GetDamageFor))]
internal static class GroundPartFeedbackLifePatch
{
    private static void Postfix(MovableVehicle __instance,VehicleInternalPart __0,ref short __result)
    {if(GroundPartFeedback.TryLife(__instance,__0,out var life))__result=life;}
}
