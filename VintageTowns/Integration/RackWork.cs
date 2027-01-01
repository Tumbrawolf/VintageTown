using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Tool racks in the storage shed (decision 635). The town makes them from sticks and hangs them on the end walls; whoever delivers
/// to the shed leaves the spare tools on them, and they are taken from there like from any chest.
/// </summary>
public static class RackWork
{
    private static readonly ConditionalWeakTable<BlockEntityToolrack, object> watched = new();

    /// <summary>The rack's slots. The game's rack is no ordinary container, so a change has to be told to it to be seen.</summary>
    public static IInventory Of(BlockEntityToolrack rack)
    {
        if (!watched.TryGetValue(rack, out _))
        {
            watched.Add(rack, new object());
            rack.inventory.SlotModified += _ => rack.MarkDirty(true);
        }
        return rack.inventory;
    }

    private static bool Rackable(ItemSlot s) => s.Itemstack is { } goods
        && (goods.Collectible.GetTool(s) != null || goods.Collectible.Attributes?["rackable"].AsBool() == true);

    private static bool IsRack(ItemSlot s) => s.Itemstack?.Block?.Code is { Domain: "game" } c && c.Path.StartsWith("toolrack-");

    public static void Run(ICoreServerAPI api, TownData town)
    {
        var ba = api.World.BlockAccessor;
        town.Racks.RemoveAll(c => ba.GetChunkAtBlockPos(new BlockPos(c.X, c.Y, c.Z)) != null && ba.GetBlockEntity(new BlockPos(c.X, c.Y, c.Z)) is not BlockEntityToolrack);
        foreach (var (at, wall) in ShedWork.RackSpots(api, town).ToList())
        {
            var pos = new BlockPos(at.X, at.Y, at.Z);
            if (town.Racks.Contains(at) || ba.GetChunkAtBlockPos(pos) == null) continue;
            if (ba.GetBlockEntity(pos) is BlockEntityToolrack) { town.Racks.Add(at); continue; }
            var face = BlockFacing.FromCode(wall);
            if (ba.GetBlock(pos).Replaceable < 6000 || !ba.GetBlock(pos.AddCopy(face)).SideSolid[face.Opposite.Index]) continue;
            var held = town.Storage.Select(c => TownStorage.Inventory(api.World, c)?.FirstOrDefault(IsRack)).FirstOrDefault(s => s != null);
            if (held == null)
            {
                if (api.ModLoader.GetModSystem<VintageTownsModSystem>().CraftOrders is { } orders && orders.For(town).All(o => o.RecipeId != "toolrack"))
                    orders.Add(town, "toolrack", 1);
                return;
            }
            if (api.World.GetBlock(new AssetLocation("game", "toolrack-" + wall)) is not { } block) return;
            ba.SetBlock(block.BlockId, pos);
            held.TakeOut(1);
            held.MarkDirty();
            town.Racks.Add(at);
            TownRegistry.Record(town, api.World.Calendar.TotalDays, "A tool rack went up in the storage shed.");
            api.Logger.Notification("[VintageTowns] {0} hung a tool rack at {1}", town.Name, at);
            return;
        }
    }

    /// <summary>Someone at a shed chest leaves its tools on the racks.</summary>
    public static void Hang(IWorldAccessor world, TownData town, BlockCoord chest)
    {
        if (town.Racks.Count == 0 || TownStorage.Inventory(world, chest) is not { } inv) return;
        foreach (var tool in inv.Where(Rackable).ToList())
        {
            var hook = town.Racks.Select(r => TownStorage.Inventory(world, r)?.FirstOrDefault(s => s.Empty)).FirstOrDefault(s => s != null);
            if (hook == null) return;
            if (tool.TryPutInto(world, hook, 1) == 0) continue;
            hook.MarkDirty();
            tool.MarkDirty();
        }
    }
}
