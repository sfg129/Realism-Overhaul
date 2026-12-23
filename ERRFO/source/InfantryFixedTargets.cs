using HarmonyLib;

namespace ERRFO;

internal static class InfantryFixedTargets
{
    internal enum Kind { None, MachineGun, Artillery }

    internal static Kind Classify(string name)
    {
        string id=ArmorThicknessPolicy.Normalize(name);
        if(id=="Battleship USA 1")return Kind.None;
        if(id is "M45Quadmount" or "MaximMG_AA" || ArmorThicknessPolicy.FixedGuns.Contains(id))
            return Kind.MachineGun;
        return ArtilleryDamagePolicy.Protected(id)?Kind.Artillery:Kind.None;
    }

    internal static bool Accepts(string? id,Kind kind)=>id switch
    {
        "bazooka" or "bazooka_m9a1" or "piat" or "panzershreck44m" => kind is Kind.MachineGun or Kind.Artillery,
        "boys_at_rifle" or "ptrd-41" or "pzb39" or "wz35" or "type97_at" => kind==Kind.Artillery,
        _=>false
    };

    private static Kind Identify(Vehicle? v)
    {
        if(v==null || v.TryCast<MovableVehicle>()!=null || v.TryCast<VehicleWithWheels>()!=null)return Kind.None;
        Kind kind=Classify(v.gameObject.name);
        return kind!=Kind.None && v.life>0 && !v.IsDisabled()?kind:Kind.None;
    }

    private static bool Operating(Soldier actor,Seats seat,Soldier? operatorUnit)=>
        operatorUnit!=null && operatorUnit.IsAlive && seat.connectedTurret!=null &&
        seat.unitSet?.Pointer==operatorUnit.Pointer && operatorUnit.GetCurrentVehicleSeat()?.Pointer==seat.Pointer &&
        ResourcesManager.IsEnemyFaction(actor.faction,operatorUnit.faction);

    private static bool Eligible(Soldier actor)=>actor!=null && actor.IsAI() && actor.IsAlive &&
        !actor.IsOnVehicle() && !WorkshopAiIsolation.Exempt(actor);

    // Use only the operator chosen by the game's own search, preserving its scoring,
    // distance, spotting and order checks. The gun must itself be visible too.
    internal static void Resolve(Soldier actor,ref Spottable target)
    {
        var unit=RoofTargetTypes.Read(target).Soldier;
        if(unit==null)return;
        var seat=unit.GetCurrentVehicleSeat();
        if(seat==null || seat.connectedTurret==null)return;
        var v=seat.GetSeatVehicle();
        var kind=Identify(v);
        if(kind==Kind.None || !Eligible(actor) || !Operating(actor,seat,unit))return;
        if(!Accepts(actor.GetHeldGun(0)?.item_id,kind) && !Accepts(actor.GetHeldGun(1)?.item_id,kind))return;
        var gun=v.Cast<Spottable>();
        if(!actor.CanSee(gun))return;
        actor.CurrentVisibleTarget=gun;
        target=gun;
    }

    internal struct Choice
    {
        internal IntPtr Current,Alternative;

        // Non-wheeled targets take the native "prefer non-AT" branch. Map just
        // its two predicates to "keep compatible gun, otherwise prefer compatible
        // alternative". Leave the switch, melee/mortar guards and refill to ER2.
        internal void Evaluate(IntPtr gun,ref bool result)
        {
            if(gun==IntPtr.Zero)return;
            if(gun==Current){result=Alternative!=IntPtr.Zero;Current=IntPtr.Zero;}
            else if(gun==Alternative){result=false;Alternative=IntPtr.Zero;}
        }
    }

    internal static Choice Select(SoldierAI ai)
    {
        var target=ai.visibleTarget;
        if(target==null)return default;
        var v=RoofTargetTypes.Read(target).Vehicle;
        var kind=Identify(v);
        if(kind==Kind.None)return default;
        var actor=ai.character;
        if(!Eligible(actor))return default;
        var current=actor.GetHeldGun(0);
        if(current==null || current.TryCast<KneeMortar>()!=null)return default;
        GenericGun? alternative=null;
        if(!Accepts(current.item_id,kind))
        {
            alternative=actor.GetHeldGun(1);
            if(alternative==null || !Accepts(alternative.item_id,kind))return default;
        }
        // Re-read the firing seat even for forced or cached vehicle targets.
        var seats=v!.seats;
        if(seats!=null)for(int i=0;i<seats.Length;i++)
        {
            var seat=seats[i];
            if(seat!=null && Operating(actor,seat,seat.unitSet) && seat.GetSeatVehicle()?.Pointer==v.Pointer)
                return new Choice{Current=current.Pointer,Alternative=alternative?.Pointer??IntPtr.Zero};
        }
        return default;
    }
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.GetBestVisibleEnemy))]
internal static class InfantryFixedTargetSearch
{
    private static void Postfix(Soldier __instance,ref Spottable __result)
    {
        if(__result==null || WorkshopAiIsolation.Active || !Compatibility.HasHook(nameof(InfantryFixedWeaponScope)) ||
            !Compatibility.HasHook(nameof(InfantryFixedWeaponChoice)))return;
        try{InfantryFixedTargets.Resolve(__instance,ref __result);}
        catch(Exception e){Compatibility.Error("InfantryFixedTargets","search",e);}
    }
}

[HarmonyPatch(typeof(SoldierAI),nameof(SoldierAI.UseBestWearedWeaponCheck))]
internal static class InfantryFixedWeaponScope
{
    [ThreadStatic] internal static InfantryFixedTargets.Choice Active;

    private static void Prefix(SoldierAI __instance,ref InfantryFixedTargets.Choice __state)
    {
        __state=Active;
        Active=default;
        if(WorkshopAiIsolation.Active)return;
        try{Active=InfantryFixedTargets.Select(__instance);}
        catch(Exception e){Compatibility.Error("InfantryFixedTargets","weapon",e);}
    }
    private static void Finalizer(InfantryFixedTargets.Choice __state)=>Active=__state;
}

[HarmonyPatch(typeof(GenericGun),nameof(GenericGun.IsAtWeapon))]
internal static class InfantryFixedWeaponChoice
{
    private static void Postfix(GenericGun __instance,ref bool __result)
        =>InfantryFixedWeaponScope.Active.Evaluate(__instance.Pointer,ref __result);
}
