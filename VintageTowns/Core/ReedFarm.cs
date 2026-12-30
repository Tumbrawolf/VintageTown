using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>A cattail bed in the bottom of an old dig pit (decision 518). Pure rules.</summary>
public static class ReedFarm
{
    /// <summary>A pit narrower than this has no room for water with a way round it.</summary>
    public const int MinSide = 5;
    public const int RootsWanted = 32;

    /// <summary>The water cells: all but a walkway round the edge, the middle first, so each is poured from ground still dry.</summary>
    public static IEnumerable<(int x, int z)> Cells(int minX, int minZ, int maxX, int maxZ) =>
        PitPlan.CoverOrder(minX + 1, minZ + 1, maxX - 1, maxZ - 1).Reverse();
}
