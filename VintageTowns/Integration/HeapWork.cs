using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Crafting;

namespace VintageTowns.Integration;

/// <summary>
/// The spoil heaps (decision 593): whole blocks set down in a yard, and taken up again when wanted. The blocks in the world are
/// the stock; the town only notes which cells hold one, so they are counted and found like a chest.
/// </summary>
public static class HeapWork
{
    /// <summary>Every cell of every yard, heaped or not, with whose it is: a delivery may be addressed to an empty one.</summary>
    private static readonly Dictionary<BlockCoord, TownData> noted = new();

    private static readonly HashSet<BlockCoord> crates = new();
    /// <summary>How many of a kind are heaped before a crate is made for it.</summary>
    private const int CrateFrom = 32;
    private const int Reach = 144;

    private static BlockPos Pos(BlockCoord c) => new(c.X, c.Y, c.Z);

    public static bool Is(BlockCoord c) => noted.ContainsKey(c);

    public static bool IsCrate(BlockCoord c) => crates.Contains(c);

    private static bool Crated(IBlockAccessor ba, BlockCoord c) => ba.GetBlock(Pos(c)).Code?.Path == "crate";

    /// <summary>What a crate holds, or null while it holds nothing.</summary>
    private static string? KindIn(IWorldAccessor world, BlockCoord c) =>
        TownStorage.Inventory(world, c)?.FirstOrDefault(s => !s.Empty)?.Itemstack!.Collectible.Code.Path;

    private static bool RoomFor(IWorldAccessor world, BlockCoord c, ItemStack stack) =>
        TownStorage.Inventory(world, c) is { } inv && (KindIn(world, c) is not { } held || held == stack.Collectible.Code.Path)
        && inv.Any(s => s.Empty || s.StackSize < s.Itemstack!.Collectible.MaxStackSize);

    /// <summary>A crate takes one kind of heaped block and nothing else.</summary>
    public static bool CrateTakes(IWorldAccessor world, BlockCoord c, ItemSlot source) =>
        source.Itemstack is { Class: EnumItemClass.Block } stack && Heaps.Heapable(stack.Collectible.Code.Path) && RoomFor(world, c, stack);

    /// <summary>The crate for these: one that holds the same already, else an empty one; nearest of each.</summary>
    public static BlockCoord? CrateFor(IWorldAccessor world, TownData town, Vec3d from, ItemStack stack) =>
        // One that lately took none is left out, or goods go from heap to crate and back without end
        town.Crates.Where(c => RoomFor(world, c, stack) && !TownStorage.LatelyRefused(world, c, stack))
            .OrderBy(c => KindIn(world, c) == null ? 1 : 0).ThenBy(c => c.DistanceSq(from.X, from.Y, from.Z)).Cast<BlockCoord?>().FirstOrDefault();

    /// <summary>Whether a kind is heaped up that no crate has room for.</summary>
    public static bool CrateDue(IWorldAccessor world, TownData town) =>
        town.Heaps.Where(c => Heaped(world.BlockAccessor, c)).Select(c => Goods(world, c))
            .GroupBy(s => s.Collectible.Code.Path).Any(g => g.Count() >= CrateFrom && CrateFor(world, town, Vec3d.Zero, g.First()) == null);

    /// <summary>An open place on the floor of a yard for a crate, with nothing on it.</summary>
    public static BlockCoord? CrateSpot(IWorldAccessor world, TownData town)
    {
        foreach (var yard in town.Yards)
            foreach (var cell in Heaps.Cells(yard).Where(c => c.Y == yard.Y + 1))
                if (Open(world.BlockAccessor, cell) && world.BlockAccessor.GetBlock(Pos(cell).UpCopy()).Id == 0) return cell;
        return null;
    }

    /// <summary>Sets a crate down from the bag. False when it could not go there.</summary>
    public static bool PlaceCrate(IWorldAccessor world, TownData town, ItemSlot slot, BlockCoord at)
    {
        var ba = world.BlockAccessor;
        if (slot.Itemstack?.Block?.Code?.Path != "crate" || !Open(ba, at)) return false;
        ba.SetBlock(slot.Itemstack.Block.BlockId, Pos(at), slot.Itemstack);
        if (ba.GetBlockEntity(Pos(at)) is not IBlockEntityContainer) return false;
        slot.TakeOut(1);
        slot.MarkDirty();
        if (!town.Crates.Contains(at)) town.Crates.Add(at);
        if (!town.Owned.Contains(at)) town.Owned.Add(at);
        crates.Add(at);
        noted.Remove(at);
        TownRegistry.Record(town, world.Calendar.TotalDays, "A crate was set down in the spoil yard.");
        return true;
    }

