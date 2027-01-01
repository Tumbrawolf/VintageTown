using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Tool racks (decision 635). The town makes them from sticks and hangs them on end walls: two in the storage shed, two in the
/// longhouse and one in each work building. Spare tools are left on them and taken from there like from any chest.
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

    private static bool IsRoofed(BuildSiteData b) => b.Level != 0;

    /// <summary>The building a spot is in, or "".</summary>
    private static string At(TownData town, BlockCoord c) =>
        town.Standing().FirstOrDefault(b => IsRoofed(b) && new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth).Contains(c.X, c.Z))?.Building ?? "";

    /// <summary>Every place a rack is wanted and not there yet.</summary>
    private static IEnumerable<(BlockCoord at, string wall, string building)> Wanted(ICoreServerAPI api, TownData town)
    {
        foreach (var (at, wall) in ShedWork.RackSpots(api, town)) yield return (at, wall, Design.Shed.Key);
        foreach (var b in town.Standing().Where(b => IsRoofed(b) && (b.Building == Design.Longhouse.Key || Design.Of(b.Building).IsWork)).ToList())
        {
            // A work building has the one
            bool one = b.Building != Design.Longhouse.Key;
            var area = new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth);
            if (one && town.Racks.Any(r => area.Contains(r.X, r.Z))) continue;
            foreach (var (x, z, wall) in RackPlan.Ends(area, (Facing)b.Faces))
                yield return (new BlockCoord(x, b.Level + 1, z), wall, b.Building);
        }
    }

    public static void Run(ICoreServerAPI api, TownData town)
    {
        var ba = api.World.BlockAccessor;
        town.Racks.RemoveAll(c => ba.GetChunkAtBlockPos(new BlockPos(c.X, c.Y, c.Z)) != null && ba.GetBlockEntity(new BlockPos(c.X, c.Y, c.Z)) is not BlockEntityToolrack);
        Fill(api.World, town);
        foreach (var (at, wall, building) in Wanted(api, town).ToList())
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
            TownRegistry.Record(town, api.World.Calendar.TotalDays, $"A tool rack went up in the {Design.Of(building).Name}.");
            api.Logger.Notification("[VintageTowns] {0} hung a tool rack at {1} in the {2}", town.Name, at, Design.Of(building).Name);
            return;
        }
    }

    /// <summary>A free hook on a rack of this building, or null.</summary>
    private static ItemSlot? Hook(IWorldAccessor world, TownData town, string building) =>
        town.Racks.Where(r => At(town, r) == building).Select(r => TownStorage.Inventory(world, r)?.FirstOrDefault(s => s.Empty)).FirstOrDefault(s => s != null);

    private static bool MoveOne(IWorldAccessor world, TownData town, string building, BlockCoord chest, ItemSlot hook)
    {
        if (TownStorage.Inventory(world, chest) is not { } inv) return false;
        bool Built(string key) => town.Standing().Any(b => b.Building == key && IsRoofed(b));
        var tool = inv.FirstOrDefault(s => Rackable(s) && WorkStores.Hangs(building, s.Itemstack!.Collectible.Code.Path, Built));
        if (tool == null || tool.TryPutInto(world, hook, 1) == 0) return false;
        world.Logger.Notification("[VintageTowns] {0} hung a {1} on a rack in the {2}", town.Name, hook.Itemstack!.Collectible.Code.Path, Design.Of(building).Name);
        hook.MarkDirty();
        tool.MarkDirty();
        return true;
    }

    /// <summary>
    /// A tool at a time onto the racks, from the chests of the same building. The longhouse is a home with few chests of its own,
    /// so its racks are filled from the common stores.
    /// </summary>
    private static void Fill(IWorldAccessor world, TownData town)
    {
        foreach (var building in town.Racks.Select(r => At(town, r)).Where(b => b != "").Distinct().ToList())
        {
            if (Hook(world, town, building) is not { } hook) continue;
            foreach (var chest in town.Storage)
            {
                var house = At(town, chest);
                bool near = building == Design.Longhouse.Key ? HouseStores.HouseOf(town, chest) == "" : house == building;
                if (near && MoveOne(world, town, building, chest, hook)) break;
            }
        }
    }

    /// <summary>Someone at a chest leaves its tools on the racks of the same building.</summary>
    public static void Hang(IWorldAccessor world, TownData town, BlockCoord chest)
    {
        var building = At(town, chest);
        if (building == "") return;
        while (Hook(world, town, building) is { } hook && MoveOne(world, town, building, chest, hook)) { }
    }
}
