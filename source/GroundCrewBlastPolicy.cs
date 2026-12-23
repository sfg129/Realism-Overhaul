namespace ERRFO;

internal static class GroundCrewBlastPolicy
{
    internal static bool InRange(float distanceSquared, float radius, float? outerRadius = null)
    {
        float limit = outerRadius ?? 2f * radius;
        return float.IsFinite(radius) && radius > 0 && float.IsFinite(limit) && limit >= radius
            && float.IsFinite(distanceSquared) && distanceSquared >= 0 && distanceSquared <= limit * limit;
    }
    // LVT transports use the native landing-craft hierarchy, but are ground
    // amphibious vehicles. Other landing craft and airborne transports stay out.
    internal static bool AmphibiousGround(string? id)
        => string.Equals(id,"LVT2_MGs",StringComparison.OrdinalIgnoreCase)
        || string.Equals(id,"LVT4_MGs",StringComparison.OrdinalIgnoreCase)
        || string.Equals(id,"LVT2",StringComparison.OrdinalIgnoreCase)
        || string.Equals(id,"LVT4",StringComparison.OrdinalIgnoreCase);
    // Fractions of native damage after distance falloff. Both equalities
    // (P == T and 3P == T) belong to the lowest penetration tier.
    internal static float Factor(bool covered, bool gap, float penetration, float maxThickness,
        float distanceSquared, float radius, float? outerRadius = null)
    {
        if (!InRange(distanceSquared, radius, outerRadius)) return 0;
        if (!covered) return 1;
        float r2 = radius * radius;
        if (penetration > maxThickness)
            return gap ? (distanceSquared <= r2 ? .8f : .4f) : (distanceSquared <= r2 ? .6f : 0);
        if (penetration < maxThickness && 3f * penetration > maxThickness)
            return gap ? (distanceSquared <= r2 ? .6f : 0) : (distanceSquared <= .25f * r2 ? .2f : 0);
        return gap && distanceSquared <= r2 ? .2f : 0;
    }
}
