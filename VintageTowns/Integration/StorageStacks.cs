using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>The ground stacks of a town's storage areas (decision 418): where goods go, and which stacks hold some.</summary>
public static class StorageStacks
{
    private static BlockPos Pos(BlockCoord c) => new(c.X, c.Y, c.Z);

    /// <summary>Whether the game lays these on the ground in heaps; food and tools it lays singly or against a wall, and those stay indoors.</summary>
    public static bool Lies(ItemStack goods) => goods.Collectible.GetBehavior<CollectibleBehaviorGroundStorable>()?.StorageProps?.Layout
        is EnumGroundStorageLayout.Stacking or EnumGroundStorageLayout.Messy12;

    /// <summary>Whether the storage shed is up and has a chest in it: from then on the square takes nothing new.</summary>
    public static bool ShedStores(IWorldAccessor world, TownData town) =>
        world.Api is Vintagestory.API.Server.ICoreServerAPI api && ShedWork.ChestSpots(api, town).Any(town.Storage.Contains);

    private static bool Wants(IWorldAccessor world, TownData town, string kind, string code) =>
        kind == StorageAreas.Laid ? !ShedStores(world, town) : StorageAreas.Accepts(kind, code);

    /// <summary>Takes away the square's patch once the shed stores and the last heap in it is used up.</summary>
    public static void Retire(IWorldAccessor world, TownData town)
    {
        if (!town.Markers.Any(m => m.Job == WorkAreas.Storage && m.Goods == StorageAreas.Laid) || !ShedStores(world, town)) return;
        if (Cells(world, town).Any(c => c.goods == StorageAreas.Laid && GroundStacks.Slot(world.BlockAccessor, Pos(c.cell)) != null)) return;
        town.Markers.RemoveAll(m => m.Job == WorkAreas.Storage && m.Goods == StorageAreas.Laid);
    }

    /// <summary>Every cell of the town's storage areas that can take or holds a stack, with what its area is for ("" when not picked).</summary>
    public static IEnumerable<(BlockCoord cell, string goods)> Cells(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas)
        {
            string goods = town.Markers.FirstOrDefault(m => m.Job == WorkAreas.Storage && m.Pos.Equals(area.CornerA))?.Goods ?? "";
            int ground = System.Math.Min(area.CornerA.Y, area.CornerB.Y);
            foreach (var (x, z) in StorageAreas.Cells(area))
                for (int y = ground + 1; y >= ground - 1; y--)
                {
                    var p = new BlockPos(x, y, z);
                    if (ba.GetChunkAtBlockPos(p) == null || !ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                    if (ba.GetBlockEntity(p) is not BlockEntityGroundStorage && !Open(ba, p)) continue;
                    yield return (new BlockCoord(x, y, z), goods);
                    break;
                }
        }
    }

    /// <summary>Empty, or only a plant that gives way.</summary>
    private static bool Open(IBlockAccessor ba, BlockPos p)
    {
        var b = ba.GetBlock(p);
        return (b.Id == 0 || (b.Replaceable >= 6000 && !b.IsLiquid())) && !ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid();
    }

    /// <summary>Notes which cells hold goods, so they are counted and taken from like chests.</summary>
    public static void Refresh(IWorldAccessor world, TownData town)
    {
        town.Stacks = Cells(world, town).Where(c => GroundStacks.Slot(world.BlockAccessor, Pos(c.cell)) != null).Select(c => c.cell).ToList();
    }

    /// <summary>Where these goods belong: the nearest unfilled stack of them, else the nearest free cell of an area for them.</summary>
    public static BlockCoord? FindRoom(IWorldAccessor world, TownData town, Vec3d from, ItemStack goods)
    {
        if (!Lies(goods)) return null;
        string code = goods.Collectible.Code.ToString();
        var ba = world.BlockAccessor;
        BlockCoord? best = null;
        (int empty, double dist) bestKey = default;
        foreach (var (cell, kind) in Cells(world, town))
        {
            if (!Wants(world, town, kind, code)) continue;
            var there = GroundStacks.Slot(ba, Pos(cell));
            if (there != null && (there.Itemstack!.Collectible.Code.ToString() != code || !GroundStacks.HasRoom(ba, Pos(cell)))) continue;
            var key = (empty: there == null ? 1 : 0, dist: cell.DistanceSq(from.X, from.Y, from.Z));
            if (best == null || key.CompareTo(bestKey) < 0) { best = cell; bestKey = key; }
        }
        return best;
    }

    /// <summary>Goods lying in a chest that a storage area has room for: which chest, and what. Null when the chests hold none.</summary>
    public static (BlockCoord chest, string code)? NextToTidy(IWorldAccessor world, TownData town, Vec3d from)
    {
        // Food in the chests above ground goes down to the cellar first (decision 427)
        var cellar = town.Storage.Where(c => CellarWork.Inside(town, c)).ToList();
        if (cellar.Any(c => TownStorage.Inventory(world, c)?.Any(s => s.Empty) == true))
            foreach (var chest in town.Storage.Where(c => !CellarWork.Inside(town, c)).OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)))
                if (TownStorage.Inventory(world, chest)?.FirstOrDefault(s => CellarWork.Keeps(world, s.Itemstack)) is { } food)
                    return (chest, food.Itemstack!.Collectible.Code.ToString());

        // Dug blocks in the chests go into a crate that has room for them (decision 594)
        if (SpoilWork.NextToCrate(world, town, from) is { } crating) return crating;

        var kinds = WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas.Count == 0 ? new List<string>()
            : town.Markers.Where(m => m.Job == WorkAreas.Storage && m.Goods != "").Select(m => m.Goods).Distinct().ToList();
        if (kinds.Count == 0) return null;
        var noRoom = new HashSet<string>();
        foreach (var chest in town.Storage.OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)))
        {
            if (TownStorage.Inventory(world, chest) is not { } inv) continue;
            foreach (var slot in inv)
            {
                if (slot.Empty) continue;
                string code = slot.Itemstack.Collectible.Code.ToString();
                if (noRoom.Contains(code) || !kinds.Any(k => Wants(world, town, k, code))) continue;
                if (FindRoom(world, town, from, slot.Itemstack) != null) return (chest, code);
                noRoom.Add(code);
            }
        }
        return null;
    }

    /// <summary>Lays what fits of the slot on the stack at this storage-area cell. Returns how many went on; 0 when it is no cell for them.</summary>
    public static int Put(IWorldAccessor world, TownData town, BlockCoord here, ItemSlot source)
    {
        if (source.Empty) return 0;
        string code = source.Itemstack.Collectible.Code.ToString();
        if (!Lies(source.Itemstack) || !Cells(world, town).Any(c => c.cell.Equals(here) && Wants(world, town, c.goods, code))) return 0;
        var ba = world.BlockAccessor;
        var p = Pos(here);
        if (ba.GetBlockEntity(p) is not BlockEntityGroundStorage && ba.GetBlock(p).Id != 0) ba.SetBlock(0, p);   // a plant
        int n = GroundStacks.Add(world, p, source.Itemstack.Clone(), out string why);
        if (n <= 0) { world.Logger.Notification("[VintageTowns] Could not stack {0} at {1}: {2}", code, here, why); return 0; }
        source.TakeOut(n);
        source.MarkDirty();
        if (!town.Stacks.Contains(here)) town.Stacks.Add(here);
        return n;
    }
}
