using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>A block to be quarried and where to stand to take it.</summary>
public record QuarryTarget(BlockCoord Block, BlockCoord Stand, bool Ore);

/// <summary>The quarry in the world (decision 585): choosing its ground and saying what to take next.</summary>
public static class QuarryWork
{
    public static QuarryData? Active(TownData town) => town.Quarries.FirstOrDefault(q => !q.Done);

    private static string Path(Block b) => b.Code is { Domain: "game" } c ? c.Path : "";

    /// <summary>
    /// Ground for a quarry of this size: open, near level, clear of everything the town has spoken for, with rock not far under
    /// the soil. Nearest to town and shallowest to rock is best; null when there is none in the loaded land.
    /// </summary>
    public static QuarryData? Find(IBlockAccessor ba, TownData town, int size, List<Rect> taken)
    {
        QuarryData? best = null;
        double bestScore = double.MaxValue;
        var p = new BlockPos(0, 0, 0);
        int cx = town.Center.X, cz = town.Center.Z, half = size / 2;
        for (int x = cx - Quarrying.Reach; x <= cx + Quarrying.Reach; x += 5)
            for (int z = cz - Quarrying.Reach; z <= cz + Quarrying.Reach; z += 5)
            {
                double distance = Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
                if (distance >= bestScore) continue;
                int minX = x - half, minZ = z - half;
                // Room round it for the fence
                if (taken.Any(r => minX - 3 < r.X + r.Width && minX + size + 3 > r.X && minZ - 3 < r.Z + r.Depth && minZ + size + 3 > r.Z)) continue;
                if (!Open(ba, minX, minZ, size)) continue;
                double soil = 0;
                bool rocky = true;
                foreach (var (sx, sz) in new[] { (x, z), (minX + 1, minZ + 1), (minX + size - 2, minZ + 1), (minX + 1, minZ + size - 2), (minX + size - 2, minZ + size - 2) })
                {
                    p.Set(sx, 0, sz);
                    int top = ba.GetRainMapHeightAt(sx, sz), down = 0;
                    while (down <= Quarrying.SoilMost && !Path(ba.GetBlock(p.Set(sx, top - down, sz))).StartsWith("rock-")) down++;
                    if (down > Quarrying.SoilMost) { rocky = false; break; }
                    soil += down / 5.0;
                }
                if (!rocky || distance + soil * 15 >= bestScore) continue;
                bestScore = distance + soil * 15;
                best = new QuarryData { MinX = minX, MinZ = minZ, Size = size, Top = ba.GetRainMapHeightAt(minX, minZ), Depth = Quarrying.DepthFor(size) };
            }
        return best;
    }

    private static bool Open(IBlockAccessor ba, int minX, int minZ, int size)
    {
        var p = new BlockPos(0, 0, 0);
        int low = int.MaxValue, high = int.MinValue;
        for (int x = minX - 1; x <= minX + size; x++)
            for (int z = minZ - 1; z <= minZ + size; z++)
            {
                if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) return false;
                int top = ba.GetRainMapHeightAt(x, z);
                p.Set(x, top, z);
                if (!MineWork.Ground(Path(ba.GetBlock(p))) || ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).Id != 0) return false;
                low = Math.Min(low, top);
                high = Math.Max(high, top);
                if (high - low > Quarrying.Uneven) return false;
            }
        return true;
    }

    /// <summary>
    /// What can be taken now, best first: the highest ground, so the floor goes down evenly and is always walked back up, then
    /// nearest the stair. Ore the town has had its share of is left standing, and so is whatever is under it.
    /// </summary>
    public static List<QuarryTarget> Candidates(IBlockAccessor ba, QuarryData quarry, System.Func<BlockCoord, bool> wanted)
    {
        var found = new List<(QuarryTarget target, int far)>();
        var p = new BlockPos(0, 0, 0);
        for (int x = quarry.MinX; x <= quarry.MaxX; x++)
            for (int z = quarry.MinZ; z <= quarry.MaxZ; z++)
            {
                int y = quarry.Top + 3, floor = Quarrying.Floor(quarry, x, z);
                while (y > floor && !MineWork.Fills(ba.GetBlock(p.Set(x, y, z)))) y--;
                if (y <= floor) continue;
                var block = ba.GetBlock(p.Set(x, y, z));
                if (!MineWork.Ground(Path(block))) continue;
                if (BlockFacing.ALLFACES.Any(f => ba.GetBlock(p.AddCopy(f), BlockLayersAccess.Fluid).Id != 0)) continue;
                // Never open the roof of a cave
                if (!ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                bool ore = MineWork.IsOre(block);
                var at = new BlockCoord(x, y, z);
                if (ore && !wanted(at)) continue;
                if (StandBy(ba, x, y, z) is not { } stand) continue;
                int deep = Math.Clamp(quarry.Top - y + 1, 0, quarry.Depth);
                found.Add((new QuarryTarget(at, stand, ore), x - quarry.MinX + Math.Abs(z - quarry.MinZ - deep)));
            }
        return found.OrderByDescending(f => f.target.Block.Y).ThenBy(f => f.far).Select(f => f.target).ToList();
    }

    private static bool Clear(IBlockAccessor ba, int x, int y, int z) => !MineWork.Fills(ba.GetBlock(new BlockPos(x, y, z)));

    /// <summary>A place beside a block to stand: level with it in what is already dug, or a step up, or on the block itself.</summary>
    private static BlockCoord? StandBy(IBlockAccessor ba, int x, int y, int z)
    {
        foreach (var f in BlockFacing.HORIZONTALS)
        {
            int nx = x + f.Normali.X, nz = z + f.Normali.Z;
            if (!Clear(ba, nx, y - 1, nz) && Clear(ba, nx, y, nz) && Clear(ba, nx, y + 1, nz)) return new BlockCoord(nx, y, nz);
            if (!Clear(ba, nx, y, nz) && Clear(ba, nx, y + 1, nz) && Clear(ba, nx, y + 2, nz)) return new BlockCoord(nx, y + 1, nz);
        }
        return Clear(ba, x, y + 1, z) && Clear(ba, x, y + 2, z) ? new BlockCoord(x, y + 1, z) : null;
    }
}
