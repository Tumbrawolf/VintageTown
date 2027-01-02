using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Puts a market stall in the town square and does the trading there (decision 624): players buy what the town has to spare and
/// sell it what it lacks, for rusty gears.
/// </summary>
public static class MarketWork
{
    private const string Gear = "game:gear-rusty";
    private const double Reach = 8;

    public static void StartServer(ICoreServerAPI api) =>
        api.Network.GetChannel(TownWindow.Channel).SetMessageHandler<TradePacket>((player, p) => Trade(api, player, p));

    /// <summary>Stands the stall near a corner of the square, on the first clear ground there.</summary>
    public static void Place(IWorldAccessor world, TownData town) => town.Stall = InSquare(world, town, "vintagetowns:stall", town.Stall, "a market stall");

    /// <summary>
    /// Stands one of the town's own fittings near a corner of the square, unless it is standing already; one taken down goes up
    /// again. Returns where it stands.
    /// </summary>
    public static BlockCoord? InSquare(IWorldAccessor world, TownData town, string code, BlockCoord? current, string what)
    {
        if (town.Layout is not { Valid: true } data) return current;
        var ba = world.BlockAccessor;
        if (world.GetBlock(new AssetLocation(code)) is not { } block) return current;
        if (current is { } at)
        {
            var there = new BlockPos(at.X, at.Y, at.Z);
            if (ba.GetChunkAtBlockPos(there) == null || ba.GetBlock(there).BlockId == block.BlockId) return current;
        }
        var square = Core.Layout.TownLayout.FromData(data).Square;
        foreach (int inset in new[] { 1, 2, 3 })
            foreach (var (x, z) in new[] { (square.X + inset, square.Z + inset), (square.MaxX - inset, square.Z + inset),
                (square.X + inset, square.MaxZ - inset), (square.MaxX - inset, square.MaxZ - inset) })
            {
                if (PitWork.GroundAt(ba, x, z) is not { } y || System.Math.Abs(y - town.Center.Y) > 3) continue;
                var p = new BlockPos(x, y + 1, z);
                bool Clear(BlockPos q) => ba.GetBlock(q) is { } b && (b.Id == 0 || b.Replaceable >= 6000 && !b.IsLiquid());
                if (!Clear(p) || !Clear(p.UpCopy()) || !ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                if (world.GetEntitiesAround(p.ToVec3d().Add(0.5, 0.5, 0.5), 1f, 1.5f, e => e.Alive && e is EntityAgent).Length > 0) continue;
                ba.SetBlock(block.BlockId, p);
                world.Logger.Notification("[VintageTowns] {0} set up {1} at {2}, {3}, {4}", town.Name, what, p.X, p.Y, p.Z);
                return new BlockCoord(p.X, p.Y, p.Z);
            }
        return null;
    }

    private static VintageTownsModSystem Mod(ICoreServerAPI api) => api.ModLoader.GetModSystem<VintageTownsModSystem>();

    /// <summary>The market is closed to those the town distrusts.</summary>
    private static bool Shunned(TownData town, IServerPlayer player)
    {
        if (Core.Standing.Of(town, player.PlayerUID) >= Core.Standing.MarketClosedBelow) return false;
        player.SendMessage(GlobalConstants.GeneralChatGroup, $"No one in {town.Name} will trade with you.", EnumChatType.Notification);
        return true;
    }

    private static TownData? TownAt(ICoreServerAPI api, BlockPos pos)
    {
        var towns = api.ModLoader.GetModSystem<VintageTownsModSystem>().Towns.Towns;
        return towns.FirstOrDefault(t => t.Stall is { } s && s.X == pos.X && s.Y == pos.Y && s.Z == pos.Z)
            ?? towns.Where(t => System.Math.Abs(t.Center.X - pos.X) < 64 && System.Math.Abs(t.Center.Z - pos.Z) < 64)
                .OrderBy(t => System.Math.Abs(t.Center.X - pos.X) + System.Math.Abs(t.Center.Z - pos.Z)).FirstOrDefault();
    }

    /// <summary>The town's goods, counted by code path.</summary>
    internal static Dictionary<string, int> Held(IWorldAccessor world, TownData town) =>
        town.Holdings.SelectMany(at => TownStorage.Inventory(world, at)?.Where(s => !s.Empty) ?? Enumerable.Empty<ItemSlot>())
            .Where(s => s.Itemstack?.Collectible?.Code?.Domain == "game")
            .GroupBy(s => s.Itemstack!.Collectible.Code.Path).ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));

    internal static bool FoodShort(TownData town) => town.FoodDaysNow < 2 * TownData.RallyBelowFoodDays;

    internal static int Purse(TownData town) => town.Purse ?? Market.StartingPurse;

    public static void Open(ICoreServerAPI api, IServerPlayer player, BlockPos pos, string said)
    {
        if (TownAt(api, pos) is not { } town) return;
        var held = Held(api.World, town);
        var packet = new MarketPacket
        {
            Title = $"{town.Name}: market stall", X = pos.X, Y = pos.InternalY, Z = pos.Z, Purse = Purse(town), Said = said, Gears = Count(player, Gear),
        };
        bool shortOfFood = FoodShort(town);
        foreach (var path in held.Keys.OrderBy(k => k))
            if (Market.Price(held, path, shortOfFood) is { } price)
            {
                packet.Codes.Add(path);
                packet.Lots.Add(Market.Of(path)!.Lot);
                packet.Prices.Add(price);
            }
        packet.Wants = string.Join("\n", Market.Wants(held).Select(w => $"{w.gears} gear{(w.gears == 1 ? "" : "s")} for {w.good.Lot} {w.good.Name}"));
        api.Network.GetChannel(TownWindow.Channel).SendPacket(packet, player);
    }

    private static void Trade(ICoreServerAPI api, IServerPlayer player, TradePacket p)
    {
        var pos = new BlockPos(p.X, p.Y, p.Z);
        if (player.Entity.Pos.DistanceTo(pos.ToVec3d().Add(0.5, 0.5, 0.5)) > Reach) return;
        if (api.World.BlockAccessor.GetBlock(pos) is not Blocks.BlockStall || TownAt(api, pos) is not { } town) return;
        if (Shunned(town, player)) return;
        string said = p.Code == "" ? Sell(api, player, town) : Buy(api, player, town, p.Code);
        Open(api, player, pos, said);
    }

    /// <summary>The player buys a lot of one of the town's goods.</summary>
    private static string Buy(ICoreServerAPI api, IServerPlayer player, TownData town, string path)
    {
        var world = api.World;
        if (Market.Price(Held(world, town), path, FoodShort(town)) is not { } price) return "The town has none of that to spare now.";
        if (Count(player, Gear) < price) return "You have not enough rusty gears.";
        int left = Market.Of(path)!.Lot;
        foreach (var at in town.Holdings.ToList())
        {
            if (left <= 0) break;
            if (TownStorage.Inventory(world, at) is not { } inv) continue;
            foreach (var slot in inv)
            {
                if (left <= 0) break;
                if (slot.Itemstack?.Collectible?.Code is not { Domain: "game" } code || code.Path != path) continue;
                var bought = slot.TakeOut(System.Math.Min(left, slot.StackSize));
                slot.MarkDirty();
                left -= bought.StackSize;
                Hand(world, player, bought);
            }
        }
        Spend(player, price);
        town.Purse = Purse(town) + price;
        api.Logger.Notification("[VintageTowns] {0} sold {1} to {2} for {3} gears", town.Name, path, player.PlayerName, price);
        Mod(api).Standing?.Traded(town, player, path, Market.Of(path)!.Lot, false);
        return "Bought.";
    }

    /// <summary>The player sells the town a lot of what is in their hand.</summary>
    private static string Sell(ICoreServerAPI api, IServerPlayer player, TownData town)
    {
        var world = api.World;
        var slot = player.InventoryManager.ActiveHotbarSlot;
        if (slot?.Itemstack?.Collectible?.Code is not { Domain: "game" } code) return "Hold what you want to sell.";
        if (Market.Pays(Held(world, town), code.Path) is not { } pays) return "The town wants none of that now.";
        int lot = Market.Of(code.Path)!.Lot;
        if (slot.StackSize < lot) return $"The town buys {lot} at a time.";
        if (Purse(town) < pays) return "The town has not the gears to pay for it.";
        if (world.GetItem(new AssetLocation(Gear)) is not { } gear) return "";
        var goods = new DummySlot(slot.TakeOut(lot));
        slot.MarkDirty();
        var centre = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
        while (!goods.Empty && TownStorage.FindNearestWithRoomFor(world, town, centre, goods) is { } chest)
            if (TownStorage.DepositSlot(world, chest, goods) == 0) break;
        if (!goods.Empty)
        {
            if (goods.StackSize == lot) { Hand(world, player, goods.Itemstack!); return "The town has no room for that."; }
        }
        town.Purse = Purse(town) - pays;
        Hand(world, player, new ItemStack(gear, pays));
        api.Logger.Notification("[VintageTowns] {0} bought {1} {2} from {3} for {4} gears", town.Name, lot, code.Path, player.PlayerName, pays);
        Mod(api).Standing?.Traded(town, player, code.Path, lot, true);
        return "Sold.";
    }

    internal static IEnumerable<ItemSlot> Pockets(IServerPlayer player) =>
        new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName }
            .SelectMany(name => (IEnumerable<ItemSlot>?)player.InventoryManager.GetOwnInventory(name) ?? Enumerable.Empty<ItemSlot>());

    internal static int Count(IServerPlayer player, string code) =>
        Pockets(player).Where(s => s.Itemstack?.Collectible?.Code?.ToString() == code).Sum(s => s.StackSize);

    private static void Spend(IServerPlayer player, int gears)
    {
        foreach (var slot in Pockets(player).Where(s => s.Itemstack?.Collectible?.Code?.ToString() == Gear).ToList())
        {
            if (gears <= 0) break;
            gears -= slot.TakeOut(System.Math.Min(gears, slot.StackSize)).StackSize;
            slot.MarkDirty();
        }
    }

    internal static void Hand(IWorldAccessor world, IServerPlayer player, ItemStack stack)
    {
        if (!player.InventoryManager.TryGiveItemstack(stack, true)) world.SpawnItemEntity(stack, player.Entity.Pos.XYZ);
    }
}
