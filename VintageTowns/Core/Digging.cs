using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>One column of a dig site: where its top diggable block is.</summary>
public record DigColumn(int X, int Z, int TopY, int? FloorY = null);

/// <summary>
/// The digging rules (decision 389). A dig site is worked a layer at a time from the top down, so the pit stays even and can always be
/// walked out of; nothing is dug below the depth limit, and never right under the digger's feet.
/// </summary>
public static class Digging
{
    /// <summary>How many blocks below the ground at the markers a dig site may go (JOBS.md: depth limit).</summary>
    public const int MaxDepth = 3;

    /// <summary>The lowest block that may be dug, given the lower marker's height (markers stand on the ground, so the surface is one below).</summary>
    public static int FloorY(int lowerMarkerY) => lowerMarkerY - MaxDepth;

    /// <summary>How deep a site goes (decision 394): a site needs room for a stair of one step per block along one side, so a narrow one goes only one deep.</summary>
    public static int DepthFor(int lengthAlongStair) => lengthAlongStair >= MaxDepth + 3 ? MaxDepth : 1;

    public static int FloorY(int lowerMarkerY, int depth) => lowerMarkerY - depth;

    /// <summary>
    /// The lowest block dug in a column of the exit stair, <paramref name="distance"/> blocks in from the edge: the stair keeps one step
    /// more soil per block towards the edge, so the pit can always be walked out of (steps of one block).
    /// </summary>
    public static int StairFloorY(int lowerMarkerY, int depth, int distance) => FloorY(lowerMarkerY, depth) + Math.Max(0, depth - distance);

    /// <summary>Don't dig more soil once the town holds this much: it keeps, but there is no use in a mountain of it.</summary>
    public const int SoilCap = 400;

    /// <summary>
    /// The next block to dig: from the highest layer that still has anything, the nearest to the digger that is not underfoot and
    /// not already taken. Null when the site is finished down to the floor.
    /// </summary>
    public static DigColumn? Next(IEnumerable<DigColumn> columns, int floorY, double fromX, double fromZ, Func<DigColumn, bool>? taken = null)
    {
        var open = columns.Where(c => c.TopY >= (c.FloorY ?? floorY) && !(taken?.Invoke(c) ?? false)
                                      && Math.Abs(c.X + 0.5 - fromX) + Math.Abs(c.Z + 0.5 - fromZ) > 1.2).ToList();
        if (open.Count == 0) return null;
        int layer = open.Max(c => c.TopY);
        return open.Where(c => c.TopY == layer)
            .OrderBy(c => (c.X + 0.5 - fromX) * (c.X + 0.5 - fromX) + (c.Z + 0.5 - fromZ) * (c.Z + 0.5 - fromZ))
            .First();
    }
}
