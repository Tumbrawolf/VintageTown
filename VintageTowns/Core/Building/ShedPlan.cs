using System.Collections.Generic;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// Where the chests stand inside the storage shed (decision 484), as offsets from its corner. Two deep down each side, leaving the
/// middle run clear: every chest is within two of it, and the door opens onto it or onto a gap left for it.
/// </summary>
public static class ShedPlan
{
    public static IEnumerable<(int x, int z)> ChestSpots(Facing door)
    {
        foreach (int z in new[] { 2, 4 }) { yield return (1, z); yield return (5, z); }
        if (door != Facing.West) yield return (1, 3);
        if (door != Facing.East) yield return (5, 3);
        foreach (int z in new[] { 2, 4 }) { yield return (2, z); yield return (4, z); }
    }
}
