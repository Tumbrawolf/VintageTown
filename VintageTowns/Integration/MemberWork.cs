using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Holds the town's vote on those who ask to join, and sells members their lots. The rules are in Core/Membership.</summary>
public static class MemberWork
{
    private const string Gear = "game:gear-rusty", Torch = "vintagetowns:towntorch-up";
    /// <summary>How rough a lot may be, and how level the ground under a hut must be for the town to level it.</summary>
    private const int Rough = 8, HutRough = 3, FarReach = 128;

    public static void Run(ICoreServerAPI api, TownData town)
    {
        double day = api.World.Calendar.TotalDays;
        foreach (var who in town.Members.Where(m => m.VoteDay > 0 && day >= m.VoteDay).ToList())
        {
            var (yes, said) = Membership.Vote(town, who, day);
            if (yes) TownRegistry.Record(town, day, $"{who.Name} was welcomed as one of us.", lasting: true);
            api.Logger.Notification("[VintageTowns] {0}: {1} asked to join. {2}", town.Name, who.Name, said);
            if (api.World.PlayerByUid(who.Player) is IServerPlayer { ConnectionState: EnumClientState.Playing } online)
                online.SendMessage(GlobalConstants.GeneralChatGroup, $"{town.Name} has talked it over. {(yes ? "You are one of them now." : "Not this time: ask anyone there why.")}",
                    EnumChatType.Notification);
        }
    }

    /// <summary>
    /// Test aid, since a test run has no player: says where lots would be offered, holds a vote on a made-up player, then gives
    /// them a paid-for lot and has the town stake its hut.
    /// </summary>
    public static void Rehearse(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        const string Who = "rehearsal-member";
        foreach (var size in new[] { LotSize.Small, LotSize.Medium, LotSize.Large })
            foreach (bool hut in new[] { true, false })
                api.Logger.Notification("[VintageTowns soak] lots {0} {1}: {2}", size, hut ? "with a hut" : "bare",
                    string.Join("; ", Offers(api, mod, town, size, hut).Select(r => Where(api, town, r))));
        double day = api.World.Calendar.TotalDays;
        town.Members.RemoveAll(m => m.Player == Who);
        foreach (var npc in town.Npcs) npc.Opinions[Who] = 60;
        Membership.Ask(town, Who, "Traveller", day);
        town.Members.Last().VoteDay = day;
        Run(api, town);
        if (Membership.Of(town, Who) is not { Joined: true } member) return;
        var offers = Offers(api, mod, town, LotSize.Small, true);
        if (offers.Count == 0 || town.Layout is not { Valid: true } data) return;
        var area = offers[0];
        var faces = Membership.Toward(area, TownLayout.FromData(data).Square);
        member.Lots.Add(new PlayerLot { Area = new RectData { X = area.X, Z = area.Z, Width = area.Width, Depth = area.Depth }, Size = (int)LotSize.Small, Faces = (int)faces, Hut = true });
        Mark(api, member, area, faces, true);
        // Whatever is going up is left as it is, so the run shows the member's hut being built
        if (town.Site != null) town.Built.Add(town.Site);
        town.Site = null;
        api.Logger.Notification("[VintageTowns soak] member's hut: {0}", mod.Stakes?.Set(town, Design.MemberHut));
    }

