using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Building;

namespace VintageTowns.Core.Layout;

/// <summary>Where a work building, and the yard beside it, may go.</summary>
public record WorkPlot(Rect Building, Rect? Yard, Facing Faces);

/// <summary>Finds a work building a plot beside its work (decision 615). Pure rules.</summary>
public static class WorkPlots
{
    /// <summary>The nearest free, fairly level plot to the anchor, leaning towards the square; null when there is none.</summary>
    public static WorkPlot? Find(LandMap map, Design design, (int x, int z) anchor, (int x, int z) square, IReadOnlyList<Rect> keepOff,
        Func<int, int, bool> onRoad)
    {
        var spots = new List<(double score, WorkPlot plot, Rect all)>();
        for (int z = map.MinZ + 1; z <= map.MaxZ; z += 2)
            for (int x = map.MinX + 1; x <= map.MaxX; x += 2)
            {
                // The door looks towards the square
                int dx = square.x - (x + 5), dz = square.z - (z + 5);
                var faces = Math.Abs(dx) > Math.Abs(dz) ? (dx > 0 ? Facing.East : Facing.West) : dz > 0 ? Facing.South : Facing.North;
                var (building, yard, all) = At(design, x, z, faces);
                if (all.MaxX >= map.MaxX || all.MaxZ >= map.MaxZ) continue;
                double score = Math.Sqrt(Sq(all.MidX - anchor.x) + Sq(all.MidZ - anchor.z)) + 0.3 * Math.Sqrt(Sq(all.MidX - square.x) + Sq(all.MidZ - square.z));
                spots.Add((score, new WorkPlot(building, yard, faces), all));
            }
        spots.Sort((a, b) => a.score.CompareTo(b.score));

        for (int range = 1; range <= 3; range++)
            foreach (var (_, plot, all) in spots)
            {
                if (keepOff.Any(k => k.Overlaps(all, 2))) continue;
                var fit = map.Fit(all.X - 1, all.Z - 1, all.Width + 2, all.Depth + 2);
                if (!fit.AllKnown || fit.Built > 0 || fit.Ruins > 0 || fit.Wet > 0 || fit.Filled > 0 || fit.Range > range) continue;
                // Somebody can walk from its door to a road without crossing water or a building
                var (doorX, doorZ, outward) = WallPlan.DoorsOf(plot.Building, plot.Faces)[0];
                var start = (x: doorX + (outward == Facing.East ? 1 : outward == Facing.West ? -1 : 0), z: doorZ + (outward == Facing.South ? 1 : outward == Facing.North ? -1 : 0));
                if (Grounds.Path(start, onRoad, (px, pz) => (!map.Contains(px, pz) || !map.At(px, pz).Wet) && !plot.Building.Contains(px, pz)) == null) continue;   // land past the map is taken as walkable
                return plot;
            }
        return null;
    }

    private static double Sq(double v) => v * v;

    /// <summary>The building and its yard with the plot's lowest corner here: the yard is beyond one end of the ridge, a step apart.</summary>
    public static (Rect building, Rect? yard, Rect all) At(Design design, int x, int z, Facing faces)
    {
        bool alongX = faces is Facing.North or Facing.South;
        int w = alongX ? design.Along : design.Across, d = alongX ? design.Across : design.Along, y = design.Yard;
        var building = new Rect(x, z, w, d);
        if (y == 0) return (building, null, building);
        var yard = alongX ? new Rect(x + w + 1, z, y, y) : new Rect(x, z + d + 1, y, y);
        return (building, yard, alongX ? new Rect(x, z, w + 1 + y, Math.Max(d, y)) : new Rect(x, z, Math.Max(w, y), d + 1 + y));
    }
}
