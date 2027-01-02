using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;

namespace VintageTowns.Integration;

/// <summary>
/// Puts the notice board in the town square (decision 741), shows a player what the town wants and how it is getting on, and pays
/// for what is brought (decision 748).
/// </summary>
public static class NoticeWork
{
    private const string Gear = "game:gear-rusty";
    private const double Reach = 8;

    public static void StartServer(ICoreServerAPI api) =>
        api.Network.GetChannel(TownWindow.Channel).SetMessageHandler<BringPacket>((player, p) => Bring(api, player, p));

    public static void Place(IWorldAccessor world, TownData town) =>
        town.Board = MarketWork.InSquare(world, town, "vintagetowns:noticeboard", town.Board, "a notice board");

    private static VintageTownsModSystem Mod(ICoreServerAPI api) => api.ModLoader.GetModSystem<VintageTownsModSystem>();

    private static TownData? TownAt(ICoreServerAPI api, BlockPos pos) =>
        Mod(api).Towns.Towns.FirstOrDefault(t => t.Board is { } b && b.X == pos.X && b.Y == pos.Y && b.Z == pos.Z)
        ?? Mod(api).Towns.Towns.Where(t => System.Math.Abs(t.Center.X - pos.X) < 64 && System.Math.Abs(t.Center.Z - pos.Z) < 64)
            .OrderBy(t => System.Math.Abs(t.Center.X - pos.X) + System.Math.Abs(t.Center.Z - pos.Z)).FirstOrDefault();

    public static List<NoticeBoard.Request> Requests(ICoreServerAPI api, TownData town)
    {
        var view = Mod(api).Books?.View(town);
        // A tool someone is without is asked for by name
        var tools = view == null ? new List<string>() : Adviser.Needs(view)
            .Where(n => n.Code.StartsWith("tool:") && n.Urgency > 0.5).Select(n => n.Code.Substring("tool:".Length) + "-").ToList();
        return NoticeBoard.Requests(MarketWork.Held(api.World, town), MarketWork.FoodShort(town), town.Site != null && Mod(api).SiteWork?.HasWork(town) == true, tools);
    }

