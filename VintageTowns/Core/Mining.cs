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
    public const int BranchDepth = 4;
    /// <summary>The shortest and longest a dead end is driven, and how many a mine has.</summary>
    public const int GalleryLeast = 3, GalleryMost = 8, DeadEnds = 4;

    /// <summary>With nobody near enough to see, a dead end goes this much quicker: it is only there for the look of the place.</summary>
    public const float Unwatched = 0.2f;
    /// <summary>A player within this many blocks can see the miner at work.</summary>
    public const int SeenWithin = 128;

    /// <summary>How many dead ends a mine of a depth has: more, the further down it goes.</summary>
    public static int DeadEndsFor(int depth) => DeadEnds + depth / 16;
    /// <summary>The deepest a shaft is sunk: as far as the world goes (decision 588).</summary>
    public const int MostDeep = 254;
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
    public static BlockCoord Feet(MineData mine, int column)
    {
        // A shaft goes straight down a block in from the start, and the level runs on from its foot
        int along = !mine.Shaft ? column : column == 0 ? 0 : 1 + Math.Max(0, column - mine.Depth);
        return new(mine.Entry.X + mine.Dx * along, mine.Entry.Y - Math.Min(column, mine.Depth), mine.Entry.Z + mine.Dz * along);
    }

    /// <summary>Whether a column is a rung of the shaft: one block, with a ladder to be hung in it.</summary>
    public static bool Rung(MineData mine, int column) => mine.Shaft && column >= 1 && column <= mine.Depth;

    /// <summary>The blocks to clear in a column, given where one stands in it.</summary>
    public static IEnumerable<BlockCoord> CellsAt(MineData mine, int column, BlockCoord feet, bool step) =>
        Rung(mine, column) ? new[] { feet } : Cells(feet, step && !mine.Shaft);

    /// <summary>The block a rung's ladder hangs on: the one back towards the start, which is never dug.</summary>
    public static BlockCoord Behind(MineData mine, BlockCoord rung) => new(rung.X - mine.Dx, rung.Y, rung.Z - mine.Dz);

    /// <summary>That side of a block, numbered north, east, south, west.</summary>
    public static int LadderSide(MineData mine) => mine.Dz > 0 ? 0 : mine.Dx < 0 ? 1 : mine.Dz < 0 ? 2 : 3;

    /// <summary>The level stretch at the foot of a shaft, and the rungs between one torch niche and the next.</summary>
    public const int Drift = 3, NicheEvery = 5;

    /// <summary>
    /// Ladder shafts to ore too deep for a straight cutting (decision 589), each ending beside it. Every one that could be started
    /// is offered, for the ground to be checked.
    /// </summary>
    public static IEnumerable<MineData> Shafts(BlockCoord ore, Func<int, int, int?> surfaceY)
    {
        foreach (var (dx, dz) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
            foreach (var (nx, nz) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
            {
                int x = ore.X + nx - dx * (1 + Drift), z = ore.Z + nz - dz * (1 + Drift);
                // The ground must be level over the mouth
                if (surfaceY(x, z) is not { } top || surfaceY(x + dx, z + dz) != top) continue;
                int depth = top + 1 - ore.Y;
                if (depth < 2 || depth > MostDeep) continue;
                yield return new MineData { Entry = new BlockCoord(x, top + 1, z), Dx = dx, Dz = dz, Depth = depth, Run = depth + Drift, Ore = ore, Shaft = true };
            }
    }

    /// <summary>The blocks to clear at a standing place, top first: three high on the steps, two on the level.</summary>
    public static IEnumerable<BlockCoord> Cells(BlockCoord feet, bool step)
    {
        for (int up = step ? 2 : 1; up >= 0; up--) yield return new BlockCoord(feet.X, feet.Y + up, feet.Z);
    }

    /// <summary>The level columns of a side tunnel from one column to beside the ore: along x first, then along z.</summary>
    public static List<BlockCoord> ToOre(BlockCoord from, BlockCoord ore)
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

    /// <summary>
    /// The level columns of a tunnel driven blind from one standing place (decision 584). It leaves rock between itself and the
    /// tunnels already there: it stops short of running into or alongside one, and is null when that leaves nothing worth driving.
    /// </summary>
    public static List<BlockCoord>? Gallery(BlockCoord from, int dx, int dz, int length, ICollection<BlockCoord> standing)
    {
        var path = new List<BlockCoord>();
        for (int i = 1; i <= length; i++)
        {
            var at = new BlockCoord(from.X + dx * i, from.Y, from.Z + dz * i);
            bool crowds = false;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    var next = new BlockCoord(at.X + x, at.Y, at.Z + z);
                    // Where it leaves from, and at the very mouth whatever is around that, is no crowding
                    bool atMouth = i == 1 && Math.Abs(next.X - from.X) <= 1 && Math.Abs(next.Z - from.Z) <= 1 && !next.Equals(at);
                    // Stairs beside it a step or two up or down count as well as anything level with it
                    for (int y = -2; y <= 2; y++)
                        if (!next.Equals(from) && !atMouth && standing.Contains(new BlockCoord(next.X, next.Y + y, next.Z))) crowds = true;
                }
            if (crowds) break;
            path.Add(at);
        }
        return path.Count >= 2 ? path : null;
    }
}
