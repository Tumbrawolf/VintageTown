using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// The raised plots on rocky ground (decision 633): which places still want soil, and where a digger can take a scattered patch of it
/// from without leaving a hole to fall into.
/// </summary>
public static class SoilPlotWork
{
    private const int Reach = 112;
    private const long LookEveryMs = 5 * 60_000, ShunMs = 30 * 60_000, HoldMs = 90_000;

    private static readonly Dictionary<string, (long at, List<BlockPos> soil)> seen = new();
    private static readonly Dictionary<BlockPos, long> shunned = new();

    private static string Key(BlockPos p) => $"soilplot:{p.X},{p.Y},{p.Z}";
    private static bool Clear(Block b) => b.Id == 0 || b.Replaceable >= 6000;
    private static bool IsTopsoil(Block b) => b.Code is { Domain: "game" } c && (c.Path.StartsWith("soil-") || c.Path.StartsWith("forestfloor-"));

    /// <summary>The places still waiting for a block of soil: the lowest empty one of each column.</summary>
    public static IEnumerable<BlockPos> Missing(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var plot in town.SoilPlots)
            for (int x = plot.MinX; x <= plot.MaxX; x++)
                for (int z = plot.MinZ; z <= plot.MaxZ; z++)
                {
                    var top = new BlockPos(x, plot.RimY, z);
                    if (ba.GetChunkAtBlockPos(top) == null || !Clear(ba.GetBlock(top))) continue;   // done, or something stands there
                    for (int y = plot.FloorY; y <= plot.RimY; y++)
                    {
                        var p = new BlockPos(x, y, z);
                        if (Clear(ba.GetBlock(p))) { yield return p; break; }
                    }
                }
    }

    /// <summary>The nearest place for soil nobody else is at, and where to stand to put it there.</summary>
    public static (BlockPos at, BlockCoord stand)? NextPlace(IWorldAccessor world, VintageTownsModSystem mod, TownData town, string who, Vec3d from) =>
        Pick(world, mod, who, Missing(world, town).OrderBy(p => p.Y).ThenBy(p => p.DistanceSqTo(from.X, from.Y, from.Z)));

    /// <summary>The nearest patch of soil to take.</summary>
    public static (BlockPos at, BlockCoord stand)? NextPatch(IWorldAccessor world, VintageTownsModSystem mod, TownData town, string who, Vec3d from)
    {
        long now = world.ElapsedMilliseconds;
        return Pick(world, mod, who, Patches(world, mod, town).Where(p => StillThere(world, p)).OrderBy(p => p.DistanceSqTo(from.X, from.Y, from.Z)));
    }

    private static (BlockPos at, BlockCoord stand)? Pick(IWorldAccessor world, VintageTownsModSystem mod, string who, IEnumerable<BlockPos> spots)
    {
        if (mod.Walkers is not { } walkers) return null;
        long now = world.ElapsedMilliseconds;
        int tried = 0;
        foreach (var p in spots)
        {
            if (shunned.TryGetValue(p, out long until) && now < until || mod.Reservations.IsTakenByOther(Key(p), who, now)) continue;
            foreach (var side in BlockFacing.HORIZONTALS)
                for (int up = 1; up >= -1; up--)
                {
                    var n = p.AddCopy(side);
                    if (!walkers.Standable(n.X, p.Y + up, n.Z)) continue;
                    mod.Reservations.TryReserve(Key(p), who, now, HoldMs);
                    return (p, new BlockCoord(n.X, p.Y + up, n.Z));
                }
            if (++tried >= 40) break;
        }
        return null;
    }

    /// <summary>Soil at the surface with the sky over it, no lower than the ground round it, off anything the town uses.</summary>
    private static List<BlockPos> Patches(IWorldAccessor world, VintageTownsModSystem mod, TownData town)
    {
        if (seen.TryGetValue(town.Id, out var had) && world.ElapsedMilliseconds - had.at < LookEveryMs) return had.soil;
        var ba = world.BlockAccessor;
        var taken = mod.Areas?.Planned(town) ?? new();
        var soil = new List<BlockPos>();
        var p = new BlockPos(0, 0, 0);
        for (int x = town.Center.X - Reach; x <= town.Center.X + Reach; x++)
            for (int z = town.Center.Z - Reach; z <= town.Center.Z + Reach; z++)
            {
                if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) continue;
                p.Set(x, ba.GetRainMapHeightAt(x, z), z);
                if (IsTopsoil(ba.GetBlock(p)) && !taken.Any(r => x >= r.X && x < r.X + r.Width && z >= r.Z && z < r.Z + r.Depth)
                    && !town.SoilPlots.Any(s => x >= s.MinX && x <= s.MaxX && z >= s.MinZ && z <= s.MaxZ)) soil.Add(p.Copy());
            }
        seen[town.Id] = (world.ElapsedMilliseconds, soil);
        world.Logger.Notification("[VintageTowns] {0}: {1} patch(es) of soil to carry to the plots", town.Name, soil.Count);
        return soil;
    }

    /// <summary>Still soil with the sky over it, and digging it would not leave a hole more than a step deep.</summary>
    public static bool StillThere(IWorldAccessor world, BlockPos p)
    {
        var ba = world.BlockAccessor;
        if (ba.GetChunkAtBlockPos(p) == null || !IsTopsoil(ba.GetBlock(p)) || !Clear(ba.GetBlock(p.UpCopy()))) return false;
        return Pottery.Diggable(p.Y, BlockFacing.HORIZONTALS.Select(f => ba.GetTerrainMapheightAt(p.AddCopy(f))).ToArray());
    }

    public static void Release(VintageTownsModSystem mod, BlockPos p, string who) => mod.Reservations.Release(Key(p), who);

    /// <summary>A place that could not be walked to is left alone for a while, or the same walk is tried for ever.</summary>
    public static void Shun(IWorldAccessor world, BlockPos p) => shunned[p.Copy()] = world.ElapsedMilliseconds + ShunMs;
}
