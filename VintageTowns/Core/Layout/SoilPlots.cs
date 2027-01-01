using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>
/// Rocky ground (decision 633): where there is no ground for a field, small plots are raised on the rock with soil carried to them,
/// and a town is not founded where there is too little soil even for that.
/// </summary>
public static class SoilPlots
{
    public const int Side = 5, Most = 3, Nearest = 8, Farthest = 48;
    /// <summary>The fewest columns of soil within <see cref="Reach"/> for a town to be founded.</summary>
    public const int FewestSoil = 150, Reach = 80;

    public static int SoilColumns(LandMap map, int cx, int cz, int reach = Reach)
    {
        int count = 0;
        for (int x = cx - reach; x <= cx + reach; x++)
            for (int z = cz - reach; z <= cz + reach; z++)
                if (map.At(x, z) is { Known: true, Wet: false, Ground: Ground.Soil }) count++;
        return count;
    }

    /// <summary>
    /// The nearest clear, near-level patch of ground for a plot: where it is, the height of its highest column and how much soil it
    /// takes to bring every column one block above that.
    /// </summary>
    public static (Rect area, int level, int soil)? Spot(LandMap map, int cx, int cz, IReadOnlyList<Rect> taken)
    {
        for (int r = Nearest; r <= Farthest; r += 2)
        {
            (Rect area, int level, int soil)? best = null;
            for (int dx = -r; dx <= r; dx += 2)
                for (int dz = -r; dz <= r; dz += 2)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    var area = new Rect(cx + dx, cz + dz, Side, Side);
                    if (Fit(map, area, taken) is { } fit && (best == null || fit.soil < best.Value.soil)) best = (area, fit.level, fit.soil);
                }
            if (best != null) return best;
        }
        return null;
    }

    private static (int level, int soil)? Fit(LandMap map, Rect area, IReadOnlyList<Rect> taken)
    {
        // A block clear of anything else, to walk round it
        if (taken.Any(t => area.X - 1 <= t.MaxX && area.MaxX + 1 >= t.X && area.Z - 1 <= t.MaxZ && area.MaxZ + 1 >= t.Z)) return null;
        var heights = new List<int>();
        for (int x = area.X; x <= area.MaxX; x++)
            for (int z = area.Z; z <= area.MaxZ; z++)
            {
                var c = map.At(x, z);
                if (!c.Known || c.Wet || (c.Cover & (Cover.Built | Cover.Ruin | Cover.Tree)) != 0) return null;
                heights.Add(c.Height);
            }
        int top = heights.Max();
        if (top - heights.Min() > 1) return null;
        return (top, heights.Sum(h => top - h + 1));
    }
}
