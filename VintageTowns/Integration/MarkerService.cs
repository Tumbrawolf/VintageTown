using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Blocks;

namespace VintageTowns.Integration;

/// <summary>Keeps towns' work-area markers in step with the marker blocks in the world.</summary>
public class MarkerService
{
    private readonly ICoreServerAPI api;
    private readonly TownRegistry towns;
    private readonly System.Action<TownData> onChanged;

    public MarkerService(ICoreServerAPI api, TownRegistry towns, System.Action<TownData> onChanged)
    {
        this.api = api;
        this.towns = towns;
        this.onChanged = onChanged;
    }

    public static string JobName(string job) => job switch
    {
        WorkAreas.Forestry => "Forestry",
        WorkAreas.Farm => "Farm",
        WorkAreas.Gathering => "Gathering",
        WorkAreas.Digging => "Digging",
        WorkAreas.Storage => "Storage",
        _ => job,
    };

    public void OnPlaced(BlockPos pos, string job, IServerPlayer? player)
    {
        var coord = new BlockCoord(pos.X, pos.Y, pos.Z);
        towns.RemoveMarker(coord);
        var town = towns.FindTownForMarker(pos.X, pos.Z);
        if (town == null)
        {
            Tell(player, $"No town within {WorkAreas.MarkerReach} blocks: this marker does nothing. Place it nearer a town.");
            return;
        }

        town.Markers.Add(new WorkMarker { Job = job, Pos = coord });
        onChanged(town);

        var (areas, _) = WorkAreas.Pair(town.Markers, job);
        var area = areas.FirstOrDefault(a => a.CornerA.Equals(coord) || a.CornerB.Equals(coord));
        string pick = job == WorkAreas.Storage ? " Stand in it and pick what it holds in the menu (Ctrl+Shift+T)." : "";
        Tell(player, area != null
            ? $"{JobName(job)} area for {town.Name}: {area.Width} x {area.Depth} blocks.{pick}"
            : $"{JobName(job)} corner for {town.Name}. Place another {JobName(job).ToLowerInvariant()} marker at the opposite corner (at most {WorkAreas.MaxSide} blocks away).");
    }

    /// <summary>Sets what the storage area the player stands in (else the nearest, within 8 blocks) holds; "info" only says.</summary>
    public string SetGoods(TownData town, BlockPos at, string goods)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas;
        double Off(WorkArea a) => System.Math.Max(0, System.Math.Max(a.MinX - at.X, at.X - a.MaxX)) + System.Math.Max(0, System.Math.Max(a.MinZ - at.Z, at.Z - a.MaxZ));
        var area = areas.OrderBy(Off).FirstOrDefault();
        if (area == null || Off(area) > 8) return $"Stand in one of {town.Name}'s storage areas (two storage markers at opposite corners).";
        var corners = town.Markers.Where(m => m.Job == WorkAreas.Storage && (m.Pos.Equals(area.CornerA) || m.Pos.Equals(area.CornerB))).ToList();
        if (goods != "info")
        {
            if (goods != "none" && StorageAreas.Kind(goods) == null)
                return "A storage area holds one of: " + string.Join(", ", StorageAreas.Kinds.Select(k => k.Key)) + " (or none).";
            foreach (var m in corners) m.Goods = goods == "none" ? "" : goods;
            onChanged(town);
        }
        string now = StorageAreas.Kind(corners.FirstOrDefault()?.Goods ?? "")?.Label ?? "nothing yet";
        return $"Storage area {area.Width} x {area.Depth} holds: {now}.";
    }

    public void OnRemoved(BlockPos pos)
    {
        var town = towns.RemoveMarker(new BlockCoord(pos.X, pos.Y, pos.Z));
        if (town != null) onChanged(town);
    }

    /// <summary>Drops markers whose block is no longer there (only checks loaded chunks).</summary>
    public void Validate(TownData town)
    {
        var ba = api.World.BlockAccessor;
        int removed = town.Markers.RemoveAll(m =>
        {
            var p = new BlockPos(m.Pos.X, m.Pos.Y, m.Pos.Z);
            if (ba.GetChunkAtBlockPos(p) == null) return false;
            return ba.GetBlock(p) is not BlockWorkMarker marker || marker.Job != m.Job;
        });
        if (removed > 0) onChanged(town);
    }

    private static void Tell(IServerPlayer? player, string message) =>
        player?.SendMessage(GlobalConstants.GeneralChatGroup, message, EnumChatType.Notification);
}
