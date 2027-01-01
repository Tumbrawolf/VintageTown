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

/// <summary>A town's leader, the books that are written, the shelf they stand on and the copies a player is given.</summary>
public static class LibraryWork
{
    private static readonly (string Kind, string Tab)[] Shelves =
    {
        (Chronicle.History, "Histories"), ("tale", "Tales"), ("notes", "Notes"), ("travel", "Travels"), ("diary", "Diaries"),
    };

    public static void Run(ICoreServerAPI api, TownData town)
    {
        if (town.Npcs.Count == 0 || town.Fallen != 0) return;
        var calendar = api.World.Calendar;
        if (Chronicle.Turn(town, (int)calendar.TotalDays, calendar.DaysPerYear, api.World.Rand) is { } book)
            api.Logger.Notification("[VintageTowns] {0}: {1} wrote {2}", town.Name, book.Author, book.Title);
        if (town.Books.All(b => b.Kind == Chronicle.History)) Chronicle.Stock(town, api.World.Rand, 3);
        if (town.Sleep == null) Shelf(api, town);
    }

    /// <summary>The shelf stands in the longhouse until there is a library (decision 697).</summary>
    internal static void Shelf(ICoreServerAPI api, TownData town)
    {
        var building = town.Standing().FirstOrDefault(b => b.Building == Design.Library.Key && b.Level > 0)
            ?? town.Standing().FirstOrDefault(b => b.Building == Design.Longhouse.Key && b.Level > 0);
        if (building == null) return;
        var ba = api.World.BlockAccessor;
        var area = new Rect(building.Area.X, building.Area.Z, building.Area.Width, building.Area.Depth);
        if (town.Bookshelf is { } at)
        {
            var there = new BlockPos(at.X, at.Y, at.Z);
            if (ba.GetChunkAtBlockPos(there) == null) return;
            bool ours = ba.GetBlock(there) is Blocks.BlockTownShelf;
            if (ours && area.Contains(at.X, at.Z)) return;
            if (ours) ba.SetBlock(0, there);
            town.Bookshelf = null;
        }

        int y = building.Level + 1;
        bool Door(BlockPos p) => ba.GetBlock(p).Code?.Path.StartsWith("door-") == true;
        // The end walls first: beds stand along the long ones
        var spots = new List<(int x, int z, BlockFacing wall)>();
        for (int x = area.X + 1; x < area.MaxX; x++)
        {
            spots.Add((x, area.Z + 1, BlockFacing.NORTH));
            spots.Add((x, area.MaxZ - 1, BlockFacing.SOUTH));
        }
        var sides = new List<(int x, int z, BlockFacing wall)>();
        for (int z = area.Z + 1; z < area.MaxZ; z++)
        {
            sides.Add((area.X + 1, z, BlockFacing.WEST));
            sides.Add((area.MaxX - 1, z, BlockFacing.EAST));
        }
        if (area.Width > area.Depth) { sides.AddRange(spots); spots = sides; }
        else spots.AddRange(sides);

        foreach (var (x, z, wall) in spots)
        {
            var p = new BlockPos(x, y, z);
            if (ba.GetChunkAtBlockPos(p) == null) return;
            if (ba.GetBlock(p).Replaceable < 6000 || ba.GetBlock(p).IsLiquid()) continue;
            if (!ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] || !ba.GetBlock(p.AddCopy(wall)).SideSolid[wall.Opposite.Index]) continue;
            if (BlockFacing.HORIZONTALS.Any(f => Door(p.AddCopy(f)))) continue;
            if (api.World.GetEntitiesAround(p.ToVec3d().Add(0.5, 0.5, 0.5), 1f, 1.5f, e => e.Alive && e is EntityAgent).Length > 0) continue;
            if (api.World.GetBlock(new AssetLocation("vintagetowns", "townshelf-" + wall.Code)) is not { } shelf) return;
            ba.SetBlock(shelf.BlockId, p);
            town.Bookshelf = new BlockCoord(x, y, z);
            api.Logger.Notification("[VintageTowns] {0} set its bookshelf in the {1} at {2}", town.Name, Design.Of(building.Building).Name, town.Bookshelf);
            if (building.Building == Design.Library.Key) Furnish(api, area, y, spots);
            return;
        }
    }

    /// <summary>A library has more shelves than the one, and a table to read at (decision 708).</summary>
    private static void Furnish(ICoreServerAPI api, Rect area, int y, List<(int x, int z, BlockFacing wall)> spots)
    {
        var ba = api.World.BlockAccessor;
        bool Free(BlockPos p) => ba.GetBlock(p).Replaceable >= 6000 && !ba.GetBlock(p).IsLiquid() && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index];
        var middle = new BlockPos(area.X + area.Width / 2, y, area.Z + area.Depth / 2);
        if (Free(middle) && api.World.GetBlock(new AssetLocation("game:table-normal")) is { } table) ba.SetBlock(table.BlockId, middle);
        int shelves = 0;
        foreach (var (x, z, wall) in spots)
        {
            var p = new BlockPos(x, y, z);
            if (shelves == 2 || !Free(p) || !ba.GetBlock(p.AddCopy(wall)).SideSolid[wall.Opposite.Index]) continue;
            if (BlockFacing.HORIZONTALS.Any(f => ba.GetBlock(p.AddCopy(f)).Code?.Path.StartsWith("door-") == true)) continue;
            if (api.World.GetBlock(new AssetLocation("vintagetowns", "townshelf-" + wall.Code)) is not { } shelf) return;
            ba.SetBlock(shelf.BlockId, p);
            shelves++;
        }
    }

    /// <summary>What is on the shelf, a tab for each kind of book.</summary>
    public static void Read(ICoreServerAPI api, IServerPlayer player, BlockPos pos)
    {
        var towns = api.ModLoader.GetModSystem<VintageTownsModSystem>().Towns.Towns;
        // Any shelf in a library opens its town's books
        var town = towns.FirstOrDefault(t => t.Bookshelf is { } s && s.X == pos.X && s.Y == pos.Y && s.Z == pos.Z)
            ?? towns.FirstOrDefault(t => t.Standing().Any(b => b.Building == Design.Library.Key && b.Level + 1 == pos.Y
                && pos.X >= b.Area.X && pos.X < b.Area.X + b.Area.Width && pos.Z >= b.Area.Z && pos.Z < b.Area.Z + b.Area.Depth));
        if (town == null) return;
        var pages = new List<Page>();
        foreach (var (kind, tab) in Shelves)
        {
            var books = town.Books.Where(b => b.Kind == kind).OrderByDescending(b => b.Year).ToList();
            string text = string.Join("\n\n\n", books.Select(b => $"{b.Title}\n({b.Author})\n\n{b.Text}"));
            if (kind == Chronicle.History)
            {
                if (books.Count == 0) text = "No year has been written yet.";
                if (Leaders.Of(town) is { } leader) text = $"{Couples.FullName(leader)} leads the town: right-click them with an empty hand to take copies.\n\n\n{text}";
            }
            else if (books.Count == 0) continue;
            pages.Add(new Page(tab, text));
        }
        TownWindow.Show(api, player, $"{town.Name}: the shelf", pages);
    }

    public static void StartServer(ICoreServerAPI api) =>
        api.Network.GetChannel(TownWindow.Channel).SetMessageHandler<TakeBookPacket>((player, p) => Take(api, player, p));

    /// <summary>How near the leader a player must stay to be handed books.</summary>
    private const double Near = 8;

    /// <summary>The leader's offer (decision 702): everything on the shelf, histories first, newest first.</summary>
    public static void Offer(ICoreServerAPI api, IServerPlayer player, TownData town, string said = "")
    {
        var books = town.Books.OrderByDescending(b => b.Kind == Chronicle.History).ThenByDescending(b => b.Year).ToList();
        api.Network.GetChannel(TownWindow.Channel).SendPacket(new BooksPacket
        {
            Title = $"{town.Name}: books", TownId = town.Id, Said = said,
            Books = books.Select(b => b.Title).ToList(), Authors = books.Select(b => b.Author).ToList(),
            Had = books.Select(b => b.Copied.Contains(player.PlayerUID)).ToList(),
        }, player);
    }

    private static void Take(ICoreServerAPI api, IServerPlayer player, TakeBookPacket p)
    {
        var town = api.ModLoader.GetModSystem<VintageTownsModSystem>().Towns.Towns.FirstOrDefault(t => t.Id == p.TownId);
        if (town == null || town.Books.FirstOrDefault(b => b.Title == p.Book) is not { } book) return;
        // The leader has to be there to hand it over
        if (Leaders.Of(town) is not { } leader || !api.World.GetEntitiesAround(player.Entity.Pos.XYZ, (float)Near, (float)Near,
                e => e is Entities.EntityTownsperson t && t.TownId == town.Id && t.NpcId == leader.Id).Any())
        {
            Offer(api, player, town, "Come back to the town's leader for that.");
            return;
        }
        if (api.World.GetItem(new AssetLocation("game", "book-normal-brickred")) is not { } item) return;
        var copy = new ItemStack(item);
        copy.Attributes.SetString("title", book.Title);
        copy.Attributes.SetString("text", book.Text);
        copy.Attributes.SetString("signedby", book.Author);
        if (!player.InventoryManager.TryGiveItemstack(copy, true)) api.World.SpawnItemEntity(copy, player.Entity.Pos.XYZ);
        if (!book.Copied.Contains(player.PlayerUID)) book.Copied.Add(player.PlayerUID);
        Offer(api, player, town, $"Here is a copy of {book.Title}.");
    }
}
