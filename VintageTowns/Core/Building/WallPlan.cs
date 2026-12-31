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
    /// <summary>Wall blocks filling the two triangles under the roof's ends, in a longhouse 7 wide.</summary>
    public const int GableBlocks = 2 * (5 + 3 + 1);
    /// <summary>Wall blocks in a 7 by 13 longhouse: the outline, three high, less the two doorways, and the gable ends.</summary>
    public const int LonghouseBlocks = 36 * Height - Doors * DoorHeight + GableBlocks;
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
    public static IEnumerable<(int x, int up, int z)> Walls(Rect r, Facing faces, int doorCount = Doors)
    {
        var doors = DoorsOf(r, faces)[..doorCount];   // the front door first
        for (int up = 1; up <= Height; up++)
            foreach (var (x, z) in FloorPlan.Cells(r))
            {
                if (x != r.X && x != r.MaxX && z != r.Z && z != r.MaxZ) continue;
                bool doorway = up <= DoorHeight && System.Array.Exists(doors, d => d.x == x && d.z == z);
                if (!doorway) yield return (x, up, z);
            }
        // The gable ends: each layer of the triangle one block narrower at both sides than the one below
        bool alongX = faces is Facing.North or Facing.South;
        int across = alongX ? r.Depth : r.Width;
        for (int k = 1; k <= across / 2; k++)
            for (int c = k; c <= across - 1 - k; c++)
            {
                yield return alongX ? (r.X, Height + k, r.Z + c) : (r.X + c, Height + k, r.Z);
                yield return alongX ? (r.MaxX, Height + k, r.Z + c) : (r.X + c, Height + k, r.MaxZ);
            }
    }

    /// <summary>The four posts that hold the roof over a covered yard, lowest layer first.</summary>
    public static IEnumerable<(int x, int up, int z)> Posts(Rect yard)
    {
        for (int up = 1; up <= Height; up++)
            foreach (var (x, z) in new[] { (yard.X, yard.Z), (yard.MaxX, yard.Z), (yard.X, yard.MaxZ), (yard.MaxX, yard.MaxZ) })
                yield return (x, up, z);
    }

    /// <summary>The step out from a column of the outline to the ground beside it.</summary>
    public static (int dx, int dz) Outward(Rect r, int x, int z) =>
        (x == r.X ? -1 : x == r.MaxX ? 1 : 0, z == r.Z ? -1 : z == r.MaxZ ? 1 : 0);
}
