using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Scouts and prospectors (decisions 55, 240 to 244): where a trip goes, what counts as a find, and how finds join what the town
/// already knows. Pure rules.
/// </summary>
public static class Exploration
{
    public const int LegLength = 24, SameSpot = 32, MostFinds = 120;
    private static readonly string[] Headings = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
    private static readonly string[] Grades = { "poor", "medium", "rich", "bountiful" };

    /// <summary>The longest trip a town packs for (decision 437), and the furthest anyone goes.</summary>
    public const int TripDays = 3, FurthestOut = 800;

    /// <summary>
    /// The points walked out on one trip: each trip takes the next of eight headings, going further every full round. With food for
    /// more than a day they camp out, and go much further.
    /// </summary>
    public static List<(int x, int z)> Route(int centreX, int centreZ, int trip, int days = 1)
    {
        double angle = trip % 8 * Math.PI / 4;
        int far = days > 1 ? Math.Min(FurthestOut, 220 * days + 48 * (trip / 8 % 3)) : 264 + 48 * (trip / 8 % 3);   // eleven legs: a day there and back
        var route = new List<(int, int)>();
        for (int d = LegLength; d <= far; d += LegLength)
            route.Add((centreX + (int)Math.Round(Math.Sin(angle) * d), centreZ - (int)Math.Round(Math.Cos(angle) * d)));
        return route;
    }

    public static string Heading(int dx, int dz) =>
        Headings[((int)Math.Round(Math.Atan2(dx, -dz) / (Math.PI / 4)) + 8) % 8];

    /// <summary>What a scout notes a block as, or null when it is nothing to report.</summary>
    public static string? ScoutNotes(string path)
    {
        if ((path.StartsWith("tallplant-coopersreed") || path.StartsWith("tallplant-papyrus")) && path.Contains("-normal")) return "reeds";
        if (path.StartsWith("fruitingbush")) return "berry bushes";
        if (path.StartsWith("rawclay-")) return "clay";
        if (path.StartsWith("peat-")) return "peat";
        if (path.StartsWith("mushroom-")) return "mushrooms";
        if (path.StartsWith("wildbeehive")) return "wild bees";
        if (path.StartsWith("log-resin")) return "a resin tree";
        if (path.StartsWith("crop-")) return "wild crops";
        if (path.StartsWith("looseflints")) return "flint";
        return null;
    }

    /// <summary>What a prospector notes a block as: ore in the rock, or the loose nuggets that lie over it.</summary>
    public static string? ProspectorNotes(string path)
    {
        var parts = path.Split('-');
        if (parts.Length < 2) return null;
        if (parts[0] == "looseores") return parts[1] + " (nuggets on the ground)";
        if (parts[0] != "ore") return null;
        return Grades.Contains(parts[1]) ? parts.Length > 2 ? parts[2] + " ore" : null : parts[1] + " ore";
    }

    /// <summary>Adds a find to what the town knows; one of the same kind close by is the same place.</summary>
    public static bool Learn(List<TownFind> known, TownFind found)
    {
        var same = known.FirstOrDefault(k => k.Kind == found.Kind && Math.Abs(k.Pos.X - found.Pos.X) <= SameSpot && Math.Abs(k.Pos.Z - found.Pos.Z) <= SameSpot);
        if (same != null)
        {
            same.Count = Math.Max(same.Count, found.Count);
            same.Day = found.Day;
            return false;
        }
        known.Add(found);
        if (known.Count > MostFinds) known.RemoveAt(0);
        return true;
    }

    public static string Describe(TownData town)
    {
        if (town.Finds.Count == 0) return $"{town.Name} knows of nothing yet. Give someone the job of scout or prospector; the town learns what they saw when they get back.";
        var lines = town.Finds.OrderBy(f => f.Kind).Select(f =>
        {
            int dx = f.Pos.X - town.Center.X, dz = f.Pos.Z - town.Center.Z;
            return $"  {f.Kind}: {f.Count} at {f.Pos} ({(int)Math.Sqrt((double)dx * dx + (double)dz * dz)} blocks {Heading(dx, dz)}), day {(int)f.Day}";
        });
        return $"What {town.Name} knows of the land round it:\n" + string.Join("\n", lines);
    }
}
