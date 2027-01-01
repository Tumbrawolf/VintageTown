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
    public const int LegLength = 24, SameSpot = 32, MostFinds = 240;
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
        if (path.StartsWith("wildbeehive")) return WildBees;
        if (path.StartsWith("flower-")) return Flowers;   // for the bees (decision 613)
        if (path.StartsWith("log-resin")) return "a resin tree";
        if (path.StartsWith("crop-")) return "wild crops";
        if (path.StartsWith("looseflints")) return "flint";
        // Everything else the town can use and may not have at home (decision 604)
        if ((path.StartsWith("loosestones-") || path.StartsWith("looseboulders-")) && (path.Contains("limestone") || path.Contains("chalk") || path.Contains("marble"))) return LimeStone;
        if (path.StartsWith("seashell-")) return Shells;
        if (path.StartsWith("sand-")) return Sand;   // for mortar (decision 632)
        if (path.StartsWith("looseores-borax-")) return Borax;
        if (path.StartsWith("log-grown-oak-")) return Oak;
        if (path.StartsWith("log-grown-acacia-")) return Acacia;
        if (path.StartsWith("tallplant-tule-") && path.Contains("-normal")) return "tule";
        var parts = path.Split('-');
        if (parts.Length > 1 && parts[0] == "looseores") return parts[1] + Trace;   // a sign of ore, for a prospector to check
        return null;
    }

    private const string Trace = " traces";
    public const string WildBees = "wild bees", Flowers = "flowers";

    /// <summary>What the tanning is made with that a town may have to go out for (decision 604).</summary>
    public const string LimeStone = "lime stone", Shells = "seashells", Borax = "borax", Oak = "oak trees", Acacia = "acacia trees";

    public const string Sand = "sand";

    public static bool IsTimber(string kind) => kind is TimberSite or Oak or Acacia;

    /// <summary>How near another find of a kind must be to be the same place: what grows or lies in drifts is noted thinly, so it does not crowd out the rest.</summary>
    private static int Apart(string kind) => kind is LimeStone or Shells or Sand or Oak or Acacia or Flowers or "tule" ? 4 * SameSpot : SameSpot;

    /// <summary>The ore a trace hints at, or null when this find is not a trace.</summary>
    public static string? TraceMetal(string kind) => kind.EndsWith(Trace) ? kind[..^Trace.Length] : null;

    /// <summary>The nearest trace nobody has checked yet, within reach of this trip.</summary>
    public static TownFind? NextTrace(IEnumerable<TownFind> known, BlockCoord centre, int reach)
    {
        double Away(TownFind f) => Math.Sqrt(Math.Pow(f.Pos.X - centre.X, 2) + Math.Pow(f.Pos.Z - centre.Z, 2));
        return known.Where(f => !f.Checked && TraceMetal(f.Kind) != null && Away(f) <= reach).OrderBy(Away).FirstOrDefault();
    }

    /// <summary>Whether ore of the trace's kind was seen in the rock near it.</summary>
    public static bool Confirms(TownFind trace, IEnumerable<TownFind> seen) =>
        seen.Any(s => s.Kind == TraceMetal(trace.Kind) + " ore" && Math.Abs(s.Pos.X - trace.Pos.X) <= SameSpot && Math.Abs(s.Pos.Z - trace.Pos.Z) <= SameSpot);

    /// <summary>A point beside a leg that could not be walked: left then right of the line out, wider each time.</summary>
    public static (int x, int z) Detour(int centreX, int centreZ, int x, int z, int misses)
    {
        double dx = x - centreX, dz = z - centreZ, length = Math.Sqrt(dx * dx + dz * dz);
        if (misses == 0 || length == 0) return (x, z);
        int aside = (misses + 1) / 2 * 12 * (misses % 2 == 1 ? 1 : -1);
        return (x + (int)Math.Round(-dz / length * aside), z + (int)Math.Round(dx / length * aside));
    }

    /// <summary>Legs straight to a place.</summary>
    public static List<(int x, int z)> RouteTo(int centreX, int centreZ, int x, int z)
    {
        double dx = x - centreX, dz = z - centreZ;
        int legs = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / LegLength));
        return Enumerable.Range(1, legs).Select(i => (centreX + (int)Math.Round(dx * i / legs), centreZ + (int)Math.Round(dz * i / legs))).ToList();
    }

    /// <summary>How far out a trip with this much food goes to look at one place.</summary>
    public static int Reach(int days) => days > 1 ? Math.Min(FurthestOut, 220 * days + 96) : 360;

    /// <summary>What a prospector notes a block as: ore in the rock, or the loose nuggets that lie over it.</summary>
    public static string? ProspectorNotes(string path)
    {
        var parts = path.Split('-');
        if (parts.Length < 2) return null;
        if (parts[0] == "looseores") return parts[1] + Trace;
        if (parts[0] != "ore") return null;
        return Grades.Contains(parts[1]) ? parts.Length > 2 ? parts[2] + " ore" : null : parts[1] + " ore";
    }

    /// <summary>Places a scout puts forward for a working camp later (decision 494).</summary>
    /// <summary>Clay a scout saw: a digger camps there when the potter is short (decision 516).</summary>
    public const string ClaySite = "clay";
    public const string TimberSite = "a good site for a timber camp", ForageSite = "a good site for a gathering camp";

    /// <summary>What one look round must hold to be worth a camp, and how near the town is too near for one.</summary>
    public const int TimberTrunks = 25, ForagePlants = 8, CampClear = 64;

    /// <summary>The camp sites in one look round: the middle of the trunks, and of the food plants, where there are enough of them.</summary>
    public static List<(string kind, BlockCoord pos, int count)> CampSites(IReadOnlyCollection<BlockCoord> trunks, IReadOnlyCollection<BlockCoord> plants, BlockCoord centre)
    {
        var sites = new List<(string, BlockCoord, int)>();
        foreach (var (kind, spots, need) in new[] { (TimberSite, trunks, TimberTrunks), (ForageSite, plants, ForagePlants) })
        {
            if (spots.Count < need) continue;
            var middle = new BlockCoord((int)spots.Average(p => p.X), (int)spots.Average(p => p.Y), (int)spots.Average(p => p.Z));
            double dx = middle.X - centre.X, dz = middle.Z - centre.Z;
            if (dx * dx + dz * dz >= (double)CampClear * CampClear) sites.Add((kind, middle, spots.Count));
        }
        return sites;
    }

    /// <summary>Adds a find to what the town knows; one of the same kind close by is the same place.</summary>
    public static bool Learn(List<TownFind> known, TownFind found)
    {
        var same = known.FirstOrDefault(k => k.Kind == found.Kind && Math.Abs(k.Pos.X - found.Pos.X) <= Apart(found.Kind) && Math.Abs(k.Pos.Z - found.Pos.Z) <= Apart(found.Kind));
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

    /// <summary>How many places of one kind a new town's first look over the land remembers.</summary>
    public const int SurveyPerKind = 6;

    /// <summary>
    /// Adds a find from a new town's first look over the land (decision 607). Only the nearest few of each kind are kept: that much
    /// land holds more than a town can remember, and the later places would push out the nearer ones.
    /// </summary>
    public static void LearnSurveyed(List<TownFind> known, TownFind found, BlockCoord centre)
    {
        if (!Learn(known, found)) return;
        var same = known.Where(k => k.Kind == found.Kind).ToList();
        double Away(TownFind f) => Math.Pow(f.Pos.X - centre.X, 2) + Math.Pow(f.Pos.Z - centre.Z, 2);
        if (same.Count > SurveyPerKind) known.Remove(same.OrderByDescending(Away).First());
    }

    public static string Describe(TownData town, double today = 0) => Pages.Flat(Tabs(town, today));

    /// <summary>What the town knows of the land, sorted into tabs.</summary>
    public static List<Page> Tabs(TownData town, double today = 0)
    {
        if (town.Finds.Count == 0 && town.Threats.Count == 0 && town.Neighbours.Count == 0)
            return new() { new Page("Land", $"{town.Name} knows of nothing yet. Give someone the job of scout or prospector; the town learns what they saw when they get back.") };

        string Where(BlockCoord p)
        {
            int dx = p.X - town.Center.X, dz = p.Z - town.Center.Z;
            return $"{p} ({(int)Math.Sqrt((double)dx * dx + (double)dz * dz)} blocks {Heading(dx, dz)})";
        }
        bool Camp(TownFind f) => f.Kind is TimberSite or ForageSite;
        bool Ore(TownFind f) => TraceMetal(f.Kind) != null || f.Kind.EndsWith(" ore") || f.Kind.EndsWith(Prospecting.Reading);
        double Away(TownFind f) => Math.Pow(f.Pos.X - town.Center.X, 2) + Math.Pow(f.Pos.Z - town.Center.Z, 2);
        // One heading for each kind, the kind with the nearest place first, and its places nearest first (decision 506)
        IEnumerable<string> Grouped(IEnumerable<TownFind> found, Func<TownFind, string> line) => found
            .GroupBy(f => f.Kind).OrderBy(g => g.Min(Away))
            .SelectMany(g => g.OrderBy(Away).Select(line).Prepend($"{char.ToUpperInvariant(g.Key[0])}{g.Key[1..]} ({g.Count()})"));
        string Line(TownFind f) => $"  {(f.Kind.EndsWith(Prospecting.Reading) ? Prospecting.LevelName(f.Count) : f.Count.ToString())} at {Where(f.Pos)}, day {(int)f.Day}"
            + (string.IsNullOrEmpty(f.Rock) ? "" : $", in {f.Rock}")
            + (TraceMetal(f.Kind) == null ? "" : !f.Checked ? ", not checked yet" : Confirms(f, town.Finds) ? ", ore confirmed" : ", no ore found under it")
            + (town.Camps.FirstOrDefault(c => c.Kind == f.Kind && c.At.Equals(f.Pos) && c.QuietUntil > today) is { } rest ? $", resting until day {(int)Math.Ceiling(rest.QuietUntil)}" : "");
        var finds = town.Finds;

        return new()
        {
            Pages.Of("Land", Grouped(finds.Where(f => !Camp(f) && !Ore(f)), Line), "Nothing noted yet."),
            Pages.Of("Ores", Grouped(finds.Where(Ore), Line), "No ore or traces noted yet."),
            Pages.Of("Camp sites", Grouped(finds.Where(Camp), Line), "No camp sites found yet."),
            Pages.Of("Dangers", Grouped(town.Threats, f => $"  at {Where(f.Pos)}, seen day {(int)f.Day}"), "No dangers marked."),
            Pages.Of("Towns", town.Neighbours.OrderBy(n => Math.Pow(n.At.X - town.Center.X, 2) + Math.Pow(n.At.Z - town.Center.Z, 2))
                .Select(n => $"{n.Name} at {Where(n.At)}"), "No other town is known."),
        };
    }
}
