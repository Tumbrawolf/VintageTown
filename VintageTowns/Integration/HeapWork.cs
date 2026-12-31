using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// The spoil heaps (decision 593): whole blocks set down in a yard, and taken up again when wanted. The blocks in the world are
/// the stock; the town only notes which cells hold one, so they are counted and found like a chest.
/// </summary>
public static class HeapWork
{
    /// <summary>Every cell of every yard, heaped or not, with whose it is: a delivery may be addressed to an empty one.</summary>
    private static readonly Dictionary<BlockCoord, TownData> noted = new();

    private static BlockPos Pos(BlockCoord c) => new(c.X, c.Y, c.Z);

    public static bool Is(BlockCoord c) => noted.ContainsKey(c);

    public static bool InYard(TownData town, BlockCoord c) => town.Yards.Any(y => Heaps.Cells(y).Contains(c));

    private static bool Heaped(IBlockAccessor ba, BlockCoord c) => ba.GetBlock(Pos(c)).Code?.Path is { } path && Heaps.Heapable(path);

    /// <summary>What taking a heaped block up gives: soil comes up bare, whatever has grown on it.</summary>
    private static ItemStack Goods(IWorldAccessor world, BlockCoord c)
    {
        var block = world.BlockAccessor.GetBlock(Pos(c));
        if (block.Code.Path.StartsWith("soil-") && world.GetBlock(block.CodeWithVariant("grasscoverage", "none")) is { } bare) block = bare;
        return new ItemStack(block);
    }

    /// <summary>What a heaped cell holds, to be counted and looked through; nothing put in it stays.</summary>
    public static IInventory Snapshot(IWorldAccessor world, BlockCoord c)
    {
        var inv = new InventoryGeneric(1, "vintagetownsheap-" + c.X + "_" + c.Y + "_" + c.Z, world.Api);
        if (Heaped(world.BlockAccessor, c)) inv[0].Itemstack = Goods(world, c);
        return inv;
    }

    public static void Refresh(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        var now = new List<BlockCoord>();
        foreach (var cell in town.Yards.SelectMany(Heaps.Cells))
        {
            noted[cell] = town;
            // Land not loaded is taken to be as it was
            if (ba.GetChunkAtBlockPos(Pos(cell)) == null ? town.Heaps.Contains(cell) : Heaped(ba, cell)) now.Add(cell);
        }
        town.Heaps = now;
    }

