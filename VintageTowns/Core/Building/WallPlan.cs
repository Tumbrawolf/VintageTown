using System.Collections.Generic;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// The longhouse's walls and doors (decision 410): walls <see cref="Height"/> high round the footprint, with a door in the middle of each
/// long side. Pure rules; heights count up from the floor block.
/// </summary>
public static class WallPlan
{
    public const int Height = 3, DoorHeight = 2;
    public const int Doors = 2;
    /// <summary>Wall blocks in a 7 by 13 longhouse: the outline, three high, less the two doorways.</summary>
    public const int LonghouseBlocks = 36 * Height - Doors * DoorHeight;
    /// <summary>Planks one plank wall block takes (the game's recipe).</summary>
    public const int PlanksPerBlock = 4;

    /// <summary>The doors' columns and the way each looks out: the front one first.</summary>
    public static (int x, int z, Facing outward)[] DoorsOf(Rect r, Facing faces)
    {
        bool alongX = faces is Facing.North or Facing.South;
        var north = (r.MidX, r.Z, Facing.North);
        var south = (r.MidX, r.MaxZ, Facing.South);
        var west = (r.X, r.MidZ, Facing.West);
        var east = (r.MaxX, r.MidZ, Facing.East);
        if (alongX) return faces == Facing.North ? new[] { north, south } : new[] { south, north };
        return faces == Facing.West ? new[] { west, east } : new[] { east, west };
    }

    /// <summary>Every wall block, lowest layer first: (x, height above the floor, z).</summary>
    public static IEnumerable<(int x, int up, int z)> Walls(Rect r, Facing faces)
    {
        var doors = DoorsOf(r, faces);
        for (int up = 1; up <= Height; up++)
            foreach (var (x, z) in FloorPlan.Cells(r))
            {
                if (x != r.X && x != r.MaxX && z != r.Z && z != r.MaxZ) continue;
                bool doorway = up <= DoorHeight && System.Array.Exists(doors, d => d.x == x && d.z == z);
                if (!doorway) yield return (x, up, z);
            }
    }

    /// <summary>The step out from a column of the outline to the ground beside it.</summary>
    public static (int dx, int dz) Outward(Rect r, int x, int z) =>
        (x == r.X ? -1 : x == r.MaxX ? 1 : 0, z == r.Z ? -1 : z == r.MaxZ ? 1 : 0);
}
