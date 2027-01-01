using System.Collections.Generic;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// Where the chests stand inside the storage shed (decision 484), as offsets from its corner. Two deep down each side, leaving the
/// middle run clear: every chest is within two of it, and the door opens onto it or onto a gap left for it.
/// </summary>
public static class ShedPlan
{
    /// <summary>Where tool racks hang (decision 635): the middle of the two end walls, but not across the door.</summary>
    public static IEnumerable<(int x, int z, string wall)> RackSpots(Facing door)
    {
        if (door != Facing.North) yield return (3, 1, "north");
        if (door != Facing.South) yield return (3, 5, "south");
    }

    public static IEnumerable<(int x, int z)> ChestSpots(Facing door)
    {
        foreach (int z in new[] { 2, 4 }) { yield return (1, z); yield return (5, z); }
        if (door != Facing.West) yield return (1, 3);
        if (door != Facing.East) yield return (5, 3);
        foreach (int z in new[] { 2, 4 }) { yield return (2, z); yield return (4, z); }
    }
}

/// <summary>Where tool racks hang in the other buildings (decision 635): the middle of the end walls, away from the door and the beds.</summary>
public static class RackPlan
{
    public static IEnumerable<(int x, int z, string wall)> Ends(Rect area, Facing door)
    {
        if (door is Facing.North or Facing.South)
        {
            yield return (area.X + 1, area.Z + area.Depth / 2, "west");
            yield return (area.MaxX - 1, area.Z + area.Depth / 2, "east");
        }
        else
        {
            yield return (area.X + area.Width / 2, area.Z + 1, "north");
            yield return (area.X + area.Width / 2, area.MaxZ - 1, "south");
        }
    }
}
