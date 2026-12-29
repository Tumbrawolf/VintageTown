using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Holds all towns in the world. Pure logic: knows nothing about the game API.
/// </summary>
public class TownRegistry
{
    public WorldTownsData Data { get; private set; } = new();

    public IReadOnlyList<TownData> Towns => Data.Towns;

    public void Load(WorldTownsData data) => Data = data;

    public TownData CreateTown(string name, BlockCoord center, double totalDays)
    {
        var town = new TownData
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Center = center,
            FoundedTotalDays = totalDays,
        };
        Data.Towns.Add(town);
        Record(town, totalDays, "Founded", lasting: true);
        return town;
    }

    public TownData? FindByName(string name) =>
        Data.Towns.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public bool Remove(TownData town) => Data.Towns.Remove(town);

    public TownData? FindById(string id) => Data.Towns.FirstOrDefault(t => t.Id == id);

    public (TownData town, NpcData npc)? FindNpc(string townId, string npcId)
    {
        var town = FindById(townId);
        var npc = town?.Npcs.FirstOrDefault(n => n.Id == npcId);
        return town != null && npc != null ? (town, npc) : null;
    }

    /// <summary>The town a marker at (x, z) belongs to: the nearest one within <see cref="WorkAreas.MarkerReach"/>.</summary>
    public TownData? FindTownForMarker(int x, int z)
    {
        long reach2 = (long)WorkAreas.MarkerReach * WorkAreas.MarkerReach;
        return Data.Towns
            .Select(t => (town: t, d: (long)(t.Center.X - x) * (t.Center.X - x) + (long)(t.Center.Z - z) * (t.Center.Z - z)))
            .Where(t => t.d <= reach2)
            .OrderBy(t => t.d)
            .Select(t => t.town)
            .FirstOrDefault();
    }

    /// <summary>Removes the marker at <paramref name="pos"/> from whichever town has it. Returns that town.</summary>
    public TownData? RemoveMarker(BlockCoord pos)
    {
        foreach (var town in Data.Towns)
        {
            if (town.Markers.RemoveAll(m => m.Pos.Equals(pos)) > 0) return town;
        }
        return null;
    }

    public NpcData AddNpc(TownData town, string name, string gender, double nowTotalHours)
    {
        var npc = new NpcData
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Gender = gender,
            LastFedTotalHours = nowTotalHours,
        };
        town.Npcs.Add(npc);
        AssignBeds(town);
        return npc;
    }

    /// <summary>Takes someone who died off the town's list, frees their bed for others, and records it.</summary>
    public static bool RemoveDead(TownData town, NpcData npc, double totalDays)
    {
        if (!town.Npcs.Remove(npc)) return false;
        // The chest by their bed goes to the town, with what is in it
        if (npc.HasOwnChest)
        {
            if (!town.Owned.Contains(npc.OwnChest)) town.Owned.Add(npc.OwnChest);
            if (!town.Storage.Contains(npc.OwnChest)) town.Storage.Add(npc.OwnChest);
        }
        Record(town, totalDays, $"{npc.Name} died", lasting: true);
        AssignBeds(town);
        return true;
    }

    /// <summary>The most history lines a town keeps, not counting lasting ones.</summary>
    public const int HistoryLimit = 100;

    public static void Record(TownData town, double totalDays, string text, bool lasting = false)
    {
        town.History.Add(new HistoryEntry { TotalDays = totalDays, Text = text, Lasting = lasting });
        if (town.History.Count(h => !h.Lasting) > HistoryLimit) town.History.Remove(town.History.First(h => !h.Lasting));
    }

    /// <summary>
    /// Gives each NPC without a bed a free one; drops assignments to beds that no longer exist.
    /// </summary>
    public static void AssignBeds(TownData town)
    {
        var free = new HashSet<(int, int, int)>(town.Beds.Select(b => (b.X, b.Y, b.Z)));

        // The longhouse is the overflow (decision 435): anyone who can have a bed elsewhere moves out of it
        var longhouses = town.Built.Append(town.Site).Where(b => b?.Building == "longhouse").Select(b => b!.Area).ToList();
        bool Overflow((int x, int y, int z) bed) => longhouses.Any(a => bed.x >= a.X && bed.x < a.X + a.Width && bed.z >= a.Z && bed.z < a.Z + a.Depth);

        foreach (var npc in town.Npcs.Where(n => n.HasBed))
        {
            if (!free.Remove((npc.Bed.X, npc.Bed.Y, npc.Bed.Z))) npc.HasBed = false;
        }

        foreach (var npc in town.Npcs.Where(n => n.HasBed && Overflow((n.Bed.X, n.Bed.Y, n.Bed.Z))))
        {
            var better = free.Where(b => !Overflow(b)).Take(1).ToList();
            if (better.Count == 0) break;
            free.Remove(better[0]);
            free.Add((npc.Bed.X, npc.Bed.Y, npc.Bed.Z));
            npc.Bed = new BlockCoord(better[0].Item1, better[0].Item2, better[0].Item3);
        }

        foreach (var npc in town.Npcs.Where(n => !n.HasBed))
        {
            if (free.Count == 0) break;
            var bed = free.OrderBy(b => Overflow(b) ? 1 : 0).First();
            free.Remove(bed);
            npc.Bed = new BlockCoord(bed.Item1, bed.Item2, bed.Item3);
            npc.HasBed = true;
        }
    }
}
