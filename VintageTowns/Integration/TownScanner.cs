using VintageTowns.Core.Layout;
using VintageTowns.Core.Building;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Keeps track of the things a town's people use: its own beds in enclosed rooms and its own storage
/// containers. Only scans while the town's area is loaded.
/// </summary>
public class TownScanner
{
    /// <summary>How far above and below the center to look.</summary>
    public const int VerticalRange = 8;

    private readonly ICoreServerAPI api;
    private readonly GameIds ids;

    public TownScanner(ICoreServerAPI api, GameIds ids)
    {
        this.api = api;
        this.ids = ids;
    }

    public bool IsLoaded(TownData town) =>
        api.World.BlockAccessor.GetChunkAtBlockPos(town.Center.X, town.Center.Y, town.Center.Z) != null;

    /// <summary>
    /// Makes every bed in an enclosed room and every storage container around the town its own, then
    /// rescans. For new towns and testing; see also <see cref="Give"/>. Returns false if the area isn't loaded.
    /// </summary>
    public bool Adopt(TownData town, bool chests = true)
    {
        if (!IsLoaded(town)) return false;

        var c = town.Center;
        var min = new BlockPos(c.X - town.Radius, c.Y - VerticalRange, c.Z - town.Radius);
        var max = new BlockPos(c.X + town.Radius, c.Y + VerticalRange, c.Z + town.Radius);
        api.World.BlockAccessor.WalkBlocks(min, max, (block, x, y, z) =>
        {
            var pos = new BlockCoord(x, y, z);
            if (!town.Owned.Contains(pos) && !Personal(town, pos) && !(town.Pile != null && town.Pile.Chest.Equals(pos)) && ((chests && IsStorage(block, pos)) || (ids.IsBlockIn("bedHeads", block) && InEnclosedRoom(pos) == true)))
            {
                town.Owned.Add(pos);
                if (IsStorage(block, pos)) api.Logger.Notification("[VintageTowns] {0} takes over the {1} at {2}", town.Name, block.Code.Path, pos);
            }
        });
        return Scan(town);
    }

    /// <summary>A chest by someone's bed is theirs, not the town's.</summary>
    private static bool Personal(TownData town, BlockCoord at) => town.Npcs.Any(n => n.HasOwnChest && n.OwnChest.Equals(at));

    private const int MostRoom = 400;

    /// <summary>The cells of the closed room round <paramref name="start"/>; null when it is open to the air or too big for a house.</summary>
    private List<BlockPos>? RoomCells(BlockPos start)
    {
        if (RoomCheck.Check(new BlockCoord(start.X, start.Y, start.Z), Wall).enclosed != true) return null;
        var cells = new List<BlockPos> { start.Copy() };
        var seen = new HashSet<(int, int, int)> { (start.X, start.Y, start.Z) };
        for (int i = 0; i < cells.Count; i++)
            foreach (var face in BlockFacing.ALLFACES)
            {
                var next = cells[i].AddCopy(face);
                if (seen.Contains((next.X, next.Y, next.Z))
                    || Wall(new BlockCoord(cells[i].X, cells[i].Y, cells[i].Z), new BlockCoord(next.X, next.Y, next.Z)) != false) continue;
                seen.Add((next.X, next.Y, next.Z));
                cells.Add(next);
                if (cells.Count > MostRoom) return null;
            }
        return cells;
    }

