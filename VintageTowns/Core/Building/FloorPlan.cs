using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>Levelling a footprint and laying its floor (decision 409). Pure rules.</summary>
public static class FloorPlan
{
    /// <summary>The most a column is cut or filled; beyond this it is left alone.</summary>
    public const int MaxLevelling = 3;

    /// <summary>The floor's height: the rounded average of the ground under the footprint, so cutting and filling roughly balance.</summary>
    public static int Level(IReadOnlyCollection<int> ground) =>
        ground.Count == 0 ? 0 : (int)Math.Round(ground.Average(), MidpointRounding.AwayFromZero);

    /// <summary>Packed earth one column takes: one per block raised, one to replace the top of level or high ground, none when the floor is there already.</summary>
    public static int Earth(int ground, int level, bool floored) => ground < level ? level - ground : floored ? 0 : 1;

    public static IEnumerable<(int x, int z)> Cells(Rect r)
    {
        for (int x = r.X; x <= r.MaxX; x++)
            for (int z = r.Z; z <= r.MaxZ; z++)
                yield return (x, z);
    }
}
