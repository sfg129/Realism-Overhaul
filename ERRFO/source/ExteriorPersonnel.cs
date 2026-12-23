using UnityEngine;

namespace ERRFO;

// Body hits belong to one perforated plate's outgoing segment. They never
// substitute for a hull entry or participate in the vehicle damage budget.
internal static class ExteriorPersonnel
{
    internal readonly record struct Contact(Soldier Unit, Vector3 Point, float Distance);

    internal static float Amount(float original, float normalMm, float incomingMm)
    {
        if (!(original > 0 && normalMm > 0 && incomingMm > 0)) return 0;
        float value = original * (normalMm / incomingMm);
        return float.IsFinite(value) ? value : 0;
    }

    internal static bool InRange(float distance, float exit) =>
        exit >= 0 && distance >= exit && distance <= exit + 1f;

    internal static void Collect(GroundLayeredArmor.Frame frame, Soldier unit, Collider collider, Vector3 point, float distance)
    {
        try
        {
            var body = collider.GetComponentInParent<BodyPart>();
            if (body != null && body.unit?.Pointer == unit.Pointer && body.CanBeDamaged())
                Record(frame, unit, point, distance);
        }
        catch (Exception e) { Compatibility.Error("ExteriorPersonnel", "body contact", e); }
    }

    private static void Record(GroundLayeredArmor.Frame frame, Soldier unit, Vector3 point, float distance)
    {
        // PhysX returns unordered hits, often several limbs of one soldier.
        var list = frame.Personnel ??= new(2);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Unit.Pointer != unit.Pointer) continue;
            if (distance < list[i].Distance) list[i] = new(unit, point, distance);
            return;
        }
        list.Add(new(unit, point, distance));
    }

    private static bool AlreadyHit(GroundLayeredArmor.Frame frame, IntPtr unit)
    {
        for (var prior = frame.Previous; prior != null && prior.Ammo == frame.Ammo; prior = prior.Previous)
            if (prior.Personnel is { } contacts)
                foreach (var hit in contacts)
                    if (hit.Unit.Pointer == unit && hit.Distance < prior.PersonnelLimit) return true;
        return false;
    }

    internal static void Apply(GroundLayeredArmor.Frame frame, float stop, VehicleDamagablePart part,
        BulletData data, Vector3 fire, Soldier shooter)
    {
        if (frame.Personnel is not { Count: > 0 } contacts) return;
        frame.PersonnelLimit = stop;
        try
        {
            // Some native paths bypass the managed penetration callback.
            float incoming = float.IsNaN(frame.IncomingMm)
                ? FinalAmmoTables.Raw(data, Vector3.Distance(fire, frame.Point)) : frame.IncomingMm;
            float damage = Amount(data.PenetrationMaxDamage, part.armorThickness, incoming);
            if (damage <= 0) return;
            foreach (var hit in contacts)
            {
                var unit = hit.Unit;
                if (hit.Distance >= stop || unit == null || !unit.IsAlive ||
                    (shooter != null && shooter.Pointer == unit.Pointer) || AlreadyHit(frame, unit.Pointer)) continue;
                var seat = unit.currentVehicleSeat;
                if (seat != null && (!seat.showUnitSet || seat.unitSet?.Pointer != unit.Pointer)) continue;
                if (!BodyPart.AllowDamage(shooter == null ? null : shooter.faction, unit.faction)) continue;
                // No second body-location multiplier, penetration roll or explosion.
                float before = unit.life_total;
                unit.Damage(damage);
                if (shooter != null && unit != null && unit.life_total < before)
                    DamageFeedback.OnSoldierHit(shooter, unit, new Il2CppSystem.Nullable<Vector3>(hit.Point));
            }
        }
        catch (Exception e) { Compatibility.Error("ExteriorPersonnel", "after penetration", e); }
    }
}
