using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>
/// The cells of the main road that get paved (decision 398): a strip down the middle of each road arm, nearest the square first,
/// so the road grows outward from the square, one arm after the other (never hopping between the two ends). The arm itself is wider (7), with grass verges either side.
/// </summary>
public static class RoadPlan
{
    /// <summary>How wide the paved strip is: wide enough to pass a cart.</summary>
    public const int PavedWidth = 3;

    public static List<(int x, int z)> Cells(TownLayout layout, int paved = PavedWidth)
    {
        var cells = new List<((int x, int z) cell, int arm, int fromSquare)>();
        int armIndex = -1;
        var sq = layout.Square;
        foreach (var arm in layout.RoadArms)
        {
            armIndex++;
            bool along = arm.Width >= arm.Depth;   // runs along X when it is the longer way
            int midAcross = along ? arm.Z + arm.Depth / 2 : arm.X + arm.Width / 2;
            int low = midAcross - paved / 2, high = low + paved - 1;
            if (along)
            {
                for (int x = arm.X; x <= arm.MaxX; x++)
                    for (int z = low; z <= high; z++)
                        cells.Add(((x, z), armIndex, Math.Max(Math.Max(sq.X - x, x - sq.MaxX), 0)));
            }
            else
            {
                for (int z = arm.Z; z <= arm.MaxZ; z++)
                    for (int x = low; x <= high; x++)
                        cells.Add(((x, z), armIndex, Math.Max(Math.Max(sq.Z - z, z - sq.MaxZ), 0)));
            }
        }
        // A cell lying in two arms or in the square itself is paved once; the square stays unpaved for now
        return cells.Where(c => !sq.Contains(c.cell.x, c.cell.z)).GroupBy(c => c.cell).Select(g => g.First())
            .OrderBy(c => c.arm).ThenBy(c => c.fromSquare).ThenBy(c => c.cell.x).ThenBy(c => c.cell.z).Select(c => c.cell).ToList();
    }
}
