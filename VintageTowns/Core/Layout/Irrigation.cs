using System;
using System.Collections.Generic;

namespace VintageTowns.Core.Layout;

/// <summary>Where a field wants water (decision 433): farmland draws it from 4 blocks away, so one source serves a 9 by 9. Pure.</summary>
public static class Irrigation
{
    public const int Reach = 4, Span = 2 * Reach + 1;

    public static List<(int x, int z)> Holes(int minX, int minZ, int width, int depth)
    {
        var holes = new List<(int, int)>();
        int across = (width + Span - 1) / Span, down = (depth + Span - 1) / Span;
        for (int i = 0; i < across; i++)
            for (int j = 0; j < down; j++)
                holes.Add((minX + (2 * i + 1) * width / (2 * across), minZ + (2 * j + 1) * depth / (2 * down)));
        return holes;
    }
}
