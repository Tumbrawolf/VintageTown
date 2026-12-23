using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Laying the town's main road (decision 398): the planned road's cells (see <see cref="RoadPlan"/>) that are not yet packed earth, in
/// order from the square outward. A cell is done when its top block is a road block (read from the world, so nothing is saved), and is
/// left alone if it is wet, built on, or has a tree on it. Read at most every 30 seconds per town.
/// </summary>
public class RoadWork
{
    private readonly ICoreServerAPI api;
    private readonly GameIds ids;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long atMs, List<BlockPos> cells, int blocked, int total)> cache = new();
    private const long RescanMs = 30_000, ReserveMs = 30_000;

    public RoadWork(ICoreServerAPI api, GameIds ids, Reservations reservations)
    {
        this.api = api;
        this.ids = ids;
        this.reservations = reservations;
    }

    public static string KeyOf(BlockPos p) => $"road:{p.X},{p.Y},{p.Z}";

    public void Invalidate(TownData town) => cache.Remove(town.Id);

    private static bool Paveable(Block b) =>
        b.Code?.Domain == "game" && (b.Code.Path.StartsWith("soil-") || b.Code.Path.StartsWith("forestfloor-") || b.Code.Path.StartsWith("sand-") || b.Code.Path.StartsWith("peat"));

    /// <summary>Whether the cell can be paved now: ground that takes a road, with nothing but plants over it and no water.</summary>
    public bool CanPave(BlockPos surface)
    {
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(surface) == null) return false;
        if (!Paveable(ba.GetBlock(surface))) return false;
        if (ba.GetBlock(surface, BlockLayersAccess.Fluid).Id != 0 || ba.GetBlock(surface.UpCopy(), BlockLayersAccess.Fluid).Id != 0) return false;
        var up = ba.GetBlock(surface.UpCopy());
        return up.Id == 0 || up.Replaceable >= 6000 || up.BlockMaterial == EnumBlockMaterial.Plant;
    }

    /// <summary>The road cells still to pave, nearest the square first, with how many are left alone and how many the road has.</summary>
    public (List<BlockPos> cells, int blocked, int total) Remaining(TownData town)
    {
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < RescanMs) return (c.cells, c.blocked, c.total);
        var cells = new List<BlockPos>();
        int blocked = 0, total = 0;
        if (town.Layout is { Valid: true } data)
        {
            var ba = api.World.BlockAccessor;
            foreach (var (x, z) in RoadPlan.Cells(TownLayout.FromData(data)))
            {
                var probe = new BlockPos(x, 1, z);
                if (ba.GetChunkAtBlockPos(probe) == null) continue;   // not loaded: not counted either way
                total++;
                var surface = new BlockPos(x, ba.GetTerrainMapheightAt(probe), z);
                var block = ba.GetBlock(surface);
                if (ids.IsBlockIn("roadBlocks", block)) continue;
                if (CanPave(surface)) cells.Add(surface); else blocked++;
            }
        }
        cache[town.Id] = (now, cells, blocked, total);
        return (cells, blocked, total);
    }

    public bool HasWork(TownData town) => Remaining(town).cells.Count > 0;

    /// <summary>The next cell to pave, reserved for <paramref name="owner"/>: the first one outward from the square that nobody else has.</summary>
    public BlockPos? Next(TownData town, string owner, Vec3d from)
    {
        // The cells come arm by arm, outward from the square. Of the first few free ones, take the nearest to the worker, so a section
        // is finished in one go and nobody crosses the town between cells.
        long now = api.World.ElapsedMilliseconds;
        var free = Remaining(town).cells.Where(c => !reservations.IsTakenByOther(KeyOf(c), owner, now)).Take(Frontier).ToList();
        var cell = free.OrderBy(c => from.SquareDistanceTo(c.X + 0.5, c.Y, c.Z + 0.5)).FirstOrDefault();
        if (cell != null) reservations.TryReserve(KeyOf(cell), owner, now, ReserveMs);
        return cell;
    }

    /// <summary>How many of the next free cells a worker chooses between: three rows of the strip.</summary>
    private const int Frontier = 9;

    public void Release(BlockPos cell, string owner) => reservations.Release(KeyOf(cell), owner);

    /// <summary>Lays one packed-earth block on the cell, clearing a plant over it. The stack gives up one block.</summary>
    public bool Pave(TownData town, BlockPos surface, ItemSlot earth)
    {
        var ba = api.World.BlockAccessor;
        if (!CanPave(surface) || earth.Empty || earth.Itemstack.Block == null) return false;
        var up = surface.UpCopy();
        if (ba.GetBlock(up).Id != 0) ba.SetBlock(0, up);
        ba.SetBlock(earth.Itemstack.Block.BlockId, surface);
        earth.TakeOut(1);
        earth.MarkDirty();
        if (cache.TryGetValue(town.Id, out var c)) c.cells.RemoveAll(p => p.Equals(surface));
        return true;
    }

    /// <summary>
    /// Keeps packed earth coming for the road (decision 398): if road is left to pave and the chests hold soil that can be packed, order
    /// enough crafts to cover what is missing, a few at a time. Does nothing while an earth order stands.
    /// </summary>
    public void EnsureEarthOrder(TownData town, Crafting.CraftOrders orders)
    {
        var (cells, _, _) = Remaining(town);
        if (cells.Count == 0 || orders.For(town).Any(o => o.RecipeId == "packeddirt")) return;
        var soilRule = Core.Crafting.Recipes.Find("packeddirt")!.Inputs[0];
        int packed = 0, soil = 0;
        foreach (var storage in town.Storage)
            if (TownStorage.Inventory(api.World, storage) is { } inv)
                foreach (var slot in inv)
                {
                    if (slot.Empty) continue;
                    string code = slot.Itemstack.Collectible.Code.ToString();
                    if (code == "game:packeddirt") packed += slot.StackSize;
                    else if (soilRule.Matches(code)) soil += slot.StackSize;
                }
        int need = cells.Count - packed;
        int crafts = System.Math.Min(System.Math.Min((need + 5) / 6, soil / 6), 10);
        if (need <= 0 || crafts <= 0) return;
        orders.Add(town, "packeddirt", crafts);
        api.Logger.Notification("[VintageTowns] Road: {0} cells to pave, {1} packed earth and {2} soil in store: ordered {3} batches of packed earth", cells.Count, packed, soil, crafts);
    }

    public static bool IsEarth(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path == "packeddirt";
}
