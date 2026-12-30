using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Keeping the town lit (decision 446): which torch spots are dark, standing a new torch there (in place of a burned-out one), and
/// having more made. Read from the world each time, so nothing is saved.
/// </summary>
public static class TorchWork
{
    /// <summary>What the town stands: its own torch, which never burns out and breaks into an ordinary one (decision 580).</summary>
    private const string Lit = "vintagetowns:towntorch-up";
    private static readonly Dictionary<string, (long atMs, List<BlockPos> dark)> cache = new();

    public static bool IsTorch(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("torch-basic-extinct");

    /// <summary>The places with no burning torch.</summary>
    public static List<BlockPos> Dark(IWorldAccessor world, TownData town)
    {
        long now = world.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < 30_000) return c.dark;
        var dark = new List<BlockPos>();
        if (town.Layout is { Valid: true } data)
        {
            var layout = TownLayout.FromData(data);
            var ba = world.BlockAccessor;
            var buildings = town.Built.Append(town.Site).Where(b => b is { Level: not 0 })
                .Select(b => (site: b!, area: new Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth))).ToList();
            var finished = buildings.Where(b => town.Built.Contains(b.site)).ToList();

            void Want(BlockPos p)
            {
                if (ba.GetChunkAtBlockPos(p) != null && !Burning(world, p) && CanStand(ba, p)) dark.Add(p);
            }
            void Outdoors((int x, int z) at)
            {
                if (buildings.Any(b => b.area.Contains(at.x, at.z))) return;
                var probe = new BlockPos(at.x, 1, at.z);
                if (ba.GetChunkAtBlockPos(probe) == null) return;
                var p = new BlockPos(at.x, ba.GetTerrainMapheightAt(probe), at.z);
                while (p.Y > 1 && IsAnyTorch(ba.GetBlock(p))) p.Y--;
                Want(p.UpCopy());
            }

            foreach (var spot in TorchPlan.Streets(layout)) Outdoors(spot);
            foreach (var (site, area) in finished)
            {
                foreach (var door in WallPlan.DoorsOf(area, (Facing)site.Faces)[..Design.Of(site.Building).Doors])
                    Outdoors(TorchPlan.ByDoor(area, door));
                // One inside, in whichever corner is free
                var corners = new[] { (area.X + 1, area.Z + 1), (area.MaxX - 1, area.MaxZ - 1), (area.MaxX - 1, area.Z + 1), (area.X + 1, area.MaxZ - 1) }
                    .Select(a => new BlockPos(a.Item1, site.Level + 1, a.Item2)).Where(p => ba.GetChunkAtBlockPos(p) != null).ToList();
                if (corners.Any(p => Burning(world, p))) continue;
                if (corners.FirstOrDefault(p => CanStand(ba, p)) is { } free) dark.Add(free);
            }
            // And one at the bottom of each pit store, or it is dark under its cover
            foreach (var pit in town.PitStores)
            {
                var at = new BlockPos((pit.MinX + pit.MaxX) / 2, pit.FloorY + 1, (pit.MinZ + pit.MaxZ) / 2);
                if (ba.GetChunkAtBlockPos(at) != null) Want(at);
            }
        }
        cache[town.Id] = (now, dark);
        return dark;
    }

    public static bool IsAnyTorch(Block b) => b.Code is { } c && (c.Domain == "game" && c.Path.StartsWith("torch-") || c.Domain == "vintagetowns" && c.Path.StartsWith("towntorch-"));

    private static bool Burning(IWorldAccessor world, BlockPos p)
    {
        var b = world.BlockAccessor.GetBlock(p);
        return b.Code is { } c && (c.Domain == "vintagetowns" && IsAnyTorch(b)
            || c.Domain == "game" && c.Path.StartsWith("torch") && (c.Path.Contains("-lit-") || c.Path.Contains("-filled-")));
    }

    private static bool CanStand(IBlockAccessor ba, BlockPos p)
    {
        var here = ba.GetBlock(p);
        return ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]
            && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0 && (IsAnyTorch(here) || RoadWork.Clearable(here));
    }

    /// <summary>Stands a burning torch there, using one from the bag.</summary>
    public static bool Place(IWorldAccessor world, TownData town, BlockPos p, IInventory bag)
    {
        var slot = bag.FirstOrDefault(s => IsTorch(s.Itemstack));
        var block = world.GetBlock(new AssetLocation(Lit));
        if (slot == null || block == null || Burning(world, p) || !CanStand(world.BlockAccessor, p)) return false;
        world.BlockAccessor.SetBlock(block.BlockId, p);
        slot.TakeOut(1);
        slot.MarkDirty();
        cache.Remove(town.Id);
        return true;
    }

    /// <summary>Has torches made when there are more dark spots than torches in store and the town holds the grass and sticks.</summary>
    public static void EnsureOrder(IWorldAccessor world, TownData town, Crafting.CraftOrders orders)
    {
        int dark = Dark(world, town).Count;
        if (dark == 0 || orders.For(town).Any(o => o.RecipeId == "torch")) return;
        int torches = 0, grass = 0, sticks = 0;
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(world, storage) is { } inv)
                foreach (var s in inv)
                {
                    if (s.Itemstack?.Collectible?.Code is not { Domain: "game" } code) continue;
                    if (IsTorch(s.Itemstack)) torches += s.StackSize;
                    else if (code.Path == "drygrass") grass += s.StackSize;
                    else if (code.Path == "stick") sticks += s.StackSize;
                }
        int crafts = System.Math.Min(System.Math.Min(dark - torches, 12), System.Math.Min(grass / 2, sticks));
        if (crafts > 0) orders.Add(town, "torch", crafts);
    }
}
