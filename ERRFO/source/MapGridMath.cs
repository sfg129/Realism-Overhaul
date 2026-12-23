using System.Globalization;

namespace ERRFO;

// All distances use world X/Z metres. UI lengths use the unzoomed map frame.
internal static class MapGridMath
{
    internal const double CellMetres = 100;
    // Preserve 100m cells until crowded; larger scales are only used on zoom-out.
    // Lengths are measured in the unzoomed map frame's UI units.
    internal static double CellStep(double unitsPerMetre)
    {
        const double minimumCellWidth = 100;
        if (unitsPerMetre * 100 >= minimumCellWidth) return 100;
        if (unitsPerMetre * 200 >= minimumCellWidth) return 200;
        if (unitsPerMetre * 500 >= minimumCellWidth) return 500;
        return 1000;
    }
    internal readonly record struct Bounds(double MinX, double MinZ, double MaxX, double MaxZ)
    {
        internal bool Valid => double.IsFinite(MinX) && double.IsFinite(MinZ)
            && double.IsFinite(MaxX) && double.IsFinite(MaxZ) && MaxX > MinX && MaxZ > MinZ;
    }

    internal readonly record struct Layout(double Step, int FirstX, int LastX, int FirstZ, int LastZ,
        double StartX, double EndX, double StartZ, double EndZ);

    internal static bool TryLayout(Bounds terrain, Bounds visible, double unitsPerMetre, out Layout layout)
    {
        layout = default;
        if (!terrain.Valid || !visible.Valid || !double.IsFinite(unitsPerMetre) || unitsPerMetre <= 0) return false;
        double minX = Math.Max(terrain.MinX, visible.MinX),maxX = Math.Min(terrain.MaxX, visible.MaxX);
        double minZ = Math.Max(terrain.MinZ, visible.MinZ),maxZ = Math.Min(terrain.MaxZ, visible.MaxZ);
        if (maxX <= minX || maxZ <= minZ) return false;
        double step = CellStep(unitsPerMetre);
        if ((terrain.MaxX - terrain.MinX) / step > int.MaxValue - 2
            || (terrain.MaxZ - terrain.MinZ) / step > int.MaxValue - 2) return false;
        // One extra cell covers panning until the next refresh. Draw only
        // the visible interval, anchored to the terrain at every scale.
        int firstX = (int)Math.Max(0, Math.Floor((minX - terrain.MinX) / step) - 1);
        int lastX = (int)Math.Min(Math.Floor((terrain.MaxX - terrain.MinX) / step), Math.Ceiling((maxX - terrain.MinX) / step) + 1);
        int firstZ = (int)Math.Max(0, Math.Floor((minZ - terrain.MinZ) / step) - 1);
        int lastZ = (int)Math.Min(Math.Floor((terrain.MaxZ - terrain.MinZ) / step), Math.Ceiling((maxZ - terrain.MinZ) / step) + 1);
        // Reject corrupt/extreme custom-map geometry without unbounded UI work.
        if (lastX - firstX > 4096 || lastZ - firstZ > 4096) return false;
        layout = new(step, firstX, lastX, firstZ, lastZ,
            Math.Max(terrain.MinX, terrain.MinX + firstX * step), Math.Min(terrain.MaxX, terrain.MinX + (lastX + 1) * step),
            Math.Max(terrain.MinZ, terrain.MinZ + firstZ * step), Math.Min(terrain.MaxZ, terrain.MinZ + (lastZ + 1) * step));
        return true;
    }

    internal static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    internal static string Distance(double metres) => metres >= 1000 ? Number(metres / 1000) + " km" : Number(metres) + " m";
}
