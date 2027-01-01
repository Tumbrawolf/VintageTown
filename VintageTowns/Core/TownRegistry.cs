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
    public static bool RemoveDead(TownData town, NpcData npc, double totalDays, string cause = "")
    {
        if (!town.Npcs.Remove(npc)) return false;
        // The chest by their bed goes to the town, with what is in it
        if (npc.HasOwnChest)
        {
            if (!town.Owned.Contains(npc.OwnChest)) town.Owned.Add(npc.OwnChest);
            if (!town.Storage.Contains(npc.OwnChest)) town.Storage.Add(npc.OwnChest);
        }
        Record(town, totalDays, $"{npc.Name} died", lasting: true);
        town.Graves.Add(new GraveData { Name = Couples.FullName(npc), Day = (int)totalDays, Cause = cause });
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

    /// <summary>The job whose people sleep in this building (decision 615); none for a home anyone may have.</summary>
    public static string LodgersOf(string building) =>
        building == "farmhouse" ? Jobs.Farmer : building == "minershut" ? Jobs.Miner : building == "guardhouse" ? Jobs.Guard : "";

    /// <summary>The job the house round this bed is for, "" in a hut or longhouse.</summary>
    public static string LodgersAt(TownData town, BlockCoord bed) => town.Built.Append(town.Site)
        .Where(b => b != null && LodgersOf(b.Building) != "" && bed.X >= b.Area.X && bed.X < b.Area.X + b.Area.Width && bed.Z >= b.Area.Z && bed.Z < b.Area.Z + b.Area.Depth)
        .Select(b => LodgersOf(b!.Building)).FirstOrDefault() ?? "";

    /// <summary>
    /// Gives each NPC without a bed a free one; drops assignments to beds that no longer exist. A farmer, miner or guard has first
    /// claim on a bed in their own building; anyone else sleeps in one only when there is no other.
    /// </summary>
    public static void AssignBeds(TownData town)
    {
        Households.Assign(town);
        var free = new HashSet<BlockCoord>(town.Beds);
        // Nobody else sleeps in a family's house (decision 640)
        foreach (var npc in town.Npcs.Where(n => n.HasBed && !Households.MaySleep(town, n, n.Bed))) npc.HasBed = false;

        // The longhouse is the overflow (decision 435): anyone who can have a bed elsewhere moves out of it
        var longhouses = town.Built.Append(town.Site).Where(b => b?.Building == "longhouse").Select(b => b!.Area).ToList();
        bool Overflow(BlockCoord bed) => longhouses.Any(a => bed.X >= a.X && bed.X < a.X + a.Width && bed.Z >= a.Z && bed.Z < a.Z + a.Depth);
        // Lower is better: their family's house, their own job's house, a home, the longhouse, somebody else's work house
        int Rank(NpcData n, BlockCoord bed) => Households.OwnBed(town, n, bed) ? -1
            : LodgersAt(town, bed) is { Length: > 0 } job ? job == n.Job ? 0 : 3 : Overflow(bed) ? 2 : 1;
        // A family with beds of its own sleeps at home, whatever their work
        bool AtHome(NpcData n) => n.HasHome && town.Beds.Any(b => Households.OwnBed(town, n, b));
        bool May(NpcData n, BlockCoord bed) => Households.MaySleep(town, n, bed);

        foreach (var npc in town.Npcs.Where(n => n.HasBed))
            if (!free.Remove(npc.Bed)) npc.HasBed = false;

        // Those a house is for take its beds, from whoever is only borrowing one if need be
        foreach (var npc in town.Npcs.Where(n => !AtHome(n) && !(n.HasBed && Rank(n, n.Bed) == 0)).ToList())
        {
            var mine = town.Beds.Where(b => LodgersAt(town, b) == npc.Job && npc.Job != "").ToList();
            if (mine.Count == 0) continue;
            var open = mine.Where(free.Contains).ToList();
            if (open.Count > 0)
            {
                if (npc.HasBed) free.Add(npc.Bed);
                free.Remove(open[0]);
                npc.Bed = open[0];
                npc.HasBed = true;
                continue;
            }
            if (town.Npcs.FirstOrDefault(o => o != npc && o.HasBed && mine.Contains(o.Bed) && o.Job != npc.Job) is not { } borrower) continue;
            var theirs = borrower.Bed;
            if (npc.HasBed) borrower.Bed = npc.Bed; else borrower.HasBed = false;
            npc.Bed = theirs;
            npc.HasBed = true;
        }

        foreach (var npc in town.Npcs.Where(n => n.HasBed).ToList())
        {
            var better = free.Where(b => May(npc, b) && Rank(npc, b) < Rank(npc, npc.Bed)).OrderBy(b => Rank(npc, b)).Take(1).ToList();
            if (better.Count == 0) continue;
            free.Remove(better[0]);
            free.Add(npc.Bed);
            npc.Bed = better[0];
        }

        foreach (var npc in town.Npcs.Where(n => !n.HasBed))
        {
            var open = free.Where(b => May(npc, b)).OrderBy(b => Rank(npc, b)).ToList();
            if (open.Count == 0) continue;
            var bed = open[0];
            free.Remove(bed);
            npc.Bed = bed;
            npc.HasBed = true;
        }
    }
}
