namespace ERRFO;

// WT ricochet.blk knots converted to degrees from the surface normal.
// Evaluate each ratio row independently: their angle grids differ.
internal sealed class ArmorRicochet
{
    private readonly record struct Row(float Ratio, (float Angle, float Chance)[] Points)
    {
        internal float At(float angle)
        {
            var a = Points[0];
            if (angle <= a.Angle) return a.Chance;
            for (int i = 1; i < Points.Length; ++i)
            {
                var b = Points[i];
                if (angle <= b.Angle)
                    return a.Chance + (b.Chance - a.Chance) * ((angle - a.Angle) / (b.Angle - a.Angle));
                a = b;
            }
            return a.Chance;
        }
    }

    private readonly Row[] rows;
    private ArmorRicochet(params Row[] rows) => this.rows = rows;

    internal float Chance(float angle, float ratio)
    {
        var a = rows[0];
        if (ratio <= a.Ratio) return a.At(angle);
        for (int i = 1; i < rows.Length; ++i)
        {
            var b = rows[i];
            if (ratio <= b.Ratio)
            {
                float lo = a.At(angle);
                return lo + (b.At(angle) - lo) * ((ratio - a.Ratio) / (b.Ratio - a.Ratio));
            }
            a = b;
        }
        return a.At(angle);
    }

    internal static readonly ArmorRicochet AP = new(
        new Row(1f, new[] { (0f, 0f), (47f, 0f), (49f, 0.005f), (50f, 0.3f), (60f, 0.5f), (65f, 1f), (90f, 1f) }),
        new Row(1.3f, new[] { (0f, 0f), (48f, 0f), (49f, 0.002f), (50f, 0.2f), (60f, 0.4f), (66f, 1f), (90f, 1f) }),
        new Row(1.5f, new[] { (0f, 0f), (48f, 0f), (49f, 0.001f), (50f, 0.1f), (60f, 0.3f), (67f, 0.5f), (68f, 1f), (90f, 1f) }),
        new Row(1.65f, new[] { (0f, 0f), (66f, 0f), (67f, 0.1f), (68f, 0.5f), (73f, 0.9f), (75f, 1f), (90f, 1f) }),
        new Row(3f, new[] { (0f, 0f), (69f, 0f), (70f, 0.1f), (73f, 0.5f), (75f, 0.9f), (80f, 1f), (90f, 1f) }),
        new Row(6f, new[] { (0f, 0f), (69f, 0f), (72f, 0.1f), (75f, 0.5f), (78f, 0.9f), (82f, 1f), (90f, 1f) }));

    internal static readonly ArmorRicochet APBC = new(
        new Row(0.9f, new[] { (0f, 0f), (48f, 0f), (49f, 0.005f), (50f, 0.05f), (60f, 0.4f), (62f, 0.55f), (65f, 0.95f), (71f, 1f), (90f, 1f) }),
        new Row(1f, new[] { (0f, 0f), (48f, 0f), (49f, 0.005f), (50f, 0.05f), (60f, 0.35f), (62f, 0.37f), (67f, 0.9f), (71f, 1f), (90f, 1f) }),
        new Row(1.3f, new[] { (0f, 0f), (48f, 0f), (49f, 0.002f), (52f, 0.05f), (60f, 0.3f), (62f, 0.35f), (67f, 0.87f), (71f, 1f), (90f, 1f) }),
        new Row(1.5f, new[] { (0f, 0f), (50f, 0f), (52f, 0f), (53f, 0.02f), (60f, 0.15f), (63f, 0.2f), (67f, 0.4f), (71f, 1f), (90f, 1f) }),
        new Row(1.65f, new[] { (0f, 0f), (67f, 0f), (69f, 0.1f), (72f, 0.5f), (77f, 1f), (90f, 1f) }),
        new Row(3f, new[] { (0f, 0f), (70f, 0f), (73f, 0.1f), (74f, 0.5f), (80f, 1f), (90f, 1f) }),
        new Row(6f, new[] { (0f, 0f), (75f, 0f), (76f, 0.1f), (80f, 0.5f), (83f, 1f), (90f, 1f) }));

    internal static readonly ArmorRicochet APCR = new(
        new Row(0.5f, new[] { (74f, 0f), (75f, 0.05f), (76f, 1f), (90f, 1f) }),
        new Row(1f, new[] { (66f, 0f), (70f, 0.5f), (72f, 1f), (90f, 1f) }));
}