    public static void Open(ICoreServerAPI api, IServerPlayer player, BlockPos pos, string said)
    {
        if (TownAt(api, pos) is not { } town) return;
        var held = MarketWork.Held(api.World, town);
        var packet = new NoticePacket { Title = $"{town.Name}: notice board", X = pos.X, Y = pos.InternalY, Z = pos.Z, Said = said };
        int purse = MarketWork.Purse(town);
        packet.You = Standing.Word(Standing.Of(town, player.PlayerUID));
        foreach (var request in Requests(api, town))
        {
            packet.Kinds.Add(request.Kind);
            packet.Lines.Add($"{request.Amount} {request.Name}, for {(purse >= request.Gears ? $"{request.Gears} gears" : $"{request.Gears} gears' worth of goods")}");
        }

        var about = new List<string>();
        var view = Mod(api).Books?.View(town);
        about.Add($"{town.Npcs.Count} people live here.");
        if (town.Site != null && Mod(api).SiteWork?.HasWork(town) == true) about.Add($"Being built: the {town.Site.Building}.");
        if (view != null)
        {
            about.Add("");
            about.Add("What is on people's minds:");
            about.AddRange(Adviser.Needs(view).Take(6).Select(n => $"{n.Name}: {n.Reason}. {n.Project}."));
        }
        about.Add("");
        about.Add("How people here see you:");
        about.AddRange(town.Npcs.Where(n => !n.Child).Select(n => $"{n.Name}: {Standing.Word(Standing.Opinion(town, n, player.PlayerUID))}"));
        packet.About = string.Join("\n", about);

        var stores = Market.Goods.Select(g => (g, have: NoticeBoard.Held(held, g))).Where(s => s.have > 0)
            .Select(s => $"{s.g.Name}: {NoticeBoard.Words(s.have, s.g.Keep)}").ToList();
        if (view != null) stores.Insert(0, $"Food for {view.Stores.FoodDays(town.Npcs.Count, Mod(api).Config.SatietyPerDay):0} days.");
        packet.Stores = stores.Count == 0 ? "The stores are empty." : string.Join("\n", stores);
        packet.History = town.History.Count == 0 ? "Nothing has happened yet."
            : string.Join("\n", town.History.TakeLast(20).Reverse().Select(h => $"Day {h.TotalDays:0}: {h.Text}"));
        api.Network.GetChannel(TownWindow.Channel).SendPacket(packet, player);
    }

    private static void Bring(ICoreServerAPI api, IServerPlayer player, BringPacket p)
    {
        var pos = new BlockPos(p.X, p.Y, p.Z);
        if (player.Entity.Pos.DistanceTo(pos.ToVec3d().Add(0.5, 0.5, 0.5)) > Reach) return;
        if (api.World.BlockAccessor.GetBlock(pos) is not Blocks.BlockNoticeBoard || TownAt(api, pos) is not { } town) return;
        Open(api, player, pos, Fill(api, player, town, p.Kind));
    }

    /// <summary>The player hands over what a request asks for and is paid.</summary>
    private static string Fill(ICoreServerAPI api, IServerPlayer player, TownData town, string kind)
    {
        var world = api.World;
        if (Requests(api, town).FirstOrDefault(r => r.Kind == kind) is not { } request || Market.Of(kind) is not { } good)
            return "The town is no longer asking for that.";
        bool Fits(ItemSlot s) => s.Itemstack?.Collectible?.Code is { Domain: "game" } code && Market.Of(code.Path) == good;
        // One-of-a-kind things are taken only from the hand, so a better tool in the pack is never given away by mistake
        var active = player.InventoryManager.ActiveHotbarSlot;
        var from = good.Lot == 1 ? (active != null && Fits(active) ? new List<ItemSlot> { active } : new List<ItemSlot>())
            : MarketWork.Pockets(player).Where(Fits).ToList();
        if (from.Sum(s => s.StackSize) < request.Amount)
            return good.Lot == 1 ? $"Hold one of the {request.Name} you want to give." : $"You need {request.Amount} {request.Name} to give.";

        int left = request.Amount, stored = 0;
        var centre = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
        foreach (var slot in from)
        {
            if (left <= 0) break;
            var goods = new DummySlot(slot.TakeOut(System.Math.Min(left, slot.StackSize)));
            slot.MarkDirty();
            int taken = goods.StackSize;
            left -= taken;
            while (!goods.Empty && TownStorage.FindNearestWithRoomFor(world, town, centre, goods) is { } chest)
                if (TownStorage.DepositSlot(world, chest, goods) == 0) break;
            stored += taken - goods.StackSize;
            if (!goods.Empty) MarketWork.Hand(world, player, goods.Itemstack!);
        }
        if (stored == 0) return "The town has no room for that just now.";

        int pay = System.Math.Max(1, request.Gears * stored / request.Amount);
        string paid = Pay(api, player, town, good, pay);
        var before = MarketWork.Held(world, town);
        int had = NoticeBoard.Held(before, good) - stored;
        Mod(api).Standing?.Filled(town, player, good.Kind, stored, Standing.Need(System.Math.Max(0, had), good.Keep, good.Food, MarketWork.FoodShort(town)));
        TownRegistry.Record(town, world.Calendar.TotalDays, $"{player.PlayerName} brought {stored} {request.Name}.");
        api.Logger.Notification("[VintageTowns] {0}: {1} brought {2} {3} and was paid {4}", town.Name, player.PlayerName, stored, request.Name, paid);
        return $"Thank you. You were paid {paid}.";
    }

    /// <summary>Gears while the town has them; after that, goods it can spare of the same worth (decision 748).</summary>
    internal static string Pay(ICoreServerAPI api, IServerPlayer player, TownData town, Market.Good? brought, int gears)
    {
        var world = api.World;
        int purse = MarketWork.Purse(town), coin = System.Math.Min(purse, gears);
        var paid = new List<string>();
        if (coin > 0 && world.GetItem(new AssetLocation(Gear)) is { } gear)
        {
            MarketWork.Hand(world, player, new ItemStack(gear, coin));
            town.Purse = purse - coin;
            paid.Add($"{coin} gears");
        }
        int owed = gears - coin;
        while (owed > 0)
        {
            var held = MarketWork.Held(world, town);
            if (held.Keys.OrderBy(k => k).FirstOrDefault(k => Market.Of(k) != brought && Market.Price(held, k, MarketWork.FoodShort(town)) != null) is not { } path) break;
            int lot = Market.Of(path)!.Lot, left = lot;
            foreach (var at in town.Holdings.ToList())
            {
                if (left <= 0) break;
                if (TownStorage.Inventory(world, at) is not { } inv) continue;
                foreach (var slot in inv)
                {
                    if (left <= 0) break;
                    if (slot.Itemstack?.Collectible?.Code is not { Domain: "game" } code || code.Path != path) continue;
                    var given = slot.TakeOut(System.Math.Min(left, slot.StackSize));
                    slot.MarkDirty();
                    left -= given.StackSize;
                    MarketWork.Hand(world, player, given);
                }
            }
            if (left == lot) break;
            owed -= Market.Price(held, path, MarketWork.FoodShort(town))!.Value;
            paid.Add($"{lot - left} {Market.Of(path)!.Name}");
        }
        return paid.Count == 0 ? "with thanks alone, having nothing to spare" : string.Join(" and ", paid);
    }
}