    /// <summary>
    /// Whether a lot can go on this ground: all of it loaded, dry, and not too steep. Each column is read once for a search:
    /// <paramref name="seen"/> holds its height, or nothing where it is unloaded or wet.
    /// </summary>
    private static bool Usable(ICoreServerAPI api, Rect r, bool hut, Rect square, Dictionary<(int, int), int?> seen)
    {
        var ba = api.World.BlockAccessor;
        int? Height(int x, int z)
        {
            if (seen.TryGetValue((x, z), out var known)) return known;
            var p = new BlockPos(x, 0, z);
            if (ba.GetChunkAtBlockPos(p) == null) return seen[(x, z)] = null;
            p.Y = ba.GetTerrainMapheightAt(p);
            bool wet = ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid() || ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).IsLiquid();
            return seen[(x, z)] = wet ? null : p.Y;
        }
        int low = int.MaxValue, high = int.MinValue, hutLow = int.MaxValue, hutHigh = int.MinValue;
        var under = hut ? Footprint.Place(Design.MemberHut, r, Membership.Toward(r, square)) : r;
        for (int x = r.X; x <= r.MaxX; x++)
            for (int z = r.Z; z <= r.MaxZ; z++)
            {
                if (Height(x, z) is not { } y) return false;
                low = Math.Min(low, y);
                high = Math.Max(high, y);
                if (high - low > Rough) return false;
                if (!hut || !under.Contains(x, z)) continue;
                hutLow = Math.Min(hutLow, y);
                hutHigh = Math.Max(hutHigh, y);
            }
        return !hut || hutHigh - hutLow <= HutRough;
    }

    /// <summary>Where the town would let this member have a lot: its unused gaps first, then any lot of its own still empty.</summary>
    public static List<Rect> Offers(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, LotSize size, bool hut)
    {
        if (town.Layout is not { Valid: true } data || mod.Areas == null) return new();
        var layout = TownLayout.FromData(data);
        var square = layout.Square;
        var taken = mod.Areas.Planned(town);
        int reach = Math.Clamp(layout.Lots.Select(l => Math.Max(Math.Abs(l.Area.MidX - square.MidX), Math.Abs(l.Area.MidZ - square.MidZ))).DefaultIfEmpty(40).Max() + 24, 48, 96);
        var seen = new Dictionary<(int, int), int?>();
        // Near the town first; a big lot may have to lie further out
        foreach (int out_ in new[] { reach, FarReach })
        {
            var found = Membership.Gaps(square, taken, size, r => Usable(api, r, hut, square, seen), out_);
            if (found.Count > 0) return found;
        }
        var spoken = town.Built.Append(town.Site).Where(b => b != null).Select(b => new Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth))
            .Concat(Membership.Lots(town)).ToList();
        return layout.Lots.Where(l => l.Size == size && !spoken.Any(s => s.Overlaps(l.Area, 1)) && Usable(api, l.Area, hut, square, seen))
            .OrderBy(l => Math.Abs(l.Area.MidX - square.MidX) + Math.Abs(l.Area.MidZ - square.MidZ)).Take(3).Select(l => l.Area).ToList();
    }

    /// <summary>A place told as a person would tell it.</summary>
    public static string Where(ICoreServerAPI api, TownData town, Rect r)
    {
        var square = town.Layout is { Valid: true } data ? TownLayout.FromData(data).Square : new Rect(town.Center.X, town.Center.Z, 1, 1);
        int east = r.MidX - square.MidX, south = r.MidZ - square.MidZ;
        var parts = new List<string>();
        if (Math.Abs(east) > 6) parts.Add($"{Math.Abs(east)} {(east > 0 ? "east" : "west")}");
        if (Math.Abs(south) > 6) parts.Add($"{Math.Abs(south)} {(south > 0 ? "south" : "north")}");
        var at = new BlockCoord(r.MidX, api.World.BlockAccessor.GetTerrainMapheightAt(new BlockPos(r.MidX, 0, r.MidZ)), r.MidZ);
        return $"{(parts.Count == 0 ? "beside the square" : string.Join(" and ", parts) + " of the square")}, at {at}";
    }

    /// <summary>
    /// Takes the price: gears from the pockets first, then whole lots of whatever market goods are in the hand. Null when it was
    /// paid, otherwise why not.
    /// </summary>
    private static string? Pay(ICoreServerAPI api, IServerPlayer player, TownData town, int price)
    {
        var world = api.World;
        var gears = MarketWork.Pockets(player).Where(s => s.Itemstack?.Collectible.Code.ToString() == Gear).ToList();
        int coin = Math.Min(price, gears.Sum(s => s.StackSize)), owed = price - coin;

        var active = player.InventoryManager.ActiveHotbarSlot;
        Market.Good? good = active?.Itemstack?.Collectible?.Code is { Domain: "game" } code && code.ToString() != Gear ? Market.Of(code.Path) : null;
        int items = 0;
        if (owed > 0)
        {
            if (good == null || good.Gears <= 0) return $"That is {price} gears, or goods worth that in your hand.";
            items = (owed + good.Gears - 1) / good.Gears * good.Lot;
            if (active!.StackSize < items) return $"That is {price} gears. With your gears you would need {items} of what you are holding.";
        }

        if (items > 0)
        {
            var goods = new DummySlot(active!.TakeOut(items));
            active.MarkDirty();
            var centre = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
            while (!goods.Empty && TownStorage.FindNearestWithRoomFor(world, town, centre, goods) is { } chest)
                if (TownStorage.DepositSlot(world, chest, goods) == 0) break;
            if (!goods.Empty)
            {
                MarketWork.Hand(world, player, goods.Itemstack!);
                if (goods.StackSize == items) return "There is nowhere to put that just now.";
            }
        }
        int left = coin;
        foreach (var slot in gears)
        {
            if (left <= 0) break;
            left -= slot.TakeOut(Math.Min(left, slot.StackSize)).StackSize;
            slot.MarkDirty();
        }
        town.Purse = MarketWork.Purse(town) + coin;
        return null;
    }

    /// <summary>Sells a member a lot. Returns what is said to them.</summary>
    public static string Buy(ICoreServerAPI api, VintageTownsModSystem mod, IServerPlayer player, TownData town, LotSize size, bool hut, int x, int z)
    {
        if (Membership.Of(town, player.PlayerUID) is not { Joined: true } member) return "Lots are for our own.";
        if (Membership.Holds(member, size)) return "You have one of that size already.";
        var offers = Offers(api, mod, town, size, hut);
        if (!offers.Any(o => o.X == x && o.Z == z)) return "That ground is no longer free. Ask again.";
        var area = offers.First(o => o.X == x && o.Z == z);
        if (Pay(api, player, town, Membership.Price(size, hut)) is { } why) return why;

        var square = TownLayout.FromData(town.Layout!).Square;
        var faces = Membership.Toward(area, square);
        member.Lots.Add(new PlayerLot
        {
            Area = new RectData { X = area.X, Z = area.Z, Width = area.Width, Depth = area.Depth },
            Size = (int)size, Faces = (int)faces, Hut = hut,
        });
        Mark(api, member, area, faces, hut);
        string where = Where(api, town, area);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"{member.Name} took a lot {where}.");
        api.Logger.Notification("[VintageTowns] {0}: {1} bought a {2} lot at {3}", town.Name, member.Name, size, area);
        return $"It is yours: {where}. It is marked with a sign and torches." + (hut ? " We will put up your hut when we can." : "");
    }

    /// <summary>
    /// A torch at each corner and a sign on the edge, the front one if it may, where the ground takes them. On a lot that is to
    /// have a hut, nothing is put where the hut or its stakes will go.
    /// </summary>
    private static void Mark(ICoreServerAPI api, Member member, Rect area, Facing faces, bool hut)
    {
        var ba = api.World.BlockAccessor;
        var house = Footprint.Place(Design.MemberHut, area, faces);
        BlockPos? On(int x, int z)
        {
            if (hut && x >= house.X - 1 && x <= house.MaxX + 1 && z >= house.Z - 1 && z <= house.MaxZ + 1) return null;
            var p = new BlockPos(x, 0, z);
            if (ba.GetChunkAtBlockPos(p) == null) return null;
            p.Y = ba.GetTerrainMapheightAt(p) + 1;
            return ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] && RoadWork.Clearable(ba.GetBlock(p)) ? p : null;
        }
        if (api.World.GetBlock(new AssetLocation(Torch)) is { } torch)
            foreach (var (x, z) in Footprint.Corners(area))
                if (On(x, z) is { } corner) ba.SetBlock(torch.BlockId, corner);
        if (api.World.GetBlock(new AssetLocation("game:sign-ground-north")) is not { } sign) return;
        var (outX, outZ) = faces switch { Facing.North => (0, -1), Facing.South => (0, 1), Facing.East => (1, 0), _ => (-1, 0) };
        var edges = new (int x, int z)[] { (area.MidX, area.Z), (area.MidX, area.MaxZ), (area.X, area.MidZ), (area.MaxX, area.MidZ) };
        // The side that looks on the square first, then the others
        foreach (var (x, z) in edges.OrderByDescending(e => (e.x - area.MidX) * outX + (e.z - area.MidZ) * outZ))
            if (On(x, z) is { } at)
            {
                SignWork.Place(api, sign, at, $"{member.Name}'s lot", outX, outZ);
                return;
            }
    }
}
