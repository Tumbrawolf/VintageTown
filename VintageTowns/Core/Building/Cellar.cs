using System.Collections.Generic;

namespace VintageTowns.Core.Building;

/// <summary>
/// The town's cellar (decision 427): a room 5 by 5 and 2 high with a block of ground left over it. One hatch in a corner, with a ladder
/// below and a trapdoor flush with the ground. <c>x, y, z</c> everywhere is the hatch: the room's first column, at ground level. Pure rules.
/// </summary>
public static class Cellar
{
    /// <summary>The room inside, the outline with its walls, how far below the ground it goes and how many containers the town puts in.</summary>
    public const int Size = 5, Outline = Size + 2, Depth = 2, Containers = 8;

    public static bool Inside(int hx, int hy, int hz, int x, int y, int z) =>
        x >= hx && x < hx + Size && z >= hz && z < hz + Size && y < hy && y >= hy - Depth;

    /// <summary>The hatch column from the ground down, then the rest of the room from the top, so it is opened and laddered first.</summary>
    public static IEnumerable<(int x, int y, int z)> Hatch(int hx, int hy, int hz)
    {
        for (int y = hy; y >= hy - Depth; y--) yield return (hx, y, hz);
    }

    public static IEnumerable<(int x, int y, int z)> Room(int hx, int hy, int hz)
    {
        for (int y = hy - 1; y >= hy - Depth; y--)
            for (int z = hz; z < hz + Size; z++)
                for (int x = hx; x < hx + Size; x++)
                    if (x != hx || z != hz) yield return (x, y, z);
    }

    /// <summary>Where containers stand: every other place round the walls, never under the hatch.</summary>
    public static IEnumerable<(int x, int y, int z)> Spots(int hx, int hy, int hz)
    {
        for (int z = hz; z < hz + Size; z++)
            for (int x = hx; x < hx + Size; x++)
            {
                bool wall = x == hx || x == hx + Size - 1 || z == hz || z == hz + Size - 1;
                if (wall && (x - hx + z - hz) % 2 == 0 && (x != hx || z != hz)) yield return (x, hy - Depth, z);
            }
    }
}
