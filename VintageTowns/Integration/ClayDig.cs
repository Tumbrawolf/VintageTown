using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Clay lying at the surface near town, dug by hand a block at a time (decision 596).</summary>
public static class ClayDig
{
    private const int Reach = 112;
    private const long LookEveryMs = 5 * 60_000, ShunMs = 30 * 60_000;

    private static readonly Dictionary<string, (long at, List<BlockPos> clay)> seen = new();
    private static readonly Dictionary<BlockPos, long> shunned = new();

    private static string Key(BlockPos p) => $"clay:{p.X},{p.Y},{p.Z}";

    private static bool IsRawClay(Block b) => b.Code?.Path.StartsWith("rawclay-") == true;

    /// <summary>The surface clay near town, as last looked for; reading this much ground is not done often.</summary>
    public static List<BlockPos> Known(IWorldAccessor world, AreaWork areas, TownData town)
    {
        if (seen.TryGetValue(town.Id, out var had) && world.ElapsedMilliseconds - had.at < LookEveryMs) return had.clay;
        var ba = world.BlockAccessor;
        var taken = areas.Planned(town);
        var clay = new List<BlockPos>();
        var p = new BlockPos(0, 0, 0);
        for (int x = town.Center.X - Reach; x <= town.Center.X + Reach; x++)
            for (int z = town.Center.Z - Reach; z <= town.Center.Z + Reach; z++)
            {
                if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) continue;
                p.Set(x, ba.GetRainMapHeightAt(x, z), z);
                if (IsRawClay(ba.GetBlock(p)) && !taken.Any(r => x >= r.X && x < r.X + r.Width && z >= r.Z && z < r.Z + r.Depth)) clay.Add(p.Copy());
            }
        seen[town.Id] = (world.ElapsedMilliseconds, clay);
        world.Logger.Notification("[VintageTowns] {0}: {1} block(s) of clay at the surface near home", town.Name, clay.Count);
        return clay;
    }

    private static BlockCoord Cell(BlockPos p) => new(p.X, p.Y, p.Z);

    /// <summary>The deposit a block of clay belongs to, traced the first time any of it is met, as a vein of ore is.</summary>
    private static VeinData BedOf(IWorldAccessor world, TownData town, BlockCoord cell)
    {
        foreach (var bed in town.ClayBeds)
            if (bed.Cells.Contains(cell)) return bed;
        var ba = world.BlockAccessor;
        var cells = Mining.Vein(cell, c => c.Y >= 2 && IsRawClay(ba.GetBlock(new BlockPos(c.X, c.Y, c.Z))));
        var all = cells.ToHashSet();
        var known = town.ClayBeds.FirstOrDefault(b => b.Cells.Any(all.Contains));
        if (known == null) town.ClayBeds.Add(known = new VeinData());
        known.Cells.AddRange(cells.Except(known.Cells).ToList());
        world.Logger.Notification("[VintageTowns] {0}: a clay deposit of {1} at {2}, {3} of it for the town", town.Name, known.Cells.Count, cell, known.Left);
        return known;
    }

    /// <summary>The clay of deposits the town has had its share of.</summary>
    public static HashSet<BlockCoord> Spent(TownData town) => town.ClayBeds.Where(b => b.Left <= 0).SelectMany(b => b.Cells).ToHashSet();

    /// <summary>Whether this block of clay may still be the town's: the rest of a deposit is left in the ground.</summary>
    public static bool ForTown(IWorldAccessor world, TownData town, BlockPos p, HashSet<BlockCoord> spent)
    {
        if (spent.Contains(Cell(p))) return false;
        var bed = BedOf(world, town, Cell(p));
        if (bed.Left > 0) return true;
        spent.UnionWith(bed.Cells);
        return false;
    }

    /// <summary>Counts a block, still in the ground, as taken, and has what it drops come several times over, as ore does.</summary>
    public static void Share(IWorldAccessor world, TownData town, BlockPos p, IEnumerable<ItemStack> drops)
    {
        BedOf(world, town, Cell(p)).Taken.Add(Cell(p));
        foreach (var drop in drops) drop.StackSize *= Mining.ReturnLeast + world.Rand.Next(2);
    }

    /// <summary>Whether there is clay near home that the town may yet take.</summary>
    public static bool AnyForTown(IWorldAccessor world, AreaWork areas, TownData town)
    {
        var spent = Spent(town);
        return Known(world, areas, town).Any(p => !spent.Contains(Cell(p)));
    }

    /// <summary>Whether this block is still clay that can be taken without leaving a pit or letting water in.</summary>
    public static bool StillGood(IBlockAccessor ba, BlockPos p)
    {
        if (ba.GetChunkAtBlockPos(p) == null || !IsRawClay(ba.GetBlock(p)) || ba.GetRainMapHeightAt(p.X, p.Z) != p.Y) return false;
        var round = BlockFacing.HORIZONTALS.Select(f => p.AddCopy(f)).ToList();
        if (round.Append(p).Any(n => ba.GetBlock(n.UpCopy(), BlockLayersAccess.Fluid).Id != 0 || ba.GetBlock(n, BlockLayersAccess.Fluid).Id != 0)) return false;
        return Pottery.Diggable(p.Y, round.Select(n => ba.GetRainMapHeightAt(n.X, n.Z)).ToArray());
    }

    // Builders short of clay for cobblestone walls, and until when that stands: they need it with no potter in the town (decision 631)
    private static readonly Dictionary<string, long> forWalls = new();
    public const int WallClay = 16;

    public static void AskForWalls(IWorldAccessor world, TownData town) => forWalls[town.Id] = world.ElapsedMilliseconds + 10 * 60_000;

    public static bool WallsAsking(IWorldAccessor world, TownData town) => forWalls.TryGetValue(town.Id, out long until) && world.ElapsedMilliseconds < until;

    /// <summary>Clay is fetched for the potter while short, or for the walls.</summary>
    public static bool Wanted(IWorldAccessor world, TownData town, int stored) =>
        Core.Pottery.WantsClay(town, stored) || stored < WallClay && WallsAsking(world, town);

    /// <summary>The nearest clay nobody else is at, and where to stand to dig it.</summary>
    public static (BlockPos at, BlockCoord stand)? Next(IWorldAccessor world, VintageTownsModSystem mod, TownData town, string who, Vec3d from)
    {
        if (mod.Areas is not { } areas || mod.Walkers is not { } walkers) return null;
        var ba = world.BlockAccessor;
        long now = world.ElapsedMilliseconds;
        var spent = Spent(town);
        foreach (var p in Known(world, areas, town).OrderBy(p => p.DistanceSqTo(from.X, from.Y, from.Z)))
        {
            if (shunned.TryGetValue(p, out long until) && now < until || mod.Reservations.IsTakenByOther(Key(p), who, now) || !StillGood(ba, p) || !ForTown(world, town, p, spent)) continue;
            foreach (var side in BlockFacing.HORIZONTALS)
                for (int up = 1; up >= 0; up--)
                {
                    var n = p.AddCopy(side);
                    if (!walkers.Standable(n.X, p.Y + up, n.Z)) continue;
                    mod.Reservations.TryReserve(Key(p), who, now, 90_000);
                    return (p, new BlockCoord(n.X, p.Y + up, n.Z));
                }
        }
        return null;
    }

    public static void Release(VintageTownsModSystem mod, BlockPos p, string who) => mod.Reservations.Release(Key(p), who);

    /// <summary>Clay that could not be walked to is left alone for a while, or the same walk is tried for ever.</summary>
    public static void Shun(IWorldAccessor world, BlockPos p) => shunned[p.Copy()] = world.ElapsedMilliseconds + ShunMs;
}
