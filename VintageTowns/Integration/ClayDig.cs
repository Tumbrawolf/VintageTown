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

    /// <summary>Whether this block is still clay that can be taken without leaving a pit or letting water in.</summary>
    public static bool StillGood(IBlockAccessor ba, BlockPos p)
    {
        if (ba.GetChunkAtBlockPos(p) == null || !IsRawClay(ba.GetBlock(p)) || ba.GetRainMapHeightAt(p.X, p.Z) != p.Y) return false;
        var round = BlockFacing.HORIZONTALS.Select(f => p.AddCopy(f)).ToList();
        if (round.Append(p).Any(n => ba.GetBlock(n.UpCopy(), BlockLayersAccess.Fluid).Id != 0 || ba.GetBlock(n, BlockLayersAccess.Fluid).Id != 0)) return false;
        return Pottery.Diggable(p.Y, round.Select(n => ba.GetRainMapHeightAt(n.X, n.Z)).ToArray());
    }

    /// <summary>The nearest clay nobody else is at, and where to stand to dig it.</summary>
    public static (BlockPos at, BlockCoord stand)? Next(IWorldAccessor world, VintageTownsModSystem mod, TownData town, string who, Vec3d from)
    {
        if (mod.Areas is not { } areas || mod.Walkers is not { } walkers) return null;
        var ba = world.BlockAccessor;
        long now = world.ElapsedMilliseconds;
        foreach (var p in Known(world, areas, town).OrderBy(p => p.DistanceSqTo(from.X, from.Y, from.Z)))
        {
            if (shunned.TryGetValue(p, out long until) && now < until || mod.Reservations.IsTakenByOther(Key(p), who, now) || !StillGood(ba, p)) continue;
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