    /// <summary>Empty, with something to rest on.</summary>
    private static bool Open(IBlockAccessor ba, BlockCoord c)
    {
        var p = Pos(c);
        if (ba.GetChunkAtBlockPos(p) == null) return false;
        var b = ba.GetBlock(p);
        return (b.Id == 0 || b.Replaceable >= 6000) && !ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid()
            && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index];
    }

    /// <summary>The next open place in a yard, from the yard nearest.</summary>
    public static BlockCoord? Room(IWorldAccessor world, TownData town, Vec3d from)
    {
        foreach (var yard in town.Yards.OrderBy(y => new BlockCoord(y.MinX, y.Y, y.MinZ).DistanceSq(from.X, from.Y, from.Z)))
            foreach (var cell in Heaps.Cells(yard))
                if (Open(world.BlockAccessor, cell)) return cell;
        return null;
    }

    /// <summary>A delivery to a yard cell by someone who does not say for which town.</summary>
    public static int Put(IWorldAccessor world, BlockCoord here, ItemSlot source) =>
        noted.TryGetValue(here, out var town) ? Put(world, town, here, source) : 0;

    /// <summary>Heaps what of the slot it can on the yard this cell is in. Returns how many went down.</summary>
    public static int Put(IWorldAccessor world, TownData town, BlockCoord here, ItemSlot source)
    {
        if (source.Itemstack is not { Class: EnumItemClass.Block } stack || !Heaps.Heapable(stack.Collectible.Code.Path)) return 0;
        var yard = town.Yards.FirstOrDefault(y => Heaps.Cells(y).Contains(here));
        if (yard == null) return 0;
        var ba = world.BlockAccessor;
        int put = 0;
        foreach (var cell in Heaps.Cells(yard))
        {
            if (source.Empty) break;
            if (!Open(ba, cell)) continue;
            ba.SetBlock(stack.Block.BlockId, Pos(cell));
            source.TakeOut(1);
            if (!town.Heaps.Contains(cell)) town.Heaps.Add(cell);
            noted[cell] = town;
            put++;
        }
        if (put > 0) source.MarkDirty();
        return put;
    }

    /// <summary>Takes up matching blocks from the heaps, the one walked to and then its neighbours, never from under another.</summary>
    public static int Take(IWorldAccessor world, BlockCoord here, IInventory into, System.Func<ItemStack, bool> match, int max)
    {
        if (!noted.TryGetValue(here, out var town)) return 0;
        var ba = world.BlockAccessor;
        int taken = 0;
        while (taken < max)
        {
            var next = town.Heaps.Where(c => Heaped(ba, c) && !Heaped(ba, new BlockCoord(c.X, c.Y + 1, c.Z)) && match(Goods(world, c)))
                .OrderBy(c => c.DistanceSq(here.X, here.Y, here.Z)).Cast<BlockCoord?>().FirstOrDefault();
            if (next is not { } cell) break;
            var source = new DummySlot(Goods(world, cell));
            var target = into.FirstOrDefault(s => s.Itemstack is { } there && there.Collectible.GetMergableQuantity(there, source.Itemstack, EnumMergePriority.AutoMerge) > 0)
                ?? into.FirstOrDefault(s => s.Empty);
            if (target == null || source.TryPutInto(world, target, 1) <= 0) break;
            target.MarkDirty();
            ba.SetBlock(0, Pos(cell));
            town.Heaps.Remove(cell);
            taken++;
        }
        return taken;
    }

    /// <summary>Level open ground near home for a yard, clear of what is planned or built.</summary>
    public static SpoilYard? FindSite(IBlockAccessor ba, TownData town, List<Rect> taken)
    {
        SpoilYard? best = null;
        double bestScore = double.MaxValue;
        var p = new BlockPos(0, 0, 0);
        int cx = town.Center.X, cz = town.Center.Z;
        for (int x = cx - 80; x <= cx + 80; x += 4)
            for (int z = cz - 80; z <= cz + 80; z += 4)
            {
                int minX = x - Heaps.Width / 2, minZ = z - Heaps.YardDeep / 2;
                double distance = System.Math.Sqrt((x - cx) * (double)(x - cx) + (z - cz) * (double)(z - cz));
                if (distance >= bestScore || taken.Any(r => minX - 2 < r.X + r.Width && minX + Heaps.Width + 2 > r.X && minZ - 2 < r.Z + r.Depth && minZ + Heaps.YardDeep + 2 > r.Z)) continue;
                if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) continue;
                int ground = ba.GetRainMapHeightAt(x, z), level = 0;
                bool fine = true;
                for (int ox = 0; ox < Heaps.Width && fine; ox++)
                    for (int oz = 0; oz < Heaps.YardDeep && fine; oz++)
                    {
                        if (ba.GetChunkAtBlockPos(p.Set(minX + ox, 1, minZ + oz)) == null) { fine = false; break; }
                        int top = ba.GetRainMapHeightAt(minX + ox, minZ + oz);
                        p.Set(minX + ox, top, minZ + oz);
                        if (System.Math.Abs(top - ground) > 1 || !MineWork.Ground(ba.GetBlock(p).Code?.Path ?? "") || ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).Id != 0) fine = false;
                        else if (top == ground) level++;
                    }
                // Level enough that most of it can be used
                if (!fine || level < Heaps.Width * Heaps.YardDeep * 7 / 10) continue;
                bestScore = distance;
                best = new SpoilYard { MinX = minX, MinZ = minZ, Y = ground };
            }
        return best;
    }
}
