using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Looks around a town for the things its people use: beds in enclosed rooms and storage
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

    /// <summary>Rescans the town. Returns false if its area isn't loaded.</summary>
    public bool Scan(TownData town)
    {
        if (!IsLoaded(town)) return false;

        var ba = api.World.BlockAccessor;
        var rooms = api.ModLoader.GetModSystem<RoomRegistry>();
        var c = town.Center;
        var min = new BlockPos(c.X - town.Radius, c.Y - VerticalRange, c.Z - town.Radius);
        var max = new BlockPos(c.X + town.Radius, c.Y + VerticalRange, c.Z + town.Radius);

        town.Beds.Clear();
        town.Storage.Clear();

        ba.WalkBlocks(min, max, (block, x, y, z) =>
        {
            if (ids.IsBlockIn("bedHeads", block))
            {
                var pos = new BlockPos(x, y, z);
                var room = rooms?.GetRoomForPosition(pos);
                // A bed only counts inside a fully enclosed room (no exits).
                if (room != null && room.ExitCount == 0 && room.AnyChunkUnloaded == 0)
                {
                    town.Beds.Add(new BlockCoord(x, y, z));
                }
            }
            else if (ids.IsBlockIn("storage", block)
                && ba.GetBlockEntity(new BlockPos(x, y, z)) is IBlockEntityContainer)
            {
                town.Storage.Add(new BlockCoord(x, y, z));
            }
        });

        town.LastScanTotalHours = api.World.Calendar.TotalHours;
        TownRegistry.AssignBeds(town);
        return true;
    }
}
