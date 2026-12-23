using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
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
    public bool Adopt(TownData town)
    {
        if (!IsLoaded(town)) return false;

        var c = town.Center;
        var min = new BlockPos(c.X - town.Radius, c.Y - VerticalRange, c.Z - town.Radius);
        var max = new BlockPos(c.X + town.Radius, c.Y + VerticalRange, c.Z + town.Radius);
        api.World.BlockAccessor.WalkBlocks(min, max, (block, x, y, z) =>
        {
            var pos = new BlockCoord(x, y, z);
            if (!town.Owned.Contains(pos) && !(town.Pile != null && town.Pile.Chest.Equals(pos)) && (IsStorage(block, pos) || (ids.IsBlockIn("bedHeads", block) && InEnclosedRoom(pos) == true)))
            {
                town.Owned.Add(pos);
            }
        });
        return Scan(town);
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

    /// <summary>Whether a bed is in a fully enclosed room, or null if part of the room isn't loaded.</summary>
    private bool? InEnclosedRoom(BlockCoord pos)
    {
        var room = api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(new BlockPos(pos.X, pos.Y, pos.Z));
        if (room == null) return false;
        if (room.AnyChunkUnloaded != 0) return null;
        return room.ExitCount == 0;
    }
}
