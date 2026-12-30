using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>One cross-section of the paved strip: the cells side by side across the road, at one distance from the square.</summary>
public record RoadRow(int Arm, int FromSquare, List<(int x, int z)> Cells);

/// <summary>
/// The cells of the main road that get paved (decisions 398, 399): a strip down the middle of each road arm, taken in rows from the
/// square outward, one arm after the other. The arm itself is wider (7), with grass verges either side. <see cref="Profile"/> gives
/// the height each row is levelled to.
/// </summary>
public static class RoadPlan
{
    /// <summary>How wide the paved strip is: wide enough to pass a cart.</summary>
    public const int PavedWidth = 3;

    /// <summary>The most a cell is cut down or filled up to reach the road's height (decision 531); past that it is a cliff and left alone.</summary>
    public const int MaxLevelling = 8;

    public static List<RoadRow> Rows(TownLayout layout, int paved = PavedWidth)
    {
        var rows = new List<RoadRow>();
        var sq = layout.Square;
        int armIndex = -1;
        foreach (var arm in layout.RoadArms)
        {
            armIndex++;
            bool along = arm.Width >= arm.Depth;   // runs along X when it is the longer way
            int midAcross = along ? arm.Z + arm.Depth / 2 : arm.X + arm.Width / 2;
            int low = midAcross - paved / 2, high = low + paved - 1;
            var armRows = new List<RoadRow>();
            int from = along ? arm.X : arm.Z, to = along ? arm.MaxX : arm.MaxZ;
            int middle = along ? sq.MidX : sq.MidZ;
            int near = Math.Abs(from - middle) <= Math.Abs(to - middle) ? from : to;
            // A street starts at the end that meets a road or the square, wherever that lies from the middle
            bool Meets(int a) => along ? Joined(a, midAcross) : Joined(midAcross, a);
            bool Joined(int x, int z) => sq.Contains(x, z) || layout.RoadArms.Take(armIndex).Any(r => r.Contains(x, z));
            if (Meets(from - 1) != Meets(to + 1)) near = Meets(from - 1) ? from : to;
            for (int a = from; a <= to; a++)
            {
                var cells = new List<(int x, int z)>();
                for (int c = low; c <= high; c++)
                {
                    var cell = along ? (a, c) : (c, a);
                    if (!sq.Contains(cell.Item1, cell.Item2)) cells.Add(cell);   // the square stays unpaved for now
                }
                if (cells.Count == 0) continue;
                int dist = Math.Abs(a - near) + 1;
                armRows.Add(new RoadRow(armIndex, dist, cells));
            }
            rows.AddRange(armRows.OrderBy(r => r.FromSquare));
        }
        return rows;
    }

    public static List<(int x, int z)> Cells(TownLayout layout, int paved = PavedWidth)
    {
        var seen = new HashSet<(int, int)>();
        var cells = new List<(int x, int z)>();
        foreach (var row in Rows(layout, paved))
            foreach (var cell in row.Cells)
                if (seen.Add(cell)) cells.Add(cell);
        return cells;
    }

    /// <summary>
    /// The height of each row, walking outward from the square: the row's average ground, but never more than one block from the
    /// row before, so the road is a slope people can walk whatever the ground does. A row already paved keeps the height it has.
    /// <paramref name="start"/> is the height of what the arm leaves from (the square or another road), so the two meet.
    /// </summary>
    public static int[] Profile(IReadOnlyList<double> ground, IReadOnlyList<bool> paved, int? start = null)
    {
        var target = new int[ground.Count];
        for (int i = 0; i < ground.Count; i++)
        {
            int g = (int)Math.Round(ground[i]);
            if (paved[i] || i == 0 && start == null) target[i] = g;
            else if (i == 0) target[i] = Math.Clamp(g, start!.Value - 1, start.Value + 1);
            else target[i] = Math.Clamp(g, target[i - 1] - 1, target[i - 1] + 1);
        }
        return target;
    }
}
