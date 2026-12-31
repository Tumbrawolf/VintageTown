using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// The town's quarry (decision 585): a square near home dug down a layer at a time for stone, with a stair left along one side so
/// there is always a way out.
/// </summary>
public static class Quarrying
{
    public const int Small = 10, Large = 20;
    /// <summary>A town of this many marks out the larger quarry.</summary>
    public const int LargeTown = 16;
    /// <summary>How far from the middle of town one is looked for, how uneven its ground may be, and how deep its soil.</summary>
    public const int Reach = 96, Uneven = 2, SoilMost = 5;
    /// <summary>Stones the town holds before the rock is taken in whole blocks, and soil past which it is left lying.</summary>
    public const int StonesWanted = 32, SoilWanted = 64;

    public static int SizeFor(int people) => people >= LargeTown ? Large : Small;
    public static int DepthFor(int size) => size >= Large ? 12 : 8;

    /// <summary>
    /// The level a column is dug down to: blocks above it are taken. Along the west side it is left a block higher with each step,
    /// which is the stair.
    /// </summary>
    public static int Floor(QuarryData quarry, int x, int z) =>
        quarry.Top - (x == quarry.MinX ? Math.Min(z - quarry.MinZ, quarry.Depth) : quarry.Depth);
}
