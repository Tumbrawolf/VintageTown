using System;
using System.Collections.Generic;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// How a town's mine is laid out (decision 577): a cutting one block wide that goes down a step for every block forward, so it is
/// walked in and out with no ladders, then runs level to the ore. One wide, its roof never spans further than rock holds itself.
/// Side tunnels for more ore are only driven once it is deep enough.
/// </summary>
public static class Mining
{
    /// <summary>How far down a mine must be before side tunnels are driven from it.</summary>
    public const int BranchDepth = 8;
    public const int MostDepth = 24, MostRun = 48, MostBranch = 48, TorchEvery = 5;
    /// <summary>How far from the middle of town the miner works.</summary>
    public const int Nearby = 200;

    /// <summary>A town takes one block in this many of each vein and leaves the rest in the ground (decision 583).</summary>
    public const int OneIn = 4;

    /// <summary>What a block of the town's share gives, as a multiple of what it would give anyone else: from this to one more.</summary>
    public const int ReturnLeast = 3;

    /// <summary>The most blocks traced as one vein.</summary>
    public const int MostVein = 2048;

    /// <summary>Every ore block joined to one, corners included.</summary>
    public static List<BlockCoord> Vein(BlockCoord seed, Func<BlockCoord, bool> isOre)
    {
        var found = new List<BlockCoord> { seed };
        var seen = new HashSet<BlockCoord> { seed };
        for (int i = 0; i < found.Count && found.Count < MostVein; i++)
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        var at = new BlockCoord(found[i].X + x, found[i].Y + y, found[i].Z + z);
                        if (found.Count < MostVein && seen.Add(at) && isOre(at)) found.Add(at);
                    }
        return found;
    }

    private static readonly string[] Copper = { "nativecopper", "malachite" };

    /// <summary>Whether a block or find is copper: ore in rock, loose pieces on the ground, or what a scout or prospector noted.</summary>
    public static bool IsCopper(string pathOrKind)
    {
        foreach (var metal in Copper)
            if (pathOrKind.StartsWith(metal + " ") || pathOrKind.StartsWith("looseores-" + metal + "-")
                || pathOrKind.StartsWith("ore-") && pathOrKind.Contains("-" + metal + "-")) return true;
        return false;
    }

    /// <summary>
    /// A straight cutting from the surface that ends beside the ore, coming from the direction given. Null when the ground that
    /// way gives no good place to start. <paramref name="surfaceY"/> is the top ground block of a column, or null if unknown.
    /// </summary>
    public static MineData? Plan(BlockCoord ore, int dx, int dz, Func<int, int, int?> surfaceY)
    {
        for (int length = 2; length <= MostRun; length++)
        {
            int x = ore.X - dx * length, z = ore.Z - dz * length;
            if (surfaceY(x, z) is not { } top) continue;
            int feet = top + 1, depth = feet - ore.Y;
            if (depth < 0 || depth > MostDepth || depth > length - 1) continue;
            return new MineData { Entry = new BlockCoord(x, feet, z), Dx = dx, Dz = dz, Depth = depth, Run = length - 1, Ore = ore };
        }
        return null;
    }

    /// <summary>Where one stands in a column of the cutting; column 0 is the start, on the surface.</summary>
    public static BlockCoord Feet(MineData mine, int column) =>
        new(mine.Entry.X + mine.Dx * column, mine.Entry.Y - Math.Min(column, mine.Depth), mine.Entry.Z + mine.Dz * column);

    /// <summary>The blocks to clear at a standing place, top first: three high on the steps, two on the level.</summary>
    public static IEnumerable<BlockCoord> Cells(BlockCoord feet, bool step)
    {
        for (int up = step ? 2 : 1; up >= 0; up--) yield return new BlockCoord(feet.X, feet.Y + up, feet.Z);
    }

    /// <summary>The level columns of a side tunnel from one column to beside the ore: along x first, then along z.</summary>
    public static List<BlockCoord> Side(BlockCoord from, BlockCoord ore)
    {
        var path = new List<BlockCoord>();
        int x = from.X, z = from.Z;
        while (Math.Abs(ore.X - x) + Math.Abs(ore.Z - z) > 1)
        {
            if (x != ore.X) x += Math.Sign(ore.X - x); else z += Math.Sign(ore.Z - z);
            path.Add(new BlockCoord(x, from.Y, z));
        }
        return path;
    }
}
