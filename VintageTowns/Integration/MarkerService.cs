using System.Collections.Generic;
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
        string pick = job == WorkAreas.Storage ? " Pick what it holds in the storage window (menu, Ctrl+Shift+T)." : "";
        Tell(player, area != null
            ? $"{JobName(job)} area for {town.Name}: {area.Width} x {area.Depth} blocks.{pick}"
            : $"{JobName(job)} corner for {town.Name}. Place another {JobName(job).ToLowerInvariant()} marker at the opposite corner (at most {WorkAreas.MaxSide} blocks away).");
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
            if (m.Area > 0) return false;   // set with the surveyor's stick: there is no block to look for
            return ba.GetBlock(p) is not BlockWorkMarker marker || marker.Job != m.Job;
        });
        if (removed > 0) onChanged(town);
    }

    // ---- the surveyor's stick ---------------------------------------------------------------------------------------------------

    private readonly Dictionary<string, (string job, BlockCoord at)> firstCorners = new();

    /// <summary>The first corner this player has set for this kind of area, if the second is still to come.</summary>
    public BlockCoord? PendingCorner(string playerUid, string job) =>
        firstCorners.TryGetValue(playerUid, out var c) && c.job == job ? c.at : null;

    /// <summary>A click with the stick: the first corner, then the opposite one. Sneaking drops a first corner, else takes away the area here.</summary>
    public void Survey(IServerPlayer player, BlockPos pos, string job, bool sneak)
    {
        if (Items.ItemSurveyStick.IsPit(job)) { SurveyPit(player, pos, job, sneak); return; }
        string name = JobName(job).ToLowerInvariant();
        if (sneak)
        {
            if (firstCorners.Remove(player.PlayerUID)) { Tell(player, "First corner dropped."); return; }
            foreach (var t in towns.Towns)
                if (WorkAreas.Pair(t.Markers, job).areas.FirstOrDefault(a => !a.Posts && a.Contains(pos.X, pos.Z)) is { } here)
                {
                    RemoveArea(t, here);
                    Tell(player, $"Took away {t.Name}'s {name} area ({here.Width} x {here.Depth}).");
                    return;
                }
            Tell(player, $"No {name} area made with the stick here.");
            return;
        }

        var coord = new BlockCoord(pos.X, pos.Y, pos.Z);
        var town = towns.FindTownForMarker(pos.X, pos.Z);
        if (town == null) { Tell(player, $"No town within {WorkAreas.MarkerReach} blocks."); return; }
        if (PendingCorner(player.PlayerUID, job) is not { } first || towns.FindTownForMarker(first.X, first.Z) != town)
        {
            firstCorners[player.PlayerUID] = (job, coord);
            Tell(player, $"First corner of a {name} area for {town.Name}. Now click the opposite corner.");
            return;
        }

        int width = System.Math.Abs(coord.X - first.X) + 1, depth = System.Math.Abs(coord.Z - first.Z) + 1;
        if (width > WorkAreas.MaxSide || depth > WorkAreas.MaxSide)
        {
            Tell(player, $"That would be {width} x {depth}; a side can be {WorkAreas.MaxSide} at most. Click a nearer corner.");
            return;
        }
        int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
        town.Markers.Add(new WorkMarker { Job = job, Pos = first, Area = id });
        town.Markers.Add(new WorkMarker { Job = job, Pos = coord, Area = id });
        firstCorners.Remove(player.PlayerUID);
        onChanged(town);
        string pick = job == WorkAreas.Storage ? " Pick what it holds in the storage window (menu, Ctrl+Shift+T)." : "";
        Tell(player, $"{JobName(job)} area for {town.Name}: {width} x {depth} blocks.{pick}");
    }

    /// <summary>
    /// Marking an old dig pit as a field or a store (decision 491): two corners down in the hole. Sneaking in a pit mode makes
    /// the town forget the pit, which is the only way to take one out of use.
    /// </summary>
    private void SurveyPit(IServerPlayer player, BlockPos pos, string job, bool sneak)
    {
        bool field = job == Items.ItemSurveyStick.PitField;
        string name = field ? "pit field" : "pit store";
        if (sneak)
        {
            if (firstCorners.Remove(player.PlayerUID)) { Tell(player, "First corner dropped."); return; }
            foreach (var t in towns.Towns)
                if (t.PitFields.Concat(t.PitStores).FirstOrDefault(p => pos.X >= p.MinX && pos.X <= p.MaxX && pos.Z >= p.MinZ && pos.Z <= p.MaxZ) is { } old)
                {
                    Forget(t, old.MinX, old.MinZ, old.MaxX, old.MaxZ);
                    onChanged(t);
                    Tell(player, $"{t.Name} no longer uses the pit here.");
                    return;
                }
            Tell(player, "No pit on record here.");
            return;
        }

        var coord = new BlockCoord(pos.X, pos.Y, pos.Z);
        var town = towns.FindTownForMarker(pos.X, pos.Z);
        if (town == null) { Tell(player, $"No town within {WorkAreas.MarkerReach} blocks."); return; }
        if (PendingCorner(player.PlayerUID, job) is not { } first || towns.FindTownForMarker(first.X, first.Z) != town)
        {
            firstCorners[player.PlayerUID] = (job, coord);
            Tell(player, $"First corner of a {name} for {town.Name}. Now click the opposite corner, both down in the hole.");
            return;
        }

        int minX = System.Math.Min(first.X, coord.X), maxX = System.Math.Max(first.X, coord.X);
        int minZ = System.Math.Min(first.Z, coord.Z), maxZ = System.Math.Max(first.Z, coord.Z);
        int width = maxX - minX + 1, depth = maxZ - minZ + 1;
        if (width > WorkAreas.MaxSide || depth > WorkAreas.MaxSide)
        {
            Tell(player, $"That would be {width} x {depth}; a side can be {WorkAreas.MaxSide} at most. Click a nearer corner.");
            return;
        }
        var ba = api.World.BlockAccessor;
        var floors = new List<int>();
        for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                if (PitWork.GroundAt(ba, x, z) is { } y) floors.Add(y);
        firstCorners.Remove(player.PlayerUID);
        if (floors.Count == 0 || PitWork.Rim(ba, minX, minZ, maxX, maxZ) is not { } rim) { Tell(player, "That land isn't loaded."); return; }
        int floor = floors.GroupBy(y => y).OrderByDescending(g => g.Count()).First().Key;
        if (rim - floor < 2) { Tell(player, "That isn't a pit: its floor needs to be two or more below the ground round it."); return; }

        // Whatever the town had on this ground before gives way
        // Re-marking a lidded pit opens it: its dirt is still there to dig off
        bool lidded = town.PitFields.Concat(town.PitStores).Any(p => p.Lidded && p.MinX <= maxX && p.MaxX >= minX && p.MinZ <= maxZ && p.MaxZ >= minZ);
        foreach (var old in town.PitFields.Concat(town.PitStores).Concat(town.PitReeds).Where(p => p.MinX <= maxX && p.MaxX >= minX && p.MinZ <= maxZ && p.MaxZ >= minZ).ToList())
            Forget(town, old.MinX, old.MinZ, old.MaxX, old.MaxZ);
        (field ? town.PitFields : town.PitStores).Add(new PitStoreData { Lidded = lidded, MinX = minX, MinZ = minZ, MaxX = maxX, MaxZ = maxZ, RimY = rim, FloorY = floor });
        PitWork.Restore(api.World, town);
        onChanged(town);
        Tell(player, $"{(field ? "Pit field" : "Pit store")} for {town.Name}: {width} x {depth}, {rim - floor} deep.");
    }

    /// <summary>Drops a pit's record and the areas on it. Areas with marker posts are the player's to break.</summary>
    private void Forget(TownData town, int minX, int minZ, int maxX, int maxZ)
    {
        bool Same(PitStoreData p) => p.MinX == minX && p.MinZ == minZ && p.MaxX == maxX && p.MaxZ == maxZ;
        town.PitFields.RemoveAll(Same);
        town.PitStores.RemoveAll(Same);
        town.PitReeds.RemoveAll(Same);
        foreach (var job in new[] { WorkAreas.Farm, WorkAreas.Storage })
            foreach (var a in WorkAreas.Pair(town.Markers, job).areas.Where(a => a.MinX >= minX && a.MaxX <= maxX && a.MinZ >= minZ && a.MaxZ <= maxZ).ToList())
                RemoveArea(town, a);
    }

    /// <summary>Takes away an area made with the stick (areas with marker posts go by breaking a post).</summary>
    public void RemoveArea(TownData town, WorkArea area)
    {
        if (area.Posts) return;
        if (area.Planned) town.Refused.Add(area.CornerA);
        town.Markers.RemoveAll(m => m.Area > 0 && m.Job == area.Job && (m.Pos.Equals(area.CornerA) || m.Pos.Equals(area.CornerB)));
        onChanged(town);
    }

    private static void Tell(IServerPlayer? player, string message) =>
        player?.SendMessage(GlobalConstants.GeneralChatGroup, message, EnumChatType.Notification);
}