    /// <summary>A heaped block that a crate has room for: where to take it from, and what it is.</summary>
    public static (BlockCoord from, string code)? NextToCrate(IWorldAccessor world, TownData town, Vec3d from)
    {
        if (town.Crates.Count == 0) return null;
        foreach (var cell in town.Heaps.Where(c => Heaped(world.BlockAccessor, c)).OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)))
        {
            var goods = Goods(world, cell);
            if (CrateFor(world, town, from, goods) != null) return (cell, goods.Collectible.Code.ToString());
        }
        return null;
    }

    /// <summary>Orders a crate, and the planks for it, when a kind is piling up and the town has a saw.</summary>
    public static void EnsureCrateOrder(IWorldAccessor world, TownData town, Entities.EntityTownsperson tp, CraftOrders orders)
    {
        var woods = Core.Crafting.Recipes.Woods.Where(w => w != "aged").ToList();
        var held = TownCrafting.Held(world, town, tp);
        bool wanted = held.Keys.Any(k => k.StartsWith("game:saw-")) && !held.ContainsKey("game:crate") && CrateDue(world, town);
        string wood = woods.OrderByDescending(w => held.GetValueOrDefault("game:plank-" + w))
            .ThenByDescending(w => held.GetValueOrDefault("game:log-placed-" + w + "-ud")).First();
        foreach (var w in woods) if (!wanted || w != wood) orders.Remove(town, "crate-" + w);
        if (!wanted) return;
        if (orders.For(town).All(o => o.RecipeId != "crate-" + wood)) orders.Add(town, "crate-" + wood, 1);
        if (held.GetValueOrDefault("game:plank-" + wood) < 16 && orders.For(town).All(o => o.RecipeId != "planks-" + wood)) orders.Add(town, "planks-" + wood, 2);
    }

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
        town.Crates.RemoveAll(c => ba.GetChunkAtBlockPos(Pos(c)) != null && !Crated(ba, c));
        foreach (var crate in town.Crates) crates.Add(crate);
        foreach (var cell in town.Yards.SelectMany(Heaps.Cells))
        {
            if (town.Crates.Contains(cell)) { noted.Remove(cell); continue; }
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
        // Nothing is stacked on a crate: it has to open
        return (b.Id == 0 || b.Replaceable >= 6000) && !ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid() && ba.GetBlock(p.DownCopy()).Code?.Path != "crate"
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

    /// <summary>What state the yards' places are in, for the log: full and unusable read the same from outside.</summary>
    public static string State(IWorldAccessor world, TownData town)
    {
        int heaped = 0, open = 0, unloaded = 0, blocked = 0, crated = 0;
        var ba = world.BlockAccessor;
        foreach (var cell in town.Yards.SelectMany(Heaps.Cells))
        {
            if (ba.GetChunkAtBlockPos(Pos(cell)) == null) unloaded++;
            else if (town.Crates.Contains(cell)) crated++;
            else if (Heaped(ba, cell)) heaped++;
            else if (Open(ba, cell)) open++;
            else blocked++;
        }
        return $"{town.Yards.Count} yard(s): {heaped} heaped, {crated} crates, {open} open, {blocked} with nothing to rest on or in the way, {unloaded} not loaded";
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
    public static SpoilYard? FindSite(IBlockAccessor ba, TownData town, List<Rect> taken, out string why)
    {
        int built = 0, unloaded = 0, rough = 0, water = 0, unnatural = 0, slope = 0;
        var p = new BlockPos(0, 0, 0);
        int cx = town.Center.X, cz = town.Center.Z;
        // Nearest first, well out if it must: a grown town has planned all the ground close in
        var spots = from x in Enumerable.Range(-Reach / 4, Reach / 2 + 1)
                    from z in Enumerable.Range(-Reach / 4, Reach / 2 + 1)
                    orderby x * x + z * z
                    select (x: cx + x * 4, z: cz + z * 4);
        foreach (var (x, z) in spots)
        {
            int minX = x - Heaps.Width / 2, minZ = z - Heaps.YardDeep / 2;
            if (taken.Any(r => minX - 2 < r.X + r.Width && minX + Heaps.Width + 2 > r.X && minZ - 2 < r.Z + r.Depth && minZ + Heaps.YardDeep + 2 > r.Z)) { built++; continue; }
            if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) { unloaded++; continue; }
            int ground = ba.GetRainMapHeightAt(x, z), level = 0;
            bool fine = true;
            for (int ox = 0; ox < Heaps.Width && fine; ox++)
                for (int oz = 0; oz < Heaps.YardDeep && fine; oz++)
                {
                    if (ba.GetChunkAtBlockPos(p.Set(minX + ox, 1, minZ + oz)) == null) { unloaded++; fine = false; break; }
                    int top = ba.GetRainMapHeightAt(minX + ox, minZ + oz);
                    p.Set(minX + ox, top, minZ + oz);
                    if (System.Math.Abs(top - ground) > 1) { rough++; fine = false; }
                    else if (!MineWork.Ground(ba.GetBlock(p).Code?.Path ?? "")) { unnatural++; fine = false; }
                    else if (ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).Id != 0) { water++; fine = false; }
                    else if (top == ground) level++;
                }
            // Level enough that most of it can be used
            if (!fine) continue;
            if (level < Heaps.Width * Heaps.YardDeep * 7 / 10) { slope++; continue; }
            why = "";
            return new SpoilYard { MinX = minX, MinZ = minZ, Y = ground };
        }
        why = $"{built} places planned or built on, {rough} uneven, {slope} sloping, {unnatural} not bare ground, {water} wet, {unloaded} not loaded";
        return null;
    }
}
