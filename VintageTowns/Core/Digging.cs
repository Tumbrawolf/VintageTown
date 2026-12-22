using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>One column of a dig site: where its top diggable block is.</summary>
/// <param name="Wall">For a ladder column: the side the wall is on, 0 north, 1 east, 2 south, 3 west.</param>
public record DigColumn(int X, int Z, int TopY, int? FloorY = null, bool Ladder = false, int Wall = -1);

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

    /// <summary>How deep a site goes with no ladder to climb out by: one block, which can be stepped out of.</summary>
    public const int DepthWithoutLadder = 1;

    public static int FloorY(int lowerMarkerY, int depth) => lowerMarkerY - depth;

    /// <summary>
    /// Where along the edge facing the town the ladders go (decision 395): one in the middle of a short edge, two on an edge of 6 or more,
    /// three on 10 or more, always at least two blocks apart. Offsets are from the start of the edge, 0-based.
    /// </summary>
    public static int[] LadderOffsets(int edgeLength)
    {
        int count = edgeLength >= 10 ? 3 : edgeLength >= 6 ? 2 : 1;
        return Enumerable.Range(1, count).Select(k => edgeLength * k / (count + 1)).ToArray();
    }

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