    /// <summary>Gives the town every bed and container in a player's house (a deed, decision 78).</summary>
    public (string message, bool given) GiveHouse(TownData town, BlockPos clicked, BlockPos beside)
    {
        var cells = RoomCells(beside) ?? RoomCells(clicked.UpCopy()) ?? RoomCells(clicked);
        if (cells == null) return ("The deed needs a closed house: walls, roof and a door, no bigger than a large room.", false);
        int beds = 0, chests = 0;
        foreach (var p in cells)
        {
            var block = api.World.BlockAccessor.GetBlock(p);
            var pos = new BlockCoord(p.X, p.Y, p.Z);
            if (town.Owned.Contains(pos) || Personal(town, pos)) continue;
            if (ids.IsBlockIn("bedHeads", block)) beds++;
            else if (IsStorage(block, pos)) chests++;
            else continue;
            town.Owned.Add(pos);
        }
        if (beds + chests == 0) return ("There is no bed or container in that house for the town to take.", false);
        Scan(town);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"A house was given to the town: {beds} bed(s), {chests} container(s).", lasting: true);
        return ($"{town.Name} took the house: {beds} bed(s) and {chests} container(s).", true);
    }

    /// <summary>Gives the town one bed or storage container. Returns what it was, or null if it's neither.</summary>
    public string? Give(TownData town, BlockPos at)
    {
        var ba = api.World.BlockAccessor;
        var block = ba.GetBlock(at);
        var pos = new BlockCoord(at.X, at.Y, at.Z);
        string? what = IsStorage(block, pos) ? "storage" : null;
        if (what == null && ids.IsBlockIn("beds", block))
        {
            // A bed is two blocks; the town keeps the head
            var head = ids.IsBlockIn("bedHeads", block) ? at
                : BlockFacing.HORIZONTALS.Select(f => at.AddCopy(f)).FirstOrDefault(p => ids.IsBlockIn("bedHeads", ba.GetBlock(p)));
            if (head == null) return null;
            pos = new BlockCoord(head.X, head.Y, head.Z);
            what = "bed";
        }
        if (what == null) return null;
        if (!town.Owned.Contains(pos)) town.Owned.Add(pos);
        Scan(town);
        return what;
    }

    /// <summary>
    /// Checks which of the town's own beds and storage can be used now. Anything in an unloaded chunk
    /// keeps its last known state. Returns false if the town's center isn't loaded.
    /// </summary>
    public bool Scan(TownData town)
    {
        if (!IsLoaded(town)) return false;

        var ba = api.World.BlockAccessor;
        // Beds standing in the town's own building are the town's
        foreach (var site in town.Built.Append(town.Site).Where(s => s is { Level: not 0 }).Select(s => s!))
            foreach (var bed in RoofPlan.BedsIn(new Rect(site.Area.X, site.Area.Z, site.Area.Width, site.Area.Depth), (Facing)site.Faces, Design.Of(site.Building)))
            {
                var p = new BlockPos(bed.X, site.Level + 1, bed.Z);
                var coord = new BlockCoord(p.X, p.Y, p.Z);
                if (ba.GetChunkAtBlockPos(p) != null && ids.IsBlockIn("bedHeads", ba.GetBlock(p)) && !town.Owned.Contains(coord)) town.Owned.Add(coord);
            }
        // What stands on a member's lot is theirs: the town neither sleeps in their beds nor uses their chests
        town.Owned.RemoveAll(p => Membership.InLot(town, p.X, p.Z));
        foreach (var pos in town.Owned.ToList())
        {
            if (ba.GetChunkAtBlockPos(pos.X, pos.Y, pos.Z) == null) continue;
            var block = ba.GetBlock(new BlockPos(pos.X, pos.Y, pos.Z));
            bool storage = IsStorage(block, pos), bed = ids.IsBlockIn("bedHeads", block);

            Set(town.Storage, pos, storage);
            if (!bed) town.Beds.Remove(pos);
            else if (InEnclosedRoom(pos) is { } enclosed) Set(town.Beds, pos, enclosed);
            if (!storage && !bed) town.Owned.Remove(pos);       // broken or taken away
        }
        // Left over from before towns owned things
        town.Beds.RemoveAll(p => !town.Owned.Contains(p));
        town.Storage.RemoveAll(p => !town.Owned.Contains(p) || (town.Pile != null && town.Pile.Chest.Equals(p)));   // the pile chest is not ordinary storage

        town.LastScanTotalHours = api.World.Calendar.TotalHours;
        TownRegistry.AssignBeds(town);
        return true;
    }

    private static void Set(List<BlockCoord> list, BlockCoord pos, bool present)
    {
        if (!present) list.Remove(pos);
        else if (!list.Contains(pos)) list.Add(pos);
    }

    private bool IsStorage(Block block, BlockCoord pos) =>
        ids.IsBlockIn("storage", block) && api.World.BlockAccessor.GetBlockEntity(new BlockPos(pos.X, pos.Y, pos.Z)) is IBlockEntityContainer;

    /// <summary>Whether a bed is in an enclosed room by our own check (decision 91), or null if part of it isn't loaded.</summary>
    /// <summary>Whether a place is in a closed room, a player's own house included; null when not all of it is loaded.</summary>
    public bool? Indoors(BlockCoord pos) => RoomCheck.Check(pos, Wall).enclosed;

    private bool? InEnclosedRoom(BlockCoord pos)
    {
        var (enclosed, leak) = RoomCheck.Check(pos, Wall);
        if (enclosed != false) toldOpen.Remove((pos.X, pos.Y, pos.Z));
        else if (toldOpen.Add((pos.X, pos.Y, pos.Z)))
            api.Logger.Notification("[VintageTowns] The bed at {0} is not indoors: the open air reaches {1}", pos, leak);
        return enclosed;
    }

    private readonly HashSet<(int, int, int)> toldOpen = new();

    private bool? Wall(BlockCoord from, BlockCoord to)
    {
        var a = new BlockPos(from.X, from.Y, from.Z);
        var b = new BlockPos(to.X, to.Y, to.Z);
        if (api.World.BlockAccessor.GetChunkAtBlockPos(b) == null) return null;
        var face = BlockFacing.ALLFACES.First(f => f.Normali.X == to.X - from.X && f.Normali.Y == to.Y - from.Y && f.Normali.Z == to.Z - from.Z);
        return Seals(b, face.Opposite) || Seals(a, face);
    }

    /// <summary>What the game says seals, and besides that any door (open or shut) and any roofing.</summary>
    private bool Seals(BlockPos p, BlockFacing face)
    {
        var block = api.World.BlockAccessor.GetBlock(p);
        if (block.Id == 0) return false;
        string path = block.Code?.Path ?? "";
        if (path.StartsWith("slantedroofing") || IsDoor(block)) return true;
        if (path.StartsWith("multiblock"))   // the upper part of a door
            foreach (var near in new[] { p.DownCopy(), p.DownCopy(2), p.UpCopy() })
                if (IsDoor(api.World.BlockAccessor.GetBlock(near))) return true;
        return block.GetRetention(p, face, EnumRetentionType.Heat) != 0;
    }

    private static bool IsDoor(Block b) => b.Code?.Path is { } path && (path.StartsWith("door-") || path.StartsWith("door") && b.Class.Contains("Door"));
}
