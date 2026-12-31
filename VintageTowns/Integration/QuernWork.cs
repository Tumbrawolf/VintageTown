using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;

namespace VintageTowns.Integration;

/// <summary>A town that has lost its quern makes another, once it has a chisel, and sets it down (decision 611).</summary>
public static class QuernWork
{
    private static readonly string[] Rocks = { "granite", "andesite", "basalt", "peridotite" };

    private static bool IsQuern(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("quern-");

    private static bool Missing(IWorldAccessor world, TownData town)
    {
        if (town.Quern is { } at && new BlockPos(at.X, at.Y, at.Z) is var pos && world.BlockAccessor.GetChunkAtBlockPos(pos) != null
            && world.BlockAccessor.GetBlock(pos).Code?.Path.StartsWith("quern-") != true)
            town.Quern = null;
        return town.Quern == null && !town.QuernOwed;
    }

    public static void EnsureOrder(IWorldAccessor world, TownData town, CraftOrders orders)
    {
        if (!Missing(world, town) || HunterWork.Stored(world, town, IsQuern) > 0 || orders.For(town).Any(o => o.RecipeId.StartsWith("quern-"))) return;
        if (!SmithWork.Has(world, town, p => p.StartsWith("chisel-"))) return;
        var rock = Rocks.OrderByDescending(r => HunterWork.Stored(world, town, s => s?.Collectible?.Code?.Path == "stone-" + r)).First();
        if (HunterWork.Stored(world, town, s => s?.Collectible?.Code?.Path == "stone-" + rock) >= 16) orders.Add(town, "quern-" + rock, 1);
    }

    /// <summary>Sets down a quern lying in storage, for a town with none.</summary>
    public static void Place(IWorldAccessor world, TownData town)
    {
        if (!Missing(world, town)) return;
        var from = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
        if (TownStorage.FindNearest(world, town, from, IsQuern) is not { } found
            || TownStorage.Inventory(world, found.storage)?.FirstOrDefault(s => IsQuern(s.Itemstack)) is not { } slot
            || slot.Itemstack!.Block is not { } block || (KitchenHouse.Spot(world, town) ?? ChestMaker.Spot(world, town)) is not { } spot) return;
        // Never under somebody's feet: tried again shortly
        if (world.GetEntitiesAround(new Vec3d(spot.X + 0.5, spot.Y + 0.5, spot.Z + 0.5), 1f, 1.5f, e => e is EntityAgent { Alive: true }).Length > 0) return;
        world.BlockAccessor.SetBlock(block.BlockId, new BlockPos(spot.X, spot.Y, spot.Z));
        slot.TakeOut(1);
        slot.MarkDirty();
        town.Quern = spot;
        world.Logger.Notification("[VintageTowns] {0}: a new quern is set down at {1}", town.Name, spot);
    }
}
